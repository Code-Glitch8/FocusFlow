package com.example.domain

import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.view.inputmethod.InputMethodManager
import com.example.data.local.AllowedAppEntity
import com.example.data.local.BlockedAppEntity
import com.example.model.AppSettings
import com.example.model.BlockDecision
import com.example.model.ShortsMode

object BlockPolicy {

    const val YOUTUBE_PACKAGE = "com.google.android.youtube"

    val STATIC_ESSENTIAL_PACKAGES = setOf(
        "android",
        "com.aistudio.focusflow.k7m2xp",
        "com.example",
        // System phone, dialer, telecom
        "com.android.phone",
        "com.android.dialer",
        "com.google.android.dialer",
        "com.android.server.telecom",
        "com.samsung.android.dialer",
        "com.samsung.android.incallui",
        // System UI & Settings
        "com.android.settings",
        "com.android.systemui",
        "com.android.contacts",
        "com.google.android.contacts",
        // Package installer & permission controllers
        "com.android.packageinstaller",
        "com.google.android.packageinstaller",
        "com.android.permissioncontroller",
        "com.google.android.permissioncontroller",
        // Popular standard launchers
        "com.google.android.apps.nexuslauncher",
        "com.android.launcher",
        "com.android.launcher3",
        "com.sec.android.app.launcher",
        "com.miui.home",
        "com.huawei.android.launcher",
        "com.oppo.launcher",
        "com.coloros.launcher",
        "com.bbk.launcher2",
        "com.vivo.launcher",
        "net.oneplus.launcher",
        "com.teslacoilsw.launcher",
        "com.actionlauncher.playstore",
        "com.microsoft.launcher",
        "com.nothing.launcher",
        // Virtual Keyboards / IMEs
        "com.google.android.inputmethod.latin",
        "com.sec.android.inputmethod",
        "com.touchtype.swiftkey",
        "com.samsung.android.honeyboard"
    )

    // Backwards compatibility alias
    val ESSENTIAL_PACKAGES = STATIC_ESSENTIAL_PACKAGES

    /**
     * Dynamically verifies whether a package belongs to essential system services,
     * the phone's home screen launcher, or an active input method editor (keyboard).
     * Launchers and system essentials must never be blocked to prevent inescapable lockouts.
     */
    fun isEssentialOrLauncher(context: Context, packageName: String): Boolean {
        if (packageName in STATIC_ESSENTIAL_PACKAGES) return true
        if (packageName == context.packageName) return true
        if (packageName.isBlank()) return true

        val pm = context.packageManager
        val homeIntent = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)

        val isLauncher = runCatching {
            val resolveList = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                pm.queryIntentActivities(
                    homeIntent,
                    PackageManager.ResolveInfoFlags.of(PackageManager.MATCH_DEFAULT_ONLY.toLong())
                )
            } else {
                @Suppress("DEPRECATION")
                pm.queryIntentActivities(homeIntent, PackageManager.MATCH_DEFAULT_ONLY)
            }
            if (resolveList.any { it.activityInfo?.packageName == packageName }) {
                return@runCatching true
            }

            val defaultHome = pm.resolveActivity(homeIntent, PackageManager.MATCH_DEFAULT_ONLY)
            defaultHome?.activityInfo?.packageName == packageName
        }.getOrDefault(false)

        if (isLauncher) return true

        val isIme = runCatching {
            val imm = context.getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager
            imm?.enabledInputMethodList?.any { it.packageName == packageName } == true
        }.getOrDefault(false)

        return isIme
    }

    fun evaluateApp(
        packageName: String,
        appLabel: String,
        sessionActive: Boolean,
        onBreak: Boolean,
        settings: AppSettings,
        blockedApps: List<BlockedAppEntity>,
        allowedApps: List<AllowedAppEntity>,
        isSystemOrHome: Boolean = false
    ): BlockDecision {
        if (!sessionActive) {
            return BlockDecision(
                shouldBlock = false,
                reason = "No active focus session.",
                packageName = packageName,
                appLabel = appLabel
            )
        }

        if (isSystemOrHome || packageName in STATIC_ESSENTIAL_PACKAGES) {
            return BlockDecision(
                shouldBlock = false,
                reason = "Essential system service or home launcher is always allowed.",
                packageName = packageName,
                appLabel = appLabel
            )
        }

        val blockedEntry = blockedApps.find { it.packageName == packageName }
        val isAllowed = allowedApps.any { it.packageName == packageName }

        if (packageName == YOUTUBE_PACKAGE && settings.blockYoutubeApp) {
            val blockNow = !onBreak || settings.blockYoutubeAppDuringBreaks || (blockedEntry?.blockedDuringBreak == true)
            return BlockDecision(
                shouldBlock = blockNow,
                reason = if (blockNow) {
                    if (onBreak && (settings.blockYoutubeAppDuringBreaks || blockedEntry?.blockedDuringBreak == true)) {
                        "YouTube is locked even during breaks."
                    } else {
                        "YouTube app is blocked during focus sessions."
                    }
                } else {
                    "YouTube is temporarily allowed during your break."
                },
                packageName = packageName,
                appLabel = appLabel
            )
        }

        if (isAllowed) {
            return BlockDecision(
                shouldBlock = false,
                reason = "Listed in Allowed study apps.",
                packageName = packageName,
                appLabel = appLabel
            )
        }

        if (settings.blockAllExceptAllowed && !onBreak) {
            return BlockDecision(
                shouldBlock = true,
                reason = "Strict allowlist mode blocks non-essential apps during focus.",
                packageName = packageName,
                appLabel = appLabel
            )
        }

        if (blockedEntry != null) {
            val blockNow = !onBreak || blockedEntry.blockedDuringBreak
            return BlockDecision(
                shouldBlock = blockNow,
                reason = if (blockNow) {
                    if (onBreak) {
                        "$appLabel stays locked even during breaks."
                    } else {
                        "$appLabel is on your blocklist during focus."
                    }
                } else {
                    "$appLabel is allowed during your break."
                },
                packageName = packageName,
                appLabel = appLabel
            )
        }

        return BlockDecision(
            shouldBlock = false,
            reason = "Not on blocklist.",
            packageName = packageName,
            appLabel = appLabel
        )
    }

    fun shouldBlockYoutubeShorts(
        mode: ShortsMode,
        sessionActive: Boolean,
        onBreak: Boolean
    ): Boolean = when (mode) {
        ShortsMode.OFF -> false
        ShortsMode.ALWAYS -> true
        ShortsMode.DURING_SESSIONS -> sessionActive && !onBreak
    }
}
