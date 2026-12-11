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

data class AppLimitGroup(
    val id: String,
    val name: String,
    val dailyLimitMs: Long,
    val packages: List<String>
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

    private fun prefs(context: Context) =
        context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)

    fun todayKey(nowMs: Long = System.currentTimeMillis()): String =
        SimpleDateFormat("yyyy-MM-dd", Locale.US).format(Date(nowMs))

    fun groups(context: Context): List<AppLimitGroup> {
        val raw = prefs(context).getString(KEY_GROUPS, "[]") ?: "[]"
        return runCatching {
            val array = JSONArray(raw)
            buildList {
                for (i in 0 until array.length()) {
                    val item = array.optJSONObject(i) ?: continue
                    val packages = item.optJSONArray("packages") ?: JSONArray()
                    add(
                        AppLimitGroup(
                            id = item.optString("id"),
                            name = item.optString("name", "App group"),
                            dailyLimitMs = item.optLong("dailyLimitMs", 180L * 60_000L).coerceAtLeast(60_000L),
                            packages = buildList {
                                for (j in 0 until packages.length()) {
                                    packages.optString(j).takeIf { it.isNotBlank() }?.let(::add)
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
            array.put(
                JSONObject()
                    .put("id", group.id)
                    .put("name", group.name)
                    .put("dailyLimitMs", group.dailyLimitMs)
                    .put("packages", packages)
            )
        }
        prefs(context).edit().putString(KEY_GROUPS, array.toString()).apply()
    }

    private fun usageKey(groupId: String, date: String = todayKey()) = "usage_${date}_${groupId}"

    fun status(context: Context, group: AppLimitGroup, nowMs: Long = System.currentTimeMillis()): AppLimitStatus {
        val used = prefs(context).getLong(usageKey(group.id, todayKey(nowMs)), 0L).coerceAtLeast(0L)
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
            packages = cleanPackages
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
        val used = p.getLong(key, 0L).coerceAtLeast(0L)
        if (used >= group.dailyLimitMs) return AppLimitStatus(group, used, 0L, true)
        val next = (used + deltaMs.coerceAtMost(5_000L)).coerceAtMost(group.dailyLimitMs)
        p.edit().putLong(key, next).apply()
        return AppLimitStatus(group, next, (group.dailyLimitMs - next).coerceAtLeast(0L), next >= group.dailyLimitMs)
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
        val count = p.getInt("shorts_count_${todayKey()}", 0).coerceAtLeast(0)
        return ShortsLimitStatus(enabled, limit, count, enabled && count >= limit)
    }

    fun configureShorts(context: Context, enabled: Boolean, limit: Int): Boolean {
        val p = prefs(context)
        val current = shortsStatus(context)
        if (current.enabled && current.exhausted && (limit > current.limit || !enabled)) return false
        p.edit().putBoolean(KEY_SHORTS_ENABLED, enabled).putInt(KEY_SHORTS_LIMIT, limit.coerceIn(1, 500)).apply()
        return true
    }

    fun recordShort(context: Context): ShortsLimitStatus {
        val current = shortsStatus(context)
        if (!current.enabled || current.exhausted) return current
        val next = (current.count + 1).coerceAtMost(current.limit)
        prefs(context).edit().putInt("shorts_count_${todayKey()}", next).apply()
        return current.copy(count = next, exhausted = next >= current.limit)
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
