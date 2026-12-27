package com.example.nativebridge

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import androidx.core.app.NotificationCompat
import com.example.MainActivity
import org.json.JSONArray
import org.json.JSONObject
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.UUID
import java.util.TimeZone
import com.google.firebase.Firebase
import com.google.firebase.auth.auth
import com.google.firebase.firestore.FirebaseFirestore
import com.google.firebase.firestore.SetOptions
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch
import kotlinx.coroutines.tasks.await

data class AppLimitGroup(
    val id: String,
    val name: String,
    val dailyLimitMs: Long,
    val packages: List<String>,
    val hosts: List<String> = emptyList()
)

data class AppLimitStatus(
    val group: AppLimitGroup,
    val usedMs: Long,
    val remainingMs: Long,
    val exhausted: Boolean
)

data class ShortsLimitStatus(
    val enabled: Boolean,
    val limit: Int,
    val count: Int,
    val exhausted: Boolean
)

/**
 * Local enforcement store for daily group and Shorts allowances.
 * Date-keyed usage automatically rolls over at local midnight, including after reboot.
 * Group configuration cannot be edited or deleted after that group's allowance is exhausted.
 */
object DigitalLimitsStore {
    private const val PREFS = "focusflow_digital_limits_v1"
    private const val KEY_GROUPS = "groups_json"
    private const val KEY_SHORTS_ENABLED = "shorts_enabled"
    private const val KEY_SHORTS_LIMIT = "shorts_limit"
    private const val KEY_CAPSULE_ENABLED = "capsule_enabled"
    private const val KEY_DEVICE_ID = "device_id"
    private const val KEY_CONFIG_UPDATED = "config_updated_at"
    private val syncScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    private fun prefs(context: Context) =
        context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)

    fun todayKey(nowMs: Long = System.currentTimeMillis()): String =
        SimpleDateFormat("yyyy-MM-dd", Locale.US).apply {
            timeZone = TimeZone.getTimeZone("Asia/Kolkata")
        }.format(Date(nowMs))

    fun groups(context: Context): List<AppLimitGroup> {
        val raw = prefs(context).getString(KEY_GROUPS, "[]") ?: "[]"
        return runCatching {
            val array = JSONArray(raw)
            buildList {
                for (i in 0 until array.length()) {
                    val item = array.optJSONObject(i) ?: continue
                    val packages = item.optJSONArray("packages") ?: JSONArray()
                    val hosts = item.optJSONArray("hosts") ?: JSONArray()
                    add(
                        AppLimitGroup(
                            id = item.optString("id"),
                            name = item.optString("name", "App group"),
                            dailyLimitMs = item.optLong("dailyLimitMs", 180L * 60_000L).coerceAtLeast(60_000L),
                            packages = buildList {
                                for (j in 0 until packages.length()) {
                                    packages.optString(j).takeIf { it.isNotBlank() }?.let(::add)
                                }
                            },
                            hosts = buildList {
                                for (j in 0 until hosts.length()) {
                                    hosts.optString(j).trim().lowercase().takeIf { it.isNotBlank() }?.let(::add)
                                }
                            }
                        )
                    )
                }
            }
        }.getOrDefault(emptyList())
    }

    private fun saveGroups(context: Context, groups: List<AppLimitGroup>) {
        val array = JSONArray()
        groups.forEach { group ->
            val packages = JSONArray()
            group.packages.distinct().forEach(packages::put)
            val hosts = JSONArray()
            group.hosts.distinct().forEach(hosts::put)
            array.put(
                JSONObject()
                    .put("id", group.id)
                    .put("name", group.name)
                    .put("dailyLimitMs", group.dailyLimitMs)
                    .put("packages", packages)
                    .put("hosts", hosts)
            )
        }
        prefs(context).edit().putString(KEY_GROUPS, array.toString()).putLong(KEY_CONFIG_UPDATED, System.currentTimeMillis()).apply()
        syncCloud(context)
    }

    private fun usageKey(groupId: String, date: String = todayKey()) = "usage_${date}_${groupId}"

    fun status(context: Context, group: AppLimitGroup, nowMs: Long = System.currentTimeMillis()): AppLimitStatus {
        val day = todayKey(nowMs)
        val localUsed = prefs(context).getLong(usageKey(group.id, day), 0L).coerceAtLeast(0L)
        val otherDevices = prefs(context).getLong("cloud_other_${day}_${group.id}", 0L).coerceAtLeast(0L)
        val used = (localUsed + otherDevices).coerceAtMost(group.dailyLimitMs)
        val remaining = (group.dailyLimitMs - used).coerceAtLeast(0L)
        return AppLimitStatus(group, used, remaining, used >= group.dailyLimitMs)
    }

    fun statusForPackage(context: Context, packageName: String): AppLimitStatus? {
        val group = groups(context).firstOrNull { packageName in it.packages } ?: return null
        return status(context, group)
    }

    fun isPackageLocked(context: Context, packageName: String): AppLimitStatus? =
        statusForPackage(context, packageName)?.takeIf { it.exhausted }

    fun saveGroup(context: Context, id: String?, name: String, limitMinutes: Int, packages: List<String>): Boolean {
        val current = groups(context).toMutableList()
        val existing = id?.let { key -> current.firstOrNull { it.id == key } }
        if (existing != null && status(context, existing).exhausted) return false
        val cleanPackages = packages.distinct().filter { it.isNotBlank() }
        val otherMembership = current.filter { it.id != existing?.id }.flatMap { it.packages }.toSet()
        if (cleanPackages.any { it in otherMembership }) return false
        val updated = AppLimitGroup(
            id = existing?.id ?: UUID.randomUUID().toString(),
            name = name.trim().ifBlank { "App group" }.take(40),
            dailyLimitMs = limitMinutes.coerceIn(1, 1440).toLong() * 60_000L,
            packages = cleanPackages,
            hosts = existing?.hosts.orEmpty()
        )
        if (existing == null) current.add(updated) else current[current.indexOf(existing)] = updated
        saveGroups(context, current)
        return true
    }

    fun deleteGroup(context: Context, id: String): Boolean {
        val current = groups(context).toMutableList()
        val existing = current.firstOrNull { it.id == id } ?: return false
        if (status(context, existing).exhausted) return false
        current.remove(existing)
        saveGroups(context, current)
        return true
    }

    fun recordForegroundUsage(context: Context, packageName: String, deltaMs: Long): AppLimitStatus? {
        if (deltaMs <= 0L) return statusForPackage(context, packageName)
        val group = groups(context).firstOrNull { packageName in it.packages } ?: return null
        val p = prefs(context)
        val key = usageKey(group.id)
        val localUsed = p.getLong(key, 0L).coerceAtLeast(0L)
        val otherDevices = p.getLong("cloud_other_${todayKey()}_${group.id}", 0L).coerceAtLeast(0L)
        val used = (localUsed + otherDevices).coerceAtMost(group.dailyLimitMs)
        if (used >= group.dailyLimitMs) return AppLimitStatus(group, used, 0L, true)
        val nextLocal = (localUsed + deltaMs.coerceAtMost(5_000L)).coerceAtMost((group.dailyLimitMs - otherDevices).coerceAtLeast(0L))
        p.edit().putLong(key, nextLocal).apply()
        val nextUsed = (nextLocal + otherDevices).coerceAtMost(group.dailyLimitMs)
        if (nextUsed >= group.dailyLimitMs || nextLocal / 60_000L != localUsed / 60_000L) syncCloud(context)
        return AppLimitStatus(group, nextUsed, (group.dailyLimitMs - nextUsed).coerceAtLeast(0L), nextUsed >= group.dailyLimitMs)
    }

    fun capsuleEnabled(context: Context): Boolean =
        prefs(context).getBoolean(KEY_CAPSULE_ENABLED, true)

    fun setCapsuleEnabled(context: Context, enabled: Boolean) {
        prefs(context).edit().putBoolean(KEY_CAPSULE_ENABLED, enabled).apply()
    }

    fun shortsStatus(context: Context): ShortsLimitStatus {
        val p = prefs(context)
        val enabled = p.getBoolean(KEY_SHORTS_ENABLED, false)
        val limit = p.getInt(KEY_SHORTS_LIMIT, 20).coerceIn(1, 500)
        val day = todayKey()
        val localCount = p.getInt("shorts_count_$day", 0).coerceAtLeast(0)
        val otherDevices = p.getInt("cloud_other_shorts_$day", 0).coerceAtLeast(0)
        val count = (localCount + otherDevices).coerceAtMost(limit)
        return ShortsLimitStatus(enabled, limit, count, enabled && count >= limit)
    }

    fun configureShorts(context: Context, enabled: Boolean, limit: Int): Boolean {
        val p = prefs(context)
        val current = shortsStatus(context)
        if (current.enabled && current.exhausted && (limit > current.limit || !enabled)) return false
        p.edit().putBoolean(KEY_SHORTS_ENABLED, enabled).putInt(KEY_SHORTS_LIMIT, limit.coerceIn(1, 500)).putLong(KEY_CONFIG_UPDATED, System.currentTimeMillis()).apply()
        syncCloud(context)
        return true
    }

    fun recordShort(context: Context): ShortsLimitStatus {
        val current = shortsStatus(context)
        if (!current.enabled || current.exhausted) return current
        val day = todayKey()
        val localCount = prefs(context).getInt("shorts_count_$day", 0).coerceAtLeast(0)
        val otherDevices = prefs(context).getInt("cloud_other_shorts_$day", 0).coerceAtLeast(0)
        val nextLocal = (localCount + 1).coerceAtMost((current.limit - otherDevices).coerceAtLeast(0))
        prefs(context).edit().putInt("shorts_count_$day", nextLocal).apply()
        syncCloud(context)
        val next = (nextLocal + otherDevices).coerceAtMost(current.limit)
        return current.copy(count = next, exhausted = next >= current.limit)
    }

    /** Sync config and per-device daily counters under the signed-in Firebase UID. */
    fun syncCloud(context: Context) {
        val uid = Firebase.auth.currentUser?.uid ?: return
        syncScope.launch {
            runCatching {
                val p = prefs(context)
                val db = FirebaseFirestore.getInstance()
                val root = db.collection("users").document(uid).collection("digitalLimits")
                val configRef = root.document("config")
                val localUpdated = p.getLong(KEY_CONFIG_UPDATED, 0L)
                val remoteConfig = configRef.get().await()
                val remoteUpdated = remoteConfig.getLong("updatedAtMs") ?: 0L
                if (remoteUpdated > localUpdated) {
                    val groupsJson = remoteConfig.getString("groupsJson") ?: runCatching {
                        val legacy = JSONArray(remoteConfig.getString("chromeGroupsJson") ?: "[]")
                        JSONArray().apply {
                            for (i in 0 until legacy.length()) {
                                val item = legacy.optJSONObject(i) ?: continue
                                put(JSONObject()
                                    .put("id", item.optString("id"))
                                    .put("name", item.optString("name", "App group"))
                                    .put("dailyLimitMs", item.optLong("dailyLimitMs", item.optLong("dailyLimitMinutes", 180L).coerceAtLeast(1L) * 60_000L))
                                    .put("packages", item.optJSONArray("packages") ?: JSONArray())
                                    .put("hosts", item.optJSONArray("hosts") ?: JSONArray()))
                            }
                        }.toString()
                    }.getOrDefault("[]")
                    // Merge newer shared config without allowing a device to undo
                    // a daily group/Shorts lock already reached on this phone.
                    val lockedGroups = groups(context).filter { status(context, it).exhausted }.associateBy { it.id }
                    val incomingGroups = JSONArray(groupsJson)
                    val mergedGroups = JSONArray()
                    val remoteGroupIds = mutableSetOf<String>()
                    for (i in 0 until incomingGroups.length()) {
                        val item = incomingGroups.optJSONObject(i) ?: continue
                        val id = item.optString("id")
                        remoteGroupIds.add(id)
                        val locked = lockedGroups[id]
                        if (locked == null) {
                            mergedGroups.put(item)
                        } else {
                            mergedGroups.put(JSONObject()
                                .put("id", locked.id)
                                .put("name", locked.name)
                                .put("dailyLimitMs", locked.dailyLimitMs)
                                .put("packages", JSONArray(locked.packages))
                                .put("hosts", JSONArray(locked.hosts)))
                        }
                    }
                    lockedGroups.values.filter { it.id !in remoteGroupIds }.forEach { locked ->
                        mergedGroups.put(JSONObject()
                            .put("id", locked.id)
                            .put("name", locked.name)
                            .put("dailyLimitMs", locked.dailyLimitMs)
                            .put("packages", JSONArray(locked.packages))
                            .put("hosts", JSONArray(locked.hosts)))
                    }
                    val currentShorts = shortsStatus(context)
                    val incomingShortsEnabled = remoteConfig.getBoolean("shortsEnabled") ?: false
                    val incomingShortsLimit = (remoteConfig.getLong("shortsLimit") ?: 20L).toInt().coerceIn(1, 500)
                    val keepShortsLocked = currentShorts.enabled && currentShorts.exhausted &&
                        (!incomingShortsEnabled || incomingShortsLimit > currentShorts.limit)
                    val edit = p.edit()
                        .putString(KEY_GROUPS, mergedGroups.toString())
                        .putLong(KEY_CONFIG_UPDATED, remoteUpdated)
                    if (!keepShortsLocked) {
                        edit.putBoolean(KEY_SHORTS_ENABLED, incomingShortsEnabled)
                            .putInt(KEY_SHORTS_LIMIT, incomingShortsLimit)
                    }
                    edit.apply()
                } else {
                    val nativeGroupsJson = p.getString(KEY_GROUPS, "[]") ?: "[]"
                    val chromeGroupsJson = JSONArray().apply {
                        groups(context).forEach { group ->
                            put(JSONObject()
                                .put("id", group.id)
                                .put("name", group.name)
                                .put("dailyLimitMinutes", (group.dailyLimitMs / 60_000L).coerceIn(1L, 1440L))
                                .put("packages", JSONArray(group.packages))
                                .put("hosts", JSONArray(group.hosts)))
                        }
                    }.toString()
                    val config = mapOf(
                        "groupsJson" to nativeGroupsJson,
                        "chromeGroupsJson" to chromeGroupsJson,
                        "shortsEnabled" to p.getBoolean(KEY_SHORTS_ENABLED, false),
                        "shortsLimit" to p.getInt(KEY_SHORTS_LIMIT, 20).coerceIn(1, 500),
                        "updatedAtMs" to maxOf(localUpdated, System.currentTimeMillis())
                    )
                    configRef.set(config, SetOptions.merge()).await()
                    p.edit().putLong(KEY_CONFIG_UPDATED, config["updatedAtMs"] as Long).apply()
                }
                val day = todayKey()
                val device = p.getString(KEY_DEVICE_ID, null) ?: UUID.randomUUID().toString()
                    .also { p.edit().putString(KEY_DEVICE_ID, it).apply() }
                val usage = JSONObject()
                groups(context).forEach { g -> usage.put(g.id, p.getLong(usageKey(g.id, day), 0L).coerceAtLeast(0L)) }
                usage.put("shortsCount", p.getInt("shorts_count_$day", 0).coerceAtLeast(0))
                // Firestore paths alternate collection/document segments. Keep daily
                // device snapshots in a sibling collection: users/{uid}/digitalLimitsUsage/{day}/devices/{device}.
                val usageDevices = db.collection("users").document(uid)
                    .collection("digitalLimitsUsage").document(day).collection("devices")
                usageDevices.document(device).set(
                    mapOf("deviceId" to device, "day" to day, "usageJson" to usage.toString(), "updatedAtMs" to System.currentTimeMillis())
                ).await()
                val docs = usageDevices.get().await()
                val totals = mutableMapOf<String, Long>()
                var shortsTotal = 0L
                docs.documents.forEach { doc ->
                    val data = runCatching { JSONObject(doc.getString("usageJson") ?: "{}") }.getOrDefault(JSONObject())
                    groups(context).forEach { g -> totals[g.id] = (totals[g.id] ?: 0L) + data.optLong(g.id, 0L).coerceAtLeast(0L) }
                    shortsTotal += data.optLong("shortsCount", 0L).coerceAtLeast(0L)
                }
                groups(context).forEach { g ->
                    val local = p.getLong(usageKey(g.id, day), 0L).coerceAtLeast(0L)
                    p.edit().putLong("cloud_other_${day}_${g.id}", ((totals[g.id] ?: 0L) - local).coerceAtLeast(0L)).apply()
                }
                val localShorts = p.getInt("shorts_count_$day", 0).coerceAtLeast(0)
                p.edit().putInt("cloud_other_shorts_$day", (shortsTotal - localShorts).coerceAtLeast(0L).toInt()).apply()
            }
        }
    }

    fun postStatusNotification(context: Context) {
        val groupStatuses = groups(context).map { status(context, it) }
        val shorts = shortsStatus(context)
        if (groupStatuses.isEmpty() && !shorts.enabled) return
        if (Build.VERSION.SDK_INT >= 33 &&
            context.checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) return

        val manager = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        if (Build.VERSION.SDK_INT >= 26) {
            manager.createNotificationChannel(
                NotificationChannel(CHANNEL_ID, "FocusFlow daily limits", NotificationManager.IMPORTANCE_LOW).apply {
                    description = "Daily app-group and Shorts allowance status"
                }
            )
        }
        val lines = buildList {
            groupStatuses.take(2).forEach { s ->
                add("${s.group.name}: ${if (s.exhausted) "limit reached" else "${formatDuration(s.remainingMs)} left"}")
            }
            if (shorts.enabled) add("YouTube Shorts: ${shorts.count}/${shorts.limit} · ${(shorts.limit - shorts.count).coerceAtLeast(0)} left")
        }
        val openApp = PendingIntent.getActivity(
            context,
            7331,
            Intent(context, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val notification = NotificationCompat.Builder(context, CHANNEL_ID)
            .setSmallIcon(android.R.drawable.ic_lock_idle_alarm)
            .setContentTitle("FocusFlow · Daily limits")
            .setContentText(lines.firstOrNull() ?: "Daily limits active")
            .setStyle(NotificationCompat.BigTextStyle().bigText(lines.joinToString("\n")))
            .setContentIntent(openApp)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setShowWhen(false)
            .setPriority(NotificationCompat.PRIORITY_LOW)
            .build()
        manager.notify(NOTIFICATION_ID, notification)
    }

    private fun formatDuration(ms: Long): String {
        val totalMinutes = ms / 60_000L
        return "${totalMinutes / 60}h ${totalMinutes % 60}m"
    }

    private const val CHANNEL_ID = "focusflow_daily_limits"
    private const val NOTIFICATION_ID = 7331
}
