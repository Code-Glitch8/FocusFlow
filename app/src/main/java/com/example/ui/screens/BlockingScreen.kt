package com.example.ui.screens

import android.Manifest
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.AccessibilityNew
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Apps
import androidx.compose.material.icons.filled.Block
import androidx.compose.material.icons.filled.BugReport
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Coffee
import androidx.compose.material.icons.filled.Layers
import androidx.compose.material.icons.filled.Notifications
import androidx.compose.material.icons.filled.QueryStats
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Security
import androidx.compose.material.icons.filled.Shield
import androidx.compose.material.icons.filled.SmartDisplay
import androidx.compose.material.icons.filled.TouchApp
import androidx.compose.material.icons.filled.VerifiedUser
import androidx.compose.material.icons.filled.Warning
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.FilterChipDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.compose.LocalLifecycleOwner
import com.example.data.local.BreakConfigEntity
import com.example.domain.YouTubeUiClassifier
import com.example.model.AppCategory
import com.example.model.CatalogApp
import com.example.model.AppSettings
import com.example.model.ShortsMode
import com.example.model.YouTubeDetectionResult
import com.example.nativebridge.ShieldStateBridge
import com.example.nativebridge.DigitalLimitsStore
import com.example.nativebridge.DigitalLimitsCapsuleManager
import com.example.ui.FocusFlowUiState
import com.example.ui.components.AppGuardBar
import com.example.ui.components.CatalogAppIcon
import com.example.ui.components.FocusFlowCard
import com.example.ui.components.SectionHeader
import kotlinx.coroutines.delay

/**
 * Returns every installed app that exposes a launcher entry point.
 *
 * The manifest declares a launcher-intent <queries> entry, so this works with
 * Android package visibility without requesting the restricted QUERY_ALL_PACKAGES
 * permission. Apps without a launcher icon are intentionally excluded because
 * they are not normal user-launchable targets for the blocking list.
 */
private fun loadInstalledLauncherApps(context: Context): List<CatalogApp> {
    val pm = context.packageManager
    val launcherIntent = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER)
    return runCatching {
        pm.queryIntentActivities(launcherIntent, 0)
            .mapNotNull { resolveInfo ->
                val activityInfo = resolveInfo.activityInfo ?: return@mapNotNull null
                val packageName = activityInfo.packageName
                if (packageName == context.packageName) return@mapNotNull null
                val label = runCatching {
                    activityInfo.applicationInfo.loadLabel(pm).toString()
                }.getOrDefault(packageName.substringAfterLast('.'))
                val key = packageName.lowercase()
                val category = when {
                    listOf("roblox", "supercell", "minecraft", "game").any(key::contains) -> AppCategory.GAME
                    listOf("youtube", "netflix", "spotify", "primevideo", "disney", "hotstar", "twitch").any(key::contains) -> AppCategory.ENTERTAINMENT
                    listOf("instagram", "facebook", "snapchat", "twitter", "reddit", "discord", "telegram", "whatsapp", "threads").any(key::contains) -> AppCategory.SOCIAL
                    else -> AppCategory.CUSTOM
                }
                CatalogApp(packageName, label, category)
            }
            .distinctBy { it.packageName }
            .sortedBy { it.label.lowercase() }
    }.getOrDefault(emptyList())
}

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun BlockingScreen(
    state: FocusFlowUiState,
    onBack: () -> Unit,
    onRefreshPermissions: () -> Unit,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit,
    onSaveBreakConfig: (BreakConfigEntity) -> Unit,
    onToggleBlockedApp: (String, String, AppCategory, Boolean) -> Unit,
    onSetBlockedDuringBreak: (String, Boolean) -> Unit,
    onToggleAllowedApp: (String, String, AppCategory, Boolean) -> Unit,
    onAddCustomApp: (String, String, AppCategory, Boolean) -> Unit,
    onTestGuardTarget: (String, String, Boolean) -> Unit,
    onDismissGuardBanner: () -> Unit,
    onOpenDetectorTest: () -> Unit
) {
    BackHandler(onBack = onBack)
    val context = LocalContext.current
    val lifecycleOwner = LocalLifecycleOwner.current

    DisposableEffect(lifecycleOwner) {
        val observer = LifecycleEventObserver { _, event ->
            if (event == Lifecycle.Event.ON_RESUME) onRefreshPermissions()
        }
        lifecycleOwner.lifecycle.addObserver(observer)
        onDispose { lifecycleOwner.lifecycle.removeObserver(observer) }
    }

    val notifLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { onRefreshPermissions() }

    var searchQuery by remember { mutableStateOf("") }
    var selectedCategory by remember { mutableStateOf<AppCategory?>(null) }
    var showAddAppDialog by remember { mutableStateOf(false) }
    var installedLauncherApps by remember { mutableStateOf(loadInstalledLauncherApps(context)) }

    DisposableEffect(lifecycleOwner, context) {
        val observer = LifecycleEventObserver { _, event ->
            if (event == Lifecycle.Event.ON_RESUME) {
                onRefreshPermissions()
                installedLauncherApps = loadInstalledLauncherApps(context)
            }
        }
        lifecycleOwner.lifecycle.addObserver(observer)
        onDispose { lifecycleOwner.lifecycle.removeObserver(observer) }
    }

    val completeCatalog = remember(state.allCatalogApps, installedLauncherApps) {
        val merged = linkedMapOf<String, CatalogApp>()
        state.allCatalogApps.forEach { merged[it.packageName] = it }
        installedLauncherApps.forEach { app -> merged.putIfAbsent(app.packageName, app) }
        merged.values.sortedBy { it.label.lowercase() }
    }

    val filteredCatalog = remember(completeCatalog, searchQuery, selectedCategory) {
        completeCatalog.filter { app ->
            (selectedCategory == null || app.category == selectedCategory) &&
                (searchQuery.isBlank() || app.label.contains(searchQuery, ignoreCase = true) ||
                    app.packageName.contains(searchQuery, ignoreCase = true))
        }
    }

    val coreShieldsReady = state.permissionHealth.overlayGranted &&
        (state.permissionHealth.accessibilityEnabled || state.permissionHealth.usageStatsGranted)

    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text("App & YouTube Shield") },
                navigationIcon = {
                    IconButton(onClick = onBack, modifier = Modifier.testTag("blocking_back_button")) {
                        Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = "Back")
                    }
                },
                actions = {
                    IconButton(
                        onClick = { showAddAppDialog = true },
                        modifier = Modifier.testTag("blocking_add_custom_app")
                    ) {
                        Icon(Icons.Filled.Add, contentDescription = "Add custom app")
                    }
                }
            )
        }
    ) { padding ->
        LazyColumn(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding),
            contentPadding = PaddingValues(20.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp)
        ) {
            // Hero Shield Status Overview
            item {
                FocusFlowCard(
                    modifier = Modifier.fillMaxWidth(),
                    containerColor = if (coreShieldsReady) {
                        MaterialTheme.colorScheme.primaryContainer.copy(alpha = 0.22f)
                    } else {
                        MaterialTheme.colorScheme.surface
                    },
                    borderColor = if (coreShieldsReady) {
                        MaterialTheme.colorScheme.primary.copy(alpha = 0.45f)
                    } else {
                        MaterialTheme.colorScheme.outlineVariant
                    }
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Box(
                            modifier = Modifier
                                .size(46.dp)
                                .clip(RoundedCornerShape(14.dp))
                                .background(
                                    if (coreShieldsReady) MaterialTheme.colorScheme.primaryContainer
                                    else MaterialTheme.colorScheme.errorContainer
                                ),
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                imageVector = Icons.Filled.Shield,
                                contentDescription = "Shield status",
                                tint = if (coreShieldsReady) MaterialTheme.colorScheme.primary
                                else MaterialTheme.colorScheme.error,
                                modifier = Modifier.size(24.dp)
                            )
                        }
                        Spacer(Modifier.width(14.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = if (coreShieldsReady) "Focus Shield ready" else "Permissions needed",
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.SemiBold
                            )
                            Text(
                                text = if (coreShieldsReady) {
                                    "Distracting apps & Shorts will close immediately and display the shield screen."
                                } else {
                                    "Grant Accessibility (or Usage Access) + Display over other apps below."
                                },
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                    }
                    Spacer(Modifier.height(12.dp))
                    FlowRow(
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        StatusSummaryPill(
                            icon = Icons.Filled.Block,
                            label = "${state.blockedApps.size} blocked",
                            tint = MaterialTheme.colorScheme.error
                        )
                        StatusSummaryPill(
                            icon = Icons.Filled.VerifiedUser,
                            label = "${state.allowedApps.size} allowed",
                            tint = MaterialTheme.colorScheme.secondary
                        )
                        StatusSummaryPill(
                            icon = Icons.Filled.SmartDisplay,
                            label = "Shorts: ${state.settings.blockYoutubeShorts.label}",
                            tint = Color(0xFFFF5252)
                        )
                    }
                }
            }

            // Android System Permissions
            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    IconSectionHeader(
                        icon = Icons.Filled.Security,
                        tint = MaterialTheme.colorScheme.primary,
                        title = "Android Shield Permissions"
                    )
                    PermissionRow(
                        icon = Icons.Filled.AccessibilityNew,
                        title = "Accessibility Service",
                        subtitle = "Detects blocked apps and YouTube Shorts without logging keystrokes.",
                        granted = state.permissionHealth.accessibilityEnabled,
                        buttonLabel = "Open settings",
                        onClick = { ShieldStateBridge.openAccessibilitySettings(context) }
                    )
                    Spacer(Modifier.height(12.dp))
                    PermissionRow(
                        icon = Icons.Filled.QueryStats,
                        title = "Usage Access",
                        subtitle = "Fallback foreground app detection when Accessibility is off.",
                        granted = state.permissionHealth.usageStatsGranted,
                        buttonLabel = "Grant access",
                        onClick = { ShieldStateBridge.openUsageAccessSettings(context) }
                    )
                    Spacer(Modifier.height(12.dp))
                    PermissionRow(
                        icon = Icons.Filled.Layers,
                        title = "Display over other apps",
                        subtitle = "Shows the Focus Shield & auto-blending floating timer circle across apps.",
                        granted = state.permissionHealth.overlayGranted,
                        buttonLabel = "Allow overlay",
                        onClick = { ShieldStateBridge.openOverlaySettings(context) }
                    )
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                        Spacer(Modifier.height(12.dp))
                        PermissionRow(
                            icon = Icons.Filled.Notifications,
                            title = "Notifications",
                            subtitle = "Keeps live focus & break countdown active in the status bar.",
                            granted = state.permissionHealth.notificationsGranted,
                            buttonLabel = "Allow",
                            onClick = { notifLauncher.launch(Manifest.permission.POST_NOTIFICATIONS) }
                        )
                    }
                }
            }

            // Live App Guard Tester
            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    IconSectionHeader(
                        icon = Icons.Filled.TouchApp,
                        tint = MaterialTheme.colorScheme.secondary,
                        title = "Test YouTube & App Shield right now"
                    )
                    AppGuardBar(
                        sessionActive = state.activeSession != null,
                        onBreak = state.activeTime?.isOnBreak == true,
                        settings = state.settings,
                        blockedApps = state.blockedApps,
                        allowedApps = state.allowedApps,
                        statusBanner = state.guardStatusBanner,
                        onDismissBanner = onDismissGuardBanner,
                        onTestTarget = onTestGuardTarget
                    )
                }
            }

            // YouTube & Shorts Independent Controls
            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    IconSectionHeader(
                        icon = Icons.Filled.SmartDisplay,
                        tint = Color(0xFFFF5252),
                        title = "YouTube & Shorts (independent controls)"
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("Block the entire YouTube app", style = MaterialTheme.typography.titleMedium)
                            Text(
                                "Shows Focus Shield when opening YouTube during focus sessions. Turn off to block only Shorts.",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        Spacer(Modifier.width(8.dp))
                        Switch(
                            checked = state.settings.blockYoutubeApp,
                            onCheckedChange = { checked ->
                                onUpdateSettings { it.copy(blockYoutubeApp = checked) }
                            },
                            modifier = Modifier.testTag("blocking_yt_app_switch")
                        )
                    }
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        modifier = Modifier.padding(top = 6.dp)
                    ) {
                        Checkbox(
                            checked = state.settings.blockYoutubeAppDuringBreaks,
                            onCheckedChange = { checked ->
                                onUpdateSettings { it.copy(blockYoutubeAppDuringBreaks = checked) }
                            },
                            enabled = state.settings.blockYoutubeApp
                        )
                        Text("Keep YouTube blacklisted even during breaks", style = MaterialTheme.typography.bodySmall)
                    }

                    Spacer(Modifier.height(12.dp))
                    Text("Block YouTube Shorts only", style = MaterialTheme.typography.titleMedium)
                    Text(
                        "Regular YouTube videos and search stay open while Shorts is blocked.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Spacer(Modifier.height(8.dp))
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        ShortsMode.entries.forEach { sm ->
                            FilterChip(
                                selected = state.settings.blockYoutubeShorts == sm,
                                onClick = { onUpdateSettings { it.copy(blockYoutubeShorts = sm) } },
                                label = { Text(sm.label) },
                                modifier = Modifier.testTag("blocking_shorts_${sm.name.lowercase()}")
                            )
                        }
                    }

                    Spacer(Modifier.height(10.dp))
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("Skip the Home feed", style = MaterialTheme.typography.titleMedium)
                            Text(
                                "When YouTube opens on Home, jump to Subscriptions instead.",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        Spacer(Modifier.width(8.dp))
                        Switch(
                            checked = state.settings.skipYoutubeHomeFeed,
                            onCheckedChange = { checked ->
                                onUpdateSettings { it.copy(skipYoutubeHomeFeed = checked) }
                            },
                            modifier = Modifier.testTag("blocking_skip_home_switch")
                        )
                    }

                    Spacer(Modifier.height(12.dp))
                    OutlinedButton(
                        onClick = onOpenDetectorTest,
                        modifier = Modifier.height(44.dp).testTag("blocking_test_detector_button"),
                        shape = RoundedCornerShape(12.dp)
                    ) {
                        Icon(Icons.Filled.BugReport, contentDescription = null, modifier = Modifier.size(18.dp))
                        Spacer(Modifier.width(8.dp))
                        Text("Test the YouTube detector")
                    }
                }
            }

            // Daily shared app-group budgets and a separate Shorts counter.
            item {
                DailyLimitsCard(context = context, apps = completeCatalog, overlayGranted = state.permissionHealth.overlayGranted)
            }

            // Strict Allowlist Mode
            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    IconSectionHeader(
                        icon = Icons.Filled.VerifiedUser,
                        tint = MaterialTheme.colorScheme.secondary,
                        title = "Strict allowlist mode"
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("Block all non-essential apps except allowed", style = MaterialTheme.typography.titleMedium)
                            Text(
                                "Phone, Dialer, Settings, Contacts, and FocusFlow always stay reachable.",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        Spacer(Modifier.width(8.dp))
                        Switch(
                            checked = state.settings.blockAllExceptAllowed,
                            onCheckedChange = { checked ->
                                onUpdateSettings { it.copy(blockAllExceptAllowed = checked) }
                            },
                            modifier = Modifier.testTag("blocking_allowlist_switch")
                        )
                    }
                }
            }

            // Earned Breaks Config
            item {
                val bc = state.breakConfig
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    IconSectionHeader(
                        icon = Icons.Filled.Coffee,
                        tint = MaterialTheme.colorScheme.primary,
                        title = "Earned break rules"
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Text("Enable earned study breaks", style = MaterialTheme.typography.titleMedium)
                        Switch(
                            checked = bc.enabled,
                            onCheckedChange = { onSaveBreakConfig(bc.copy(enabled = it)) }
                        )
                    }
                    if (bc.enabled) {
                        Spacer(Modifier.height(10.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            StepperField(
                                label = "Tasks / short break",
                                value = bc.tasksForShortBreak,
                                onChange = { v -> onSaveBreakConfig(bc.copy(tasksForShortBreak = v.coerceIn(1, 10))) },
                                modifier = Modifier.weight(1f)
                            )
                            StepperField(
                                label = "Short break (min)",
                                value = bc.shortBreakMinutes,
                                onChange = { v -> onSaveBreakConfig(bc.copy(shortBreakMinutes = v.coerceIn(1, 30))) },
                                modifier = Modifier.weight(1f)
                            )
                        }
                        Spacer(Modifier.height(8.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                            StepperField(
                                label = "Tasks / long break",
                                value = bc.tasksForLongBreak,
                                onChange = { v -> onSaveBreakConfig(bc.copy(tasksForLongBreak = v.coerceIn(2, 20))) },
                                modifier = Modifier.weight(1f)
                            )
                            StepperField(
                                label = "Long break (min)",
                                value = bc.longBreakMinutes,
                                onChange = { v -> onSaveBreakConfig(bc.copy(longBreakMinutes = v.coerceIn(5, 60))) },
                                modifier = Modifier.weight(1f)
                            )
                        }
                    }
                }
            }

            // App Catalog Header + Search + Category Filter
            item {
                IconSectionHeader(
                    icon = Icons.Filled.Apps,
                    tint = MaterialTheme.colorScheme.primary,
                    title = "App blocklist & allowlist (${filteredCatalog.size})"
                )
                OutlinedTextField(
                    value = searchQuery,
                    onValueChange = { searchQuery = it },
                    label = { Text("Search apps or package names") },
                    leadingIcon = {
                        Icon(Icons.Filled.Search, contentDescription = null)
                    },
                    singleLine = true,
                    shape = RoundedCornerShape(14.dp),
                    modifier = Modifier.fillMaxWidth()
                )
                Spacer(Modifier.height(8.dp))
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(
                        selected = selectedCategory == null,
                        onClick = { selectedCategory = null },
                        label = { Text("All") }
                    )
                    AppCategory.entries.forEach { cat ->
                        FilterChip(
                            selected = selectedCategory == cat,
                            onClick = { selectedCategory = cat },
                            label = { Text(cat.label) }
                        )
                    }
                }
            }

            // App Catalog Cards with real / stylized icons & Block/Allow controls
            items(filteredCatalog, key = { it.packageName }) { app ->
                val blockedEntry = state.blockedApps.find { it.packageName == app.packageName }
                val isBlocked = blockedEntry != null
                val isAllowed = state.allowedApps.any { it.packageName == app.packageName }

                FocusFlowCard(
                    modifier = Modifier.fillMaxWidth(),
                    borderColor = when {
                        isBlocked -> MaterialTheme.colorScheme.error.copy(alpha = 0.45f)
                        isAllowed -> MaterialTheme.colorScheme.secondary.copy(alpha = 0.45f)
                        else -> MaterialTheme.colorScheme.outlineVariant
                    }
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        CatalogAppIcon(
                            packageName = app.packageName,
                            label = app.label,
                            category = app.category,
                            isBlocked = isBlocked,
                            isAllowed = isAllowed,
                            size = 44.dp
                        )
                        Spacer(Modifier.width(12.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = app.label,
                                style = MaterialTheme.typography.titleMedium,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = "${app.category.label} · ${app.packageName}",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                    }

                    Spacer(Modifier.height(10.dp))
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        FilterChip(
                            selected = isBlocked,
                            onClick = { onToggleBlockedApp(app.packageName, app.label, app.category, !isBlocked) },
                            leadingIcon = {
                                Icon(
                                    imageVector = Icons.Filled.Block,
                                    contentDescription = null,
                                    modifier = Modifier.size(16.dp)
                                )
                            },
                            label = { Text(if (isBlocked) "Blocked" else "Block") },
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = MaterialTheme.colorScheme.errorContainer,
                                selectedLabelColor = MaterialTheme.colorScheme.onErrorContainer,
                                selectedLeadingIconColor = MaterialTheme.colorScheme.error
                            ),
                            modifier = Modifier.weight(1f).testTag("app_block_${app.packageName}")
                        )
                        FilterChip(
                            selected = isAllowed,
                            onClick = { onToggleAllowedApp(app.packageName, app.label, app.category, !isAllowed) },
                            leadingIcon = {
                                Icon(
                                    imageVector = Icons.Filled.CheckCircle,
                                    contentDescription = null,
                                    modifier = Modifier.size(16.dp)
                                )
                            },
                            label = { Text(if (isAllowed) "Allowed" else "Allow") },
                            colors = FilterChipDefaults.filterChipColors(
                                selectedContainerColor = MaterialTheme.colorScheme.secondaryContainer,
                                selectedLabelColor = MaterialTheme.colorScheme.onSecondaryContainer,
                                selectedLeadingIconColor = MaterialTheme.colorScheme.secondary
                            ),
                            modifier = Modifier.weight(1f).testTag("app_allow_${app.packageName}")
                        )
                    }

                    if (isBlocked && blockedEntry != null) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            modifier = Modifier.padding(top = 4.dp)
                        ) {
                            Checkbox(
                                checked = blockedEntry.blockedDuringBreak,
                                onCheckedChange = { onSetBlockedDuringBreak(app.packageName, it) }
                            )
                            Text("Keep locked even during breaks", style = MaterialTheme.typography.bodySmall)
                        }
                    }
                }
            }

            item { Spacer(Modifier.height(24.dp)) }
        }
    }

    if (showAddAppDialog) {
        var pkg by remember { mutableStateOf("") }
        var label by remember { mutableStateOf("") }
        var addToBlocked by remember { mutableStateOf(true) }
        AlertDialog(
            onDismissRequest = { showAddAppDialog = false },
            title = { Text("Add custom app") },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    OutlinedTextField(
                        value = label,
                        onValueChange = { label = it },
                        label = { Text("App name (e.g. AnkiDroid)") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    OutlinedTextField(
                        value = pkg,
                        onValueChange = { pkg = it },
                        label = { Text("Package name (e.g. com.ichi2.anki)") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        FilterChip(selected = addToBlocked, onClick = { addToBlocked = true }, label = { Text("Add to Blocklist") })
                        FilterChip(selected = !addToBlocked, onClick = { addToBlocked = false }, label = { Text("Add to Allowlist") })
                    }
                }
            },
            confirmButton = {
                Button(
                    onClick = {
                        onAddCustomApp(pkg, label, AppCategory.CUSTOM, addToBlocked)
                        showAddAppDialog = false
                    },
                    enabled = pkg.isNotBlank()
                ) { Text("Add") }
            },
            dismissButton = {
                TextButton(onClick = { showAddAppDialog = false }) { Text("Cancel") }
            }
        )
    }
}

@Composable
private fun IconSectionHeader(
    icon: ImageVector,
    tint: Color,
    title: String
) {
    Row(
        verticalAlignment = Alignment.CenterVertically,
        modifier = Modifier.padding(bottom = 10.dp)
    ) {
        Box(
            modifier = Modifier
                .size(28.dp)
                .clip(RoundedCornerShape(8.dp))
                .background(tint.copy(alpha = 0.14f)),
            contentAlignment = Alignment.Center
        ) {
            Icon(
                imageVector = icon,
                contentDescription = null,
                tint = tint,
                modifier = Modifier.size(16.dp)
            )
        }
        Spacer(Modifier.width(8.dp))
        Text(
            text = title.uppercase(),
            style = MaterialTheme.typography.labelSmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant
        )
    }
}

@Composable
private fun StatusSummaryPill(
    icon: ImageVector,
    label: String,
    tint: Color
) {
    Surface(
        shape = RoundedCornerShape(999.dp),
        color = tint.copy(alpha = 0.12f),
        border = BorderStroke(1.dp, tint.copy(alpha = 0.28f))
    ) {
        Row(
            modifier = Modifier.padding(horizontal = 10.dp, vertical = 5.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Icon(
                imageVector = icon,
                contentDescription = null,
                tint = tint,
                modifier = Modifier.size(14.dp)
            )
            Spacer(Modifier.width(5.dp))
            Text(
                text = label,
                style = MaterialTheme.typography.labelSmall,
                color = MaterialTheme.colorScheme.onSurface
            )
        }
    }
}

@Composable
private fun PermissionRow(
    icon: ImageVector,
    title: String,
    subtitle: String,
    granted: Boolean,
    buttonLabel: String,
    onClick: () -> Unit
) {
    Surface(
        shape = RoundedCornerShape(12.dp),
        color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.35f),
        border = BorderStroke(
            1.dp,
            if (granted) MaterialTheme.colorScheme.secondary.copy(alpha = 0.35f)
            else MaterialTheme.colorScheme.outlineVariant
        )
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Box(
                modifier = Modifier
                    .size(38.dp)
                    .clip(RoundedCornerShape(10.dp))
                    .background(
                        if (granted) MaterialTheme.colorScheme.secondaryContainer
                        else MaterialTheme.colorScheme.primaryContainer
                    ),
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = icon,
                    contentDescription = title,
                    tint = if (granted) MaterialTheme.colorScheme.secondary else MaterialTheme.colorScheme.primary,
                    modifier = Modifier.size(20.dp)
                )
            }
            Spacer(Modifier.width(12.dp))
            Column(modifier = Modifier.weight(1f)) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        text = title,
                        style = MaterialTheme.typography.titleSmall,
                        modifier = Modifier.weight(1f, fill = false)
                    )
                    Spacer(Modifier.width(6.dp))
                    Icon(
                        imageVector = if (granted) Icons.Filled.CheckCircle else Icons.Filled.Warning,
                        contentDescription = if (granted) "Enabled" else "Required",
                        tint = if (granted) MaterialTheme.colorScheme.secondary else MaterialTheme.colorScheme.error,
                        modifier = Modifier.size(15.dp)
                    )
                }
                Spacer(Modifier.height(2.dp))
                Text(
                    text = subtitle,
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
            Spacer(Modifier.width(8.dp))
            OutlinedButton(
                onClick = onClick,
                modifier = Modifier.height(40.dp),
                contentPadding = PaddingValues(horizontal = 12.dp, vertical = 4.dp),
                shape = RoundedCornerShape(10.dp)
            ) {
                Text(if (granted) "Manage" else buttonLabel, style = MaterialTheme.typography.labelMedium)
            }
        }
    }
}

@Composable
private fun StepperField(
    label: String,
    value: Int,
    onChange: (Int) -> Unit,
    modifier: Modifier = Modifier
) {
    Surface(
        modifier = modifier,
        shape = RoundedCornerShape(12.dp),
        color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.4f),
        border = BorderStroke(1.dp, MaterialTheme.colorScheme.outlineVariant)
    ) {
        Column(modifier = Modifier.padding(10.dp)) {
            Text(label, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
            Spacer(Modifier.height(6.dp))
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                IconButton(
                    onClick = { onChange(value - 1) },
                    modifier = Modifier.size(40.dp)
                ) {
                    Icon(Icons.Filled.Remove, contentDescription = "Decrease $label")
                }
                Text(value.toString(), style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                IconButton(
                    onClick = { onChange(value + 1) },
                    modifier = Modifier.size(40.dp)
                ) {
                    Icon(Icons.Filled.Add, contentDescription = "Increase $label")
                }
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun DetectorTestScreen(
    onBack: () -> Unit
) {
    BackHandler(onBack = onBack)
    var jsonText by remember { mutableStateOf(YouTubeUiClassifier.SAMPLE_SHORTS_JSON) }
    var result by remember { mutableStateOf<YouTubeDetectionResult?>(YouTubeUiClassifier.classify(YouTubeUiClassifier.parseUiNodeJson(YouTubeUiClassifier.SAMPLE_SHORTS_JSON))) }
    var errorText by remember { mutableStateOf<String?>(null) }

    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text("YouTube UI Detector Test") },
                navigationIcon = {
                    IconButton(onClick = onBack, modifier = Modifier.testTag("detector_back_button")) {
                        Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = "Back")
                    }
                }
            )
        }
    ) { padding ->
        LazyColumn(
            modifier = Modifier.fillMaxSize().padding(padding),
            contentPadding = PaddingValues(20.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    SectionHeader("Sample UI node fixtures")
                    FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        OutlinedButton(onClick = {
                            jsonText = YouTubeUiClassifier.SAMPLE_SHORTS_JSON
                            errorText = null
                            result = YouTubeUiClassifier.classify(YouTubeUiClassifier.parseUiNodeJson(jsonText))
                        }) { Text("Load Shorts sample") }
                        OutlinedButton(onClick = {
                            jsonText = YouTubeUiClassifier.SAMPLE_HOME_JSON
                            errorText = null
                            result = YouTubeUiClassifier.classify(YouTubeUiClassifier.parseUiNodeJson(jsonText))
                        }) { Text("Load Home feed sample") }
                        OutlinedButton(onClick = {
                            jsonText = YouTubeUiClassifier.SAMPLE_VIDEO_JSON
                            errorText = null
                            result = YouTubeUiClassifier.classify(YouTubeUiClassifier.parseUiNodeJson(jsonText))
                        }) { Text("Load Regular video") }
                    }
                    Spacer(Modifier.height(10.dp))
                    OutlinedTextField(
                        value = jsonText,
                        onValueChange = { jsonText = it },
                        label = { Text("Accessibility UiNode JSON tree") },
                        minLines = 6,
                        maxLines = 12,
                        modifier = Modifier.fillMaxWidth().testTag("detector_json_input")
                    )
                    Spacer(Modifier.height(10.dp))
                    Button(
                        onClick = {
                            runCatching {
                                val parsed = YouTubeUiClassifier.parseUiNodeJson(jsonText)
                                YouTubeUiClassifier.classify(parsed)
                            }.onSuccess {
                                errorText = null
                                result = it
                            }.onFailure {
                                errorText = "Invalid JSON tree: ${it.localizedMessage}"
                            }
                        },
                        modifier = Modifier.fillMaxWidth().testTag("detector_run_button")
                    ) {
                        Text("Run classifier")
                    }
                }
            }

            errorText?.let { err ->
                item {
                    Surface(
                        shape = RoundedCornerShape(12.dp),
                        color = MaterialTheme.colorScheme.errorContainer
                    ) {
                        Text(
                            text = err,
                            color = MaterialTheme.colorScheme.onErrorContainer,
                            modifier = Modifier.fillMaxWidth().padding(14.dp)
                        )
                    }
                }
            }

            result?.let { res ->
                item {
                    FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                        SectionHeader("Classification result")
                        Text(res.kind.name, style = MaterialTheme.typography.headlineMedium, color = MaterialTheme.colorScheme.primary)
                        Spacer(Modifier.height(4.dp))
                        Text(res.reason, style = MaterialTheme.typography.bodyMedium)
                        res.matchedId?.let { mid ->
                            Spacer(Modifier.height(4.dp))
                            Text("Matched ID: $mid", style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.secondary)
                        }
                        if (res.sampledViewIds.isNotEmpty()) {
                            Spacer(Modifier.height(6.dp))
                            Text(
                                text = "Sampled view IDs: ${res.sampledViewIds.joinToString(", ")}",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                    }
                }
            }
        }
    }
}


@Composable
private fun DailyLimitsCard(context: Context, apps: List<CatalogApp>, overlayGranted: Boolean) {
    var groups by remember { mutableStateOf(DigitalLimitsStore.groups(context)) }
    var shorts by remember { mutableStateOf(DigitalLimitsStore.shortsStatus(context)) }
    var shortsEnabled by remember { mutableStateOf(shorts.enabled) }
    var shortsLimitText by remember { mutableStateOf(shorts.limit.toString()) }
    var statusMessage by remember { mutableStateOf<String?>(null) }
    var capsuleEnabled by remember { mutableStateOf(DigitalLimitsStore.capsuleEnabled(context)) }

    var showEditor by remember { mutableStateOf(false) }
    var editingId by remember { mutableStateOf<String?>(null) }
    var groupName by remember { mutableStateOf("") }
    var groupLimitText by remember { mutableStateOf("180") }
    var selectedPackages by remember { mutableStateOf(setOf<String>()) }
    var appSearch by remember { mutableStateOf("") }
    var editorError by remember { mutableStateOf<String?>(null) }

    LaunchedEffect(context) {
        while (true) {
            groups = DigitalLimitsStore.groups(context)
            shorts = DigitalLimitsStore.shortsStatus(context)
            if (!shorts.exhausted) {
                shortsEnabled = shorts.enabled
                if (shortsLimitText == shorts.limit.toString() || shortsLimitText.isBlank()) {
                    shortsLimitText = shorts.limit.toString()
                }
            }
            delay(1_000L)
        }
    }

    fun refresh() {
        groups = DigitalLimitsStore.groups(context)
        shorts = DigitalLimitsStore.shortsStatus(context)
        statusMessage = null
    }

    fun openEditor(group: com.example.nativebridge.AppLimitGroup? = null) {
        editingId = group?.id
        groupName = group?.name ?: ""
        groupLimitText = ((group?.dailyLimitMs ?: 180L * 60_000L) / 60_000L).toString()
        selectedPackages = group?.packages?.toSet() ?: emptySet()
        appSearch = ""
        editorError = null
        showEditor = true
    }

    FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
        IconSectionHeader(
            icon = Icons.Filled.QueryStats,
            tint = MaterialTheme.colorScheme.primary,
            title = "Daily app limits"
        )
        Text(
            "Create groups with one shared daily allowance. Time spent in any app in a group consumes the same budget, even outside a focus session.",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant
        )
        if (groups.isEmpty()) {
            Text("No app groups yet. Create one, for example Entertainment · 180 minutes.", style = MaterialTheme.typography.bodyMedium)
        }
        groups.forEach { group ->
            val status = DigitalLimitsStore.status(context, group)
            val appNames = group.packages.mapNotNull { pkg -> apps.find { it.packageName == pkg }?.label ?: pkg.substringAfterLast('.') }
            Surface(
                modifier = Modifier.fillMaxWidth(),
                shape = RoundedCornerShape(14.dp),
                color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = 0.42f)
            ) {
                Column(Modifier.padding(12.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Column(Modifier.weight(1f)) {
                            Text(group.name, style = MaterialTheme.typography.titleSmall, fontWeight = FontWeight.SemiBold)
                            Text(
                                appNames.joinToString(" · ").ifBlank { "No applications assigned" },
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant,
                                maxLines = 2,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                        Text(
                            if (status.exhausted) "LOCKED" else "${status.remainingMs / 3_600_000L}h ${(status.remainingMs / 60_000L) % 60}m left",
                            color = if (status.exhausted) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.primary,
                            style = MaterialTheme.typography.labelMedium,
                            fontWeight = FontWeight.Bold
                        )
                    }
                    Text(
                        "Used ${status.usedMs / 3_600_000L}h ${(status.usedMs / 60_000L) % 60}m of ${group.dailyLimitMs / 60_000L}m",
                        style = MaterialTheme.typography.labelSmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        TextButton(onClick = { openEditor(group) }, enabled = !status.exhausted) {
                            Text(if (status.exhausted) "Locked until midnight" else "Edit group")
                        }
                        TextButton(
                            onClick = {
                                if (DigitalLimitsStore.deleteGroup(context, group.id)) {
                                    refresh()
                                } else {
                                    statusMessage = "This exhausted group cannot be removed until tomorrow."
                                }
                            },
                            enabled = !status.exhausted
                        ) { Text("Delete") }
                    }
                }
            }
        }
        Button(onClick = { openEditor() }, modifier = Modifier.fillMaxWidth()) {
            Icon(Icons.Filled.Add, contentDescription = null)
            Spacer(Modifier.width(8.dp))
            Text("Create app group")
        }

        androidx.compose.material3.HorizontalDivider()
        IconSectionHeader(
            icon = Icons.Filled.SmartDisplay,
            tint = Color(0xFFFF5252),
            title = "YouTube Shorts daily count"
        )
        Text(
            "Count Shorts as they appear in the YouTube Shorts player. Detection uses accessible screen content and can need adjustment after YouTube updates.",
            style = MaterialTheme.typography.bodySmall,
            color = MaterialTheme.colorScheme.onSurfaceVariant
        )
        Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text("Enable Shorts allowance", style = MaterialTheme.typography.titleSmall)
                Text(
                    if (shorts.exhausted) "Limit reached · locked until midnight" else "Resets at local midnight",
                    style = MaterialTheme.typography.bodySmall,
                    color = if (shorts.exhausted) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
            Switch(
                checked = shortsEnabled,
                enabled = !(shorts.enabled && shorts.exhausted),
                onCheckedChange = { enabled ->
                    val ok = DigitalLimitsStore.configureShorts(
                        context, enabled, shortsLimitText.toIntOrNull() ?: shorts.limit
                    )
                    if (ok) {
                        shortsEnabled = enabled
                        refresh()
                    } else statusMessage = "The Shorts limit is locked until midnight."
                }
            )
        }
        OutlinedTextField(
            value = shortsLimitText,
            onValueChange = { shortsLimitText = it.filter(Char::isDigit).take(3) },
            label = { Text("Maximum Shorts per day") },
            singleLine = true,
            enabled = !(shorts.enabled && shorts.exhausted),
            modifier = Modifier.fillMaxWidth()
        )
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(
                if (shorts.enabled) "${shorts.count} / ${shorts.limit} watched · ${(shorts.limit - shorts.count).coerceAtLeast(0)} remaining"
                else "Shorts counter is off",
                modifier = Modifier.weight(1f),
                style = MaterialTheme.typography.bodyMedium,
                fontWeight = FontWeight.Medium
            )
            TextButton(
                enabled = !(shorts.enabled && shorts.exhausted),
                onClick = {
                    val limit = shortsLimitText.toIntOrNull()
                    if (limit == null || limit !in 1..500) {
                        statusMessage = "Enter a limit between 1 and 500."
                    } else if (DigitalLimitsStore.configureShorts(context, shortsEnabled, limit)) {
                        refresh()
                    } else {
                        statusMessage = "The Shorts limit is locked until midnight."
                    }
                }
            ) { Text("Save") }
        }
        androidx.compose.material3.HorizontalDivider()
        Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text("Show floating FocusFlow capsule", style = MaterialTheme.typography.titleSmall)
                Text(
                    if (overlayGranted) "A small pill near the top of the screen shows the active app limit or Shorts count. This is FocusFlow's overlay, not realme's native Mini Capsule."
                    else "Requires Display over other apps permission. Standard notifications remain available as a fallback.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
            Switch(
                checked = capsuleEnabled,
                onCheckedChange = { enabled ->
                    capsuleEnabled = enabled
                    DigitalLimitsStore.setCapsuleEnabled(context, enabled)
                    if (!enabled) DigitalLimitsCapsuleManager.hide(context)
                    else if (!overlayGranted) ShieldStateBridge.openOverlaySettings(context)
                }
            )
        }
        statusMessage?.let {
            Text(it, color = MaterialTheme.colorScheme.error, style = MaterialTheme.typography.bodySmall)
        }
    }

    if (showEditor) {
        val otherPackages = groups.filter { it.id != editingId }.flatMap { it.packages }.toSet()
        val visibleApps = apps.filter { app ->
            (app.packageName !in otherPackages || app.packageName in selectedPackages) &&
                (app.label.contains(appSearch, ignoreCase = true) ||
                    app.packageName.contains(appSearch, ignoreCase = true))
        }
        AlertDialog(
            onDismissRequest = { showEditor = false },
            title = { Text(if (editingId == null) "Create app group" else "Edit app group") },
            text = {
                Column(
                    Modifier.heightIn(max = 520.dp).verticalScroll(rememberScrollState()),
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    OutlinedTextField(
                        value = groupName,
                        onValueChange = { groupName = it },
                        label = { Text("Group name") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    OutlinedTextField(
                        value = groupLimitText,
                        onValueChange = { groupLimitText = it.filter(Char::isDigit).take(4) },
                        label = { Text("Daily allowance (minutes)") },
                        supportingText = { Text("Example: 180 = 3 hours") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    Text("Choose installed applications", style = MaterialTheme.typography.titleSmall)
                    OutlinedTextField(
                        value = appSearch,
                        onValueChange = { appSearch = it },
                        label = { Text("Search apps") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    visibleApps.take(120).forEach { app ->
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Checkbox(
                                checked = app.packageName in selectedPackages,
                                onCheckedChange = { checked ->
                                    selectedPackages = if (checked) selectedPackages + app.packageName
                                    else selectedPackages - app.packageName
                                }
                            )
                            Column(Modifier.weight(1f)) {
                                Text(app.label, style = MaterialTheme.typography.bodyMedium)
                                Text(app.packageName, style = MaterialTheme.typography.labelSmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                        }
                    }
                    if (visibleApps.isEmpty()) {
                        Text("No available installed apps match this search.", style = MaterialTheme.typography.bodySmall)
                    }
                    editorError?.let { Text(it, color = MaterialTheme.colorScheme.error, style = MaterialTheme.typography.bodySmall) }
                }
            },
            confirmButton = {
                Button(onClick = {
                    val minutes = groupLimitText.toIntOrNull()
                    when {
                        groupName.isBlank() -> editorError = "Enter a group name."
                        minutes == null || minutes !in 1..1440 -> editorError = "Enter a daily allowance from 1 to 1440 minutes."
                        selectedPackages.isEmpty() -> editorError = "Select at least one application."
                        else -> {
                            val saved = DigitalLimitsStore.saveGroup(
                                context, editingId, groupName, minutes, selectedPackages.toList()
                            )
                            if (saved) {
                                showEditor = false
                                refresh()
                            } else {
                                editorError = "This group is locked for today, or an app already belongs to another group."
                            }
                        }
                    }
                }) { Text("Save group") }
            },
            dismissButton = { TextButton(onClick = { showEditor = false }) { Text("Cancel") } }
        )
    }
}
