package com.example.ui.screens

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AutoAwesome
import androidx.compose.material.icons.filled.CloudSync
import androidx.compose.material.icons.filled.DashboardCustomize
import androidx.compose.material.icons.filled.FolderOpen
import androidx.compose.material.icons.filled.Key
import androidx.compose.material.icons.filled.Shield
import androidx.compose.material3.FilterChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.unit.dp
import com.example.model.ThemeMode
import com.example.ui.FocusFlowUiState
import com.example.ui.FocusRoute
import com.example.ui.components.FocusFlowCard
import com.example.ui.components.SectionHeader
import com.example.ui.components.SettingsNavRow

import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.material.icons.filled.AccountCircle
import androidx.compose.material.icons.filled.CloudDone
import androidx.compose.material.icons.filled.Logout
import androidx.compose.material.icons.filled.Sync
import androidx.compose.material3.Button
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import com.example.data.remote.CloudSyncUiState

@OptIn(ExperimentalLayoutApi::class)
@Composable
fun SettingsScreen(
    state: FocusFlowUiState,
    onSetThemeMode: (ThemeMode) -> Unit,
    onToggleBubble: (Boolean) -> Unit,
    onToggleStrictDefault: (Boolean) -> Unit,
    onNavigate: (FocusRoute) -> Unit,
    onSyncCloudNow: () -> Unit = {},
    onPairFocusClock: (String) -> Unit = {},
    onUnpairFocusClock: () -> Unit = {},
    onSignOut: () -> Unit = {}
) {
    var focusClockDeviceId by remember(state.pairedFocusClockDeviceId) {
        mutableStateOf(state.pairedFocusClockDeviceId)
    }
    val activeAiBadge = state.activeProvider?.name ?: "Built-in Gemini"
    val blockedCount = state.blockedApps.size + if (state.settings.blockYoutubeApp) 1 else 0

    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(20.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        item {
            Text("Settings", style = MaterialTheme.typography.headlineLarge)
        }

        item {
            FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                SectionHeader("Google Account & Firebase Cloud")
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    Icon(
                        imageVector = Icons.Filled.AccountCircle,
                        contentDescription = "Google account",
                        tint = MaterialTheme.colorScheme.primary,
                        modifier = Modifier.size(38.dp)
                    )
                    androidx.compose.foundation.layout.Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = state.userDisplayName ?: "FocusFlow Student",
                            style = MaterialTheme.typography.titleMedium
                        )
                        Text(
                            text = state.userEmail ?: "Signed in with Google",
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    }
                    Icon(
                        imageVector = Icons.Filled.CloudDone,
                        contentDescription = "Cloud status",
                        tint = if (state.cloudSyncState is CloudSyncUiState.Error) MaterialTheme.colorScheme.error
                        else MaterialTheme.colorScheme.primary
                    )
                }
                Spacer(Modifier.height(10.dp))
                val syncLabel = when (val cs = state.cloudSyncState) {
                    is CloudSyncUiState.Loading -> "Connecting to Cloud Firestore..."
                    is CloudSyncUiState.Success -> {
                        val s = cs.data
                        "${s.lastUpdatedLabel} · ${s.taskCount} tasks · ${s.sessionCount} sessions · ${s.eventCount} events"
                    }
                    is CloudSyncUiState.Error -> "Cloud sync note: ${cs.message}"
                }
                Text(
                    text = syncLabel,
                    style = MaterialTheme.typography.bodySmall,
                    color = if (state.cloudSyncState is CloudSyncUiState.Error) MaterialTheme.colorScheme.error
                    else MaterialTheme.colorScheme.onSurfaceVariant
                )
                Spacer(Modifier.height(12.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    Button(
                        onClick = onSyncCloudNow,
                        enabled = !state.cloudSyncBusy,
                        modifier = Modifier.weight(1f).testTag("settings_cloud_sync_now")
                    ) {
                        if (state.cloudSyncBusy) {
                            CircularProgressIndicator(
                                modifier = Modifier.size(16.dp),
                                strokeWidth = 2.dp,
                                color = MaterialTheme.colorScheme.onPrimary
                            )
                        } else {
                            Icon(Icons.Filled.Sync, contentDescription = null, modifier = Modifier.size(16.dp))
                        }
                        Spacer(Modifier.width(6.dp))
                        Text(if (state.cloudSyncBusy) "Syncing..." else "Sync now")
                    }
                    OutlinedButton(
                        onClick = onSignOut,
                        modifier = Modifier.weight(1f).testTag("settings_sign_out_button")
                    ) {
                        Icon(Icons.Filled.Logout, contentDescription = null, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(6.dp))
                        Text("Sign out")
                    }
                }
            }
        }

        item {
            FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                SectionHeader("ESP8266 Focus Clock")
                Text(
                    "Pair your NodeMCU ESP8266 desk clock. It mirrors phone focus sessions and can also start a session with its physical button.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
                Spacer(Modifier.height(10.dp))
                OutlinedTextField(
                    value = focusClockDeviceId,
                    onValueChange = { focusClockDeviceId = it },
                    modifier = Modifier.fillMaxWidth().testTag("focus_clock_device_uid"),
                    singleLine = true,
                    label = { Text("ESP8266 device UID") },
                    placeholder = { Text("Paste the UID printed in Serial Monitor") }
                )
                Spacer(Modifier.height(8.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Button(
                        onClick = { onPairFocusClock(focusClockDeviceId.trim()) },
                        enabled = focusClockDeviceId.trim().length >= 20,
                        modifier = Modifier.weight(1f).testTag("focus_clock_pair")
                    ) {
                        Text(if (state.pairedFocusClockDeviceId.isBlank()) "Pair clock" else "Update pairing")
                    }
                    OutlinedButton(
                        onClick = onUnpairFocusClock,
                        enabled = state.pairedFocusClockDeviceId.isNotBlank(),
                        modifier = Modifier.weight(1f).testTag("focus_clock_unpair")
                    ) {
                        Text("Unpair")
                    }
                }
                if (state.pairedFocusClockDeviceId.isNotBlank()) {
                    Spacer(Modifier.height(6.dp))
                    Text(
                        "Paired device: ${state.pairedFocusClockDeviceId}",
                        style = MaterialTheme.typography.labelSmall,
                        color = MaterialTheme.colorScheme.primary
                    )
                }
                state.focusClockSyncMessage?.let { message ->
                    Spacer(Modifier.height(6.dp))
                    Text(
                        message,
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                }
                Spacer(Modifier.height(4.dp))
                Text(
                    "The ESP8266 must use the same Wi-Fi network and be signed in with Firebase Anonymous Authentication. The device UID is printed once in its Serial Monitor.",
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
        }

        item {
            FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                SectionHeader("Appearance & behavior")
                Text("Theme", style = MaterialTheme.typography.labelMedium)
                Spacer(Modifier.height(6.dp))
                FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    ThemeMode.entries.forEach { tm ->
                        FilterChip(
                            selected = state.settings.themeMode == tm,
                            onClick = { onSetThemeMode(tm) },
                            label = { Text(tm.label) },
                            modifier = Modifier.testTag("settings_theme_${tm.name.lowercase()}")
                        )
                    }
                }
                Spacer(Modifier.height(12.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Text("Floating timer assistant bubble", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                    Switch(
                        checked = state.settings.assistantBubbleEnabled,
                        onCheckedChange = onToggleBubble,
                        modifier = Modifier.testTag("settings_bubble_switch")
                    )
                }
                Spacer(Modifier.height(8.dp))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Text("Strict shield by default", style = MaterialTheme.typography.bodyLarge, modifier = Modifier.weight(1f))
                    Switch(
                        checked = state.settings.strictDefault,
                        onCheckedChange = onToggleStrictDefault,
                        modifier = Modifier.testTag("settings_strict_default_switch")
                    )
                }
            }
        }

        item {
            SectionHeader("Workspace & protection", modifier = Modifier.padding(top = 4.dp))
        }

        item {
            SettingsNavRow(
                title = "App & YouTube Shield",
                subtitle = "Blocklists, YouTube Shorts, break rules, and Android permissions",
                icon = Icons.Filled.Shield,
                testTag = "settings_nav_blocking",
                badge = "$blockedCount blocked",
                onClick = { onNavigate(FocusRoute.Blocking) }
            )
        }

        item {
            SettingsNavRow(
                title = "AI, Voice & SnapGPT",
                subtitle = "Offline voice preference, auto summaries, and SnapGPT auto-launch",
                icon = Icons.Filled.AutoAwesome,
                testTag = "settings_nav_ai",
                badge = activeAiBadge,
                onClick = { onNavigate(FocusRoute.AiSettings) }
            )
        }

        item {
            SettingsNavRow(
                title = "AI Providers & Keys",
                subtitle = "Built-in Gemini AI (Firebase) plus custom OpenAI/OpenRouter profiles",
                icon = Icons.Filled.Key,
                testTag = "settings_nav_providers",
                onClick = { onNavigate(FocusRoute.AiProviders) }
            )
        }

        item {
            SettingsNavRow(
                title = "Subjects & Chapters",
                subtitle = "Customize subjects and Class 11 syllabus chapters",
                icon = Icons.Filled.FolderOpen,
                testTag = "settings_nav_subjects",
                badge = "${state.subjects.size} subjects",
                onClick = { onNavigate(FocusRoute.Subjects) }
            )
        }

        item {
            SettingsNavRow(
                title = "Edit Dashboard Widgets",
                subtitle = "Add, reorder, or customize Home dashboard tiles",
                icon = Icons.Filled.DashboardCustomize,
                testTag = "settings_nav_widgets",
                badge = "${state.widgets.size} widgets",
                onClick = { onNavigate(FocusRoute.Widgets) }
            )
        }

        item {
            SettingsNavRow(
                title = "Backup & Local Wi-Fi Sync",
                subtitle = "JSON export/import via Android Files & peer Wi-Fi sync",
                icon = Icons.Filled.CloudSync,
                testTag = "settings_nav_data",
                onClick = { onNavigate(FocusRoute.DataSettings) }
            )
        }

        item { Spacer(Modifier.height(24.dp)) }
    }
}
