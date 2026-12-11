package com.example.nativebridge

import android.content.Context
import android.graphics.PixelFormat
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.view.Gravity
import android.view.View
import android.view.WindowManager
import android.widget.TextView
import com.example.domain.BlockPolicy

/**
 * Optional FocusFlow-owned floating pill. It cannot become the proprietary realme Mini Capsule;
 * it is an overlay fallback shown only while a limited app is foregrounded.
 */
object DigitalLimitsCapsuleManager {
    private val handler = Handler(Looper.getMainLooper())
    private var windowManager: WindowManager? = null
    private var capsule: TextView? = null
    private var expanded = false
    private var lastCompact = ""
    private var lastExpanded = ""

    fun sync(context: Context, packageName: String) {
        val app = context.applicationContext
        if (!DigitalLimitsStore.capsuleEnabled(app) || !Settings.canDrawOverlays(app)) {
            hide(app)
            return
        }

        val group = DigitalLimitsStore.statusForPackage(app, packageName)
        val shorts = if (packageName == BlockPolicy.YOUTUBE_PACKAGE) DigitalLimitsStore.shortsStatus(app) else null
        if (group == null && (shorts == null || !shorts.enabled)) {
            hide(app)
            return
        }

        val compact = when {
            shorts?.enabled == true -> "SHORTS ${shorts.count}/${shorts.limit}"
            group?.exhausted == true -> "${group.group.name.uppercase()} · LOCKED"
            group != null -> "${group.group.name} · ${format(group.remainingMs)} left"
            else -> "FOCUSFLOW"
        }
        val expandedText = buildList {
            if (shorts?.enabled == true) {
                add("YouTube Shorts: ${shorts.count}/${shorts.limit} · ${(shorts.limit - shorts.count).coerceAtLeast(0)} left")
            }
            if (group != null) {
                add("${group.group.name}: ${if (group.exhausted) "daily limit reached" else "${format(group.remainingMs)} remaining"}")
            }
            add("Daily reset · 12:00 AM")
        }.joinToString("  •  ")

        handler.post {
            lastCompact = compact
            lastExpanded = expandedText
            val view = capsule ?: createCapsule(app).also { capsule = it }
            view.text = if (expanded) lastExpanded else lastCompact
            if (view.parent == null) {
                val wm = app.getSystemService(Context.WINDOW_SERVICE) as? WindowManager ?: return@post
                windowManager = wm
                val density = app.resources.displayMetrics.density
                val type = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                    WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY
                } else {
                    @Suppress("DEPRECATION")
                    WindowManager.LayoutParams.TYPE_PHONE
                }
                val params = WindowManager.LayoutParams(
                    WindowManager.LayoutParams.WRAP_CONTENT,
                    WindowManager.LayoutParams.WRAP_CONTENT,
                    type,
                    WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                        WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL or
                        WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN,
                    PixelFormat.TRANSLUCENT
                ).apply {
                    gravity = Gravity.TOP or Gravity.CENTER_HORIZONTAL
                    y = (5 * density).toInt()
                }
                runCatching { wm.addView(view, params) }
            }
        }
    }

    private fun createCapsule(context: Context): TextView {
        val density = context.resources.displayMetrics.density
        return TextView(context).apply {
            setTextColor(android.graphics.Color.WHITE)
            textSize = 11.5f
            typeface = Typeface.create("sans-serif-medium", Typeface.BOLD)
            gravity = Gravity.CENTER
            maxLines = 2
            setPadding((14 * density).toInt(), (7 * density).toInt(), (14 * density).toInt(), (7 * density).toInt())
            background = GradientDrawable().apply {
                setColor(android.graphics.Color.rgb(12, 14, 18))
                cornerRadius = 40 * density
                setStroke((1 * density).toInt(), android.graphics.Color.rgb(75, 82, 94))
            }
            elevation = 8 * density
            isClickable = true
            isFocusable = false
            contentDescription = "FocusFlow daily limits capsule. Tap to expand."
            setOnClickListener {
                expanded = !expanded
                text = if (expanded) lastExpanded else lastCompact
            }
            setOnLongClickListener {
                expanded = !expanded
                text = if (expanded) lastExpanded else lastCompact
                true
            }
        }
    }

    fun hide(context: Context) {
        handler.post {
            val wm = windowManager ?: (context.applicationContext.getSystemService(Context.WINDOW_SERVICE) as? WindowManager)
            capsule?.let { view -> runCatching { wm?.removeView(view) } }
            capsule = null
            windowManager = null
            expanded = false
            lastCompact = ""
            lastExpanded = ""
        }
    }

    private fun format(ms: Long): String {
        val minutes = ms.coerceAtLeast(0L) / 60_000L
        return "${minutes / 60}h ${minutes % 60}m"
    }
}
