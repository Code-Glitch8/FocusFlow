package com.example.nativebridge

import android.accessibilityservice.AccessibilityService
import android.content.Context
import android.content.Intent
import android.media.AudioManager
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
import android.widget.Toast
import android.view.accessibility.AccessibilityEvent
import android.view.accessibility.AccessibilityNodeInfo
import com.example.domain.BlockPolicy
import com.example.domain.YouTubeUiClassifier
import com.example.model.ActiveShieldAlert
import com.example.model.UiNode
import com.example.model.YouTubeScreenKind

class FocusShieldAccessibilityService : AccessibilityService() {

    private var lastTriggerMs: Long = 0L
    private var lastShieldPackage: String? = null
    private var wasMutedForShorts: Boolean = false
    private var foregroundPackage: String? = null
    private var lastUsageTickElapsed: Long = 0L
    private var lastLimitsNotificationElapsed: Long = 0L
    private var lastShortFingerprint: String? = null
    private var lastShortFingerprintElapsed: Long = 0L
    private val usageHandler = Handler(Looper.getMainLooper())
    private val usageTicker = object : Runnable {
        override fun run() {
            val now = SystemClock.elapsedRealtime()
            val delta = (now - lastUsageTickElapsed).coerceIn(0L, 1_500L)
            lastUsageTickElapsed = now
            val pkg = foregroundPackage
            if (pkg != null) DigitalLimitsCapsuleManager.sync(this@FocusShieldAccessibilityService, pkg)
            val power = getSystemService(Context.POWER_SERVICE) as? PowerManager
            if (pkg != null && power?.isInteractive == true &&
                !BlockPolicy.isEssentialOrLauncher(this@FocusShieldAccessibilityService, pkg)
            ) {
                val status = DigitalLimitsStore.recordForegroundUsage(this@FocusShieldAccessibilityService, pkg, delta)
                if (status != null) {
                    if (now - lastLimitsNotificationElapsed >= 15_000L || status.exhausted) {
                        DigitalLimitsStore.postStatusNotification(this@FocusShieldAccessibilityService)
                        lastLimitsNotificationElapsed = now
                    }
                    if (status.exhausted) {
                        val label = runCatching {
                            packageManager.getApplicationLabel(packageManager.getApplicationInfo(pkg, 0)).toString()
                        }.getOrDefault(pkg.substringAfterLast('.'))
                        redirectFromBlockedTarget(
                            pkg = pkg,
                            label = label,
                            reason = "Daily ${status.group.name} limit reached. Available again at midnight.",
                            isShorts = false,
                            isYoutubeApp = pkg == BlockPolicy.YOUTUBE_PACKAGE
                        )
                    }
                }
            }
            usageHandler.postDelayed(this, 1_000L)
        }
    }

    override fun onServiceConnected() {
        super.onServiceConnected()
        lastUsageTickElapsed = SystemClock.elapsedRealtime()
        usageHandler.removeCallbacks(usageTicker)
        usageHandler.postDelayed(usageTicker, 1_000L)
        DigitalLimitsStore.postStatusNotification(this)
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        val pkg = event?.packageName?.toString() ?: return
        foregroundPackage = pkg
        DigitalLimitsCapsuleManager.sync(this, pkg)
        val snapshot = ShieldStateBridge.policy.value

        // Never evaluate or block home screen launchers, virtual keyboards, or system essentials
        if (BlockPolicy.isEssentialOrLauncher(this, pkg)) {
            if (wasMutedForShorts && pkg != BlockPolicy.YOUTUBE_PACKAGE) {
                unmuteMediaAudio()
                ShieldOverlayManager.dismissShortsOverlay(this)
                wasMutedForShorts = false
            }
            return
        }

        // If moved away from YouTube while shorts was muted, restore audio and dismiss overlay
        if (pkg != BlockPolicy.YOUTUBE_PACKAGE && wasMutedForShorts) {
            unmuteMediaAudio()
            ShieldOverlayManager.dismissShortsOverlay(this)
            wasMutedForShorts = false
        }

        // Daily app-group allowances apply all day, independently of focus sessions.
        val dailyGroupLock = DigitalLimitsStore.isPackageLocked(this, pkg)
        if (dailyGroupLock != null) {
            val label = snapshot.blockedApps.find { it.packageName == pkg }?.label
                ?: pkg.substringAfterLast('.').replaceFirstChar { it.uppercase() }
            redirectFromBlockedTarget(
                pkg = pkg,
                label = label,
                reason = "Daily ${dailyGroupLock.group.name} limit reached. Available again at midnight.",
                isShorts = false,
                isYoutubeApp = pkg == BlockPolicy.YOUTUBE_PACKAGE
            )
            return
        }

        // Evaluate YouTube Shorts & Home feed rules
        if (pkg == BlockPolicy.YOUTUBE_PACKAGE) {
            val rootNode = rootInActiveWindow
            if (rootNode != null) {
                val tree = toUiNode(rootNode, depth = 0)
                val detection = YouTubeUiClassifier.classify(tree)
                val shortsLimit = DigitalLimitsStore.shortsStatus(this)
                if (detection.kind == YouTubeScreenKind.SHORTS_PLAYER && shortsLimit.enabled) {
                    val fingerprint = shortsFingerprint(tree)
                    val nowElapsed = SystemClock.elapsedRealtime()
                    val isNewShort = fingerprint != lastShortFingerprint &&
                        nowElapsed - lastShortFingerprintElapsed >= 1_200L
                    if (shortsLimit.exhausted) {
                        returnToYouTubeHome(rootNode, "YouTube Shorts daily limit reached.")
                        return
                    }
                    if (isNewShort) {
                        lastShortFingerprint = fingerprint
                        lastShortFingerprintElapsed = nowElapsed
                        val updated = DigitalLimitsStore.recordShort(this)
                        DigitalLimitsStore.postStatusNotification(this)
                        if (updated.exhausted) {
                            returnToYouTubeHome(rootNode, "YouTube Shorts limit reached (${updated.count}/${updated.limit}).")
                            return
                        }
                    }
                } else if (detection.kind != YouTubeScreenKind.SHORTS_PLAYER) {
                    lastShortFingerprint = null
                    lastShortFingerprintElapsed = 0L
                }

                val shortsBlocked = BlockPolicy.shouldBlockYoutubeShorts(
                    mode = snapshot.settings.blockYoutubeShorts,
                    sessionActive = snapshot.sessionActive,
                    onBreak = snapshot.onBreak
                )

                if (detection.kind == YouTubeScreenKind.SHORTS_PLAYER && shortsBlocked) {
                    muteMediaAudio()
                    wasMutedForShorts = true
                    // Keep YouTube open! Mute audio and show YouTube Home redirect overlay
                    ShieldOverlayManager.showYoutubeShortsShield(this) {
                        unmuteMediaAudio()
                        wasMutedForShorts = false
                        // Redirect to YouTube's home screen
                        val clickedHome = rootInActiveWindow?.let { tryClickHomeTab(it) } ?: false
                        if (!clickedHome) {
                            val ytHomeIntent = Intent(Intent.ACTION_VIEW, Uri.parse("https://www.youtube.com")).apply {
                                setPackage(BlockPolicy.YOUTUBE_PACKAGE)
                                addFlags(
                                    Intent.FLAG_ACTIVITY_NEW_TASK or
                                        Intent.FLAG_ACTIVITY_CLEAR_TOP or
                                        Intent.FLAG_ACTIVITY_SINGLE_TOP
                                )
                            }
                            runCatching { startActivity(ytHomeIntent) }
                        }
                    }
                    return
                } else if (detection.kind != YouTubeScreenKind.SHORTS_PLAYER && wasMutedForShorts) {
                    unmuteMediaAudio()
                    ShieldOverlayManager.dismissShortsOverlay(this)
                    wasMutedForShorts = false
                }

                if (detection.kind == YouTubeScreenKind.HOME_FEED &&
                    snapshot.settings.skipYoutubeHomeFeed &&
                    shortsBlocked
                ) {
                    if (tryClickSubscriptionsTab(rootNode)) {
                        return
                    }
                }
            }
        }

        // Evaluate whole-app blocking rules
        val appLabel = snapshot.blockedApps.find { it.packageName == pkg }?.label
            ?: snapshot.allowedApps.find { it.packageName == pkg }?.label
            ?: pkg.substringAfterLast('.').replaceFirstChar { it.uppercase() }

        val decision = BlockPolicy.evaluateApp(
            packageName = pkg,
            appLabel = appLabel,
            sessionActive = snapshot.sessionActive,
            onBreak = snapshot.onBreak,
            settings = snapshot.settings,
            blockedApps = snapshot.blockedApps,
            allowedApps = snapshot.allowedApps,
            isSystemOrHome = false
        )

        if (decision.shouldBlock) {
            redirectFromBlockedTarget(
                pkg = pkg,
                label = appLabel,
                reason = decision.reason,
                isShorts = false,
                isYoutubeApp = pkg == BlockPolicy.YOUTUBE_PACKAGE
            )
        }
    }

    private fun shortsFingerprint(root: UiNode): String {
        val parts = ArrayList<String>()
        fun visit(node: UiNode, depth: Int) {
            if (depth > 9 || parts.size >= 80) return
            val desc = node.contentDescription?.trim().orEmpty()
            val text = node.text?.trim().orEmpty()
            if (desc.length >= 3 && desc.lowercase() !in setOf("home", "shorts", "like", "dislike", "comments", "share", "subscribe")) {
                parts.add(desc.take(100))
            }
            if (text.length >= 5 && text.lowercase() !in setOf("home", "shorts", "like", "dislike", "comments", "share", "subscribe")) {
                parts.add(text.take(120))
            }
            node.children.forEach { visit(it, depth + 1) }
        }
        visit(root, 0)
        return parts.distinct().take(24).joinToString("|").hashCode().toString()
    }

    private fun returnToYouTubeHome(root: AccessibilityNodeInfo, message: String) {
        val clickedHome = tryClickHomeTab(root)
        if (!clickedHome) {
            val homeIntent = Intent(Intent.ACTION_VIEW, Uri.parse("https://www.youtube.com")).apply {
                setPackage(BlockPolicy.YOUTUBE_PACKAGE)
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP)
            }
            runCatching { startActivity(homeIntent) }
        }
        Toast.makeText(this, message, Toast.LENGTH_SHORT).show()
    }

    override fun onInterrupt() {
        usageHandler.removeCallbacks(usageTicker)
        DigitalLimitsCapsuleManager.hide(this)
        if (wasMutedForShorts) {
            unmuteMediaAudio()
            wasMutedForShorts = false
        }
    }

    override fun onDestroy() {
        usageHandler.removeCallbacks(usageTicker)
        if (wasMutedForShorts) {
            unmuteMediaAudio()
            wasMutedForShorts = false
        }
        super.onDestroy()
    }

    private fun muteMediaAudio() {
        val audioManager = getSystemService(Context.AUDIO_SERVICE) as? AudioManager
        runCatching {
            audioManager?.adjustStreamVolume(AudioManager.STREAM_MUSIC, AudioManager.ADJUST_MUTE, 0)
        }
    }

    private fun unmuteMediaAudio() {
        val audioManager = getSystemService(Context.AUDIO_SERVICE) as? AudioManager
        runCatching {
            audioManager?.adjustStreamVolume(AudioManager.STREAM_MUSIC, AudioManager.ADJUST_UNMUTE, 0)
        }
    }

    private fun redirectFromBlockedTarget(
        pkg: String,
        label: String,
        reason: String,
        isShorts: Boolean,
        isYoutubeApp: Boolean
    ) {
        val now = System.currentTimeMillis()

        // Always leave the blocked app immediately. Only throttle shield UI launches:
        // repeated accessibility events during one transition otherwise cause flicker.
        performGlobalAction(GLOBAL_ACTION_HOME)
        val shouldShowShield = pkg != lastShieldPackage || now - lastTriggerMs >= 1_500L
        if (!shouldShowShield) return
        lastTriggerMs = now
        lastShieldPackage = pkg

        val alert = ActiveShieldAlert(
            packageName = pkg,
            appLabel = label,
            reason = reason,
            isYoutubeShorts = isShorts,
            isYoutubeApp = isYoutubeApp,
            triggeredAt = now
        )
        performGlobalAction(GLOBAL_ACTION_HOME)
        ShieldOverlayManager.showShield(this, alert)
    }

    private fun tryClickHomeTab(root: AccessibilityNodeInfo): Boolean {
        val queue = ArrayDeque<AccessibilityNodeInfo>()
        queue.add(root)
        var visited = 0
        while (queue.isNotEmpty() && visited < 120) {
            val node = queue.removeFirst()
            visited++
            val label = (node.contentDescription ?: node.text)?.toString()?.trim()?.lowercase().orEmpty()
            if (label == "home" && node.isClickable) {
                return node.performAction(AccessibilityNodeInfo.ACTION_CLICK)
            }
            for (i in 0 until node.childCount) {
                node.getChild(i)?.let { queue.addLast(it) }
            }
        }
        return false
    }

    private fun tryClickSubscriptionsTab(root: AccessibilityNodeInfo): Boolean {
        val queue = ArrayDeque<AccessibilityNodeInfo>()
        queue.add(root)
        var visited = 0
        while (queue.isNotEmpty() && visited < 120) {
            val node = queue.removeFirst()
            visited++
            val label = (node.contentDescription ?: node.text)?.toString()?.trim()?.lowercase().orEmpty()
            if (label == "subscriptions" && node.isClickable) {
                return node.performAction(AccessibilityNodeInfo.ACTION_CLICK)
            }
            for (i in 0 until node.childCount) {
                node.getChild(i)?.let { queue.addLast(it) }
            }
        }
        return false
    }

    private fun toUiNode(node: AccessibilityNodeInfo, depth: Int): UiNode {
        if (depth >= 8) {
            return UiNode(
                viewId = node.viewIdResourceName,
                contentDescription = node.contentDescription?.toString(),
                text = node.text?.toString(),
                selected = node.isSelected
            )
        }
        val children = buildList {
            val limit = minOf(node.childCount, 24)
            for (i in 0 until limit) {
                node.getChild(i)?.let { add(toUiNode(it, depth + 1)) }
            }
        }
        return UiNode(
            viewId = node.viewIdResourceName,
            contentDescription = node.contentDescription?.toString(),
            text = node.text?.toString(),
            selected = node.isSelected,
            children = children
        )
    }

    companion object {
        const val EXTRA_SHIELD_TRIGGERED = "extra_shield_triggered"
    }
}
