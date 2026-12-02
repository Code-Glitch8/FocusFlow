package com.example.ui.screens

import android.text.format.DateFormat
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.CheckCircle
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Download
import androidx.compose.material.icons.filled.Edit
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Upload
import androidx.compose.material.icons.filled.Wifi
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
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
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.example.ai.FreeLlmApiDefaults
import com.example.ai.OpenAiCompatHelper
import com.example.model.AiProviderProfile
import com.example.model.AiProviderType
import com.example.model.AppSettings
import com.example.nativebridge.AppLauncherHelper
import com.example.nativebridge.LanPeerInfo
import com.example.ui.FocusFlowUiState
import com.example.ui.components.FocusFlowCard
import com.example.ui.components.SectionHeader
import com.example.ui.theme.MonoMetricMedium
import kotlinx.coroutines.launch
import java.util.Date
import java.util.UUID

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AiSettingsScreen(
    state: FocusFlowUiState,
    onBack: () -> Unit,
    onUpdateSettings: ((AppSettings) -> AppSettings) -> Unit,
    onOpenProviders: () -> Unit,
    onShowToast: (String) -> Unit
) {
    BackHandler(onBack = onBack)
    val context = LocalContext.current
    var snapPkg by remember(state.settings.snapGptPackage) {
        mutableStateOf(state.settings.snapGptPackage)
    }

    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text("AI, Voice & SnapGPT") },
                navigationIcon = {
                    IconButton(onClick = onBack, modifier = Modifier.testTag("ai_settings_back")) {
                        Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = "Back")
                    }
                }
            )
        }
    ) { padding ->
        LazyColumn(
            modifier = Modifier.fillMaxSize().padding(padding),
            contentPadding = PaddingValues(20.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp)
        ) {
            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    SectionHeader("Voice & reflections")
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("Prefer offline voice recognition", style = MaterialTheme.typography.titleMedium)
                            Text(
                                "Passes EXTRA_PREFER_OFFLINE to Android SpeechRecognizer when supported.",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        Switch(
                            checked = state.settings.voiceOfflineOnly,
                            onCheckedChange = { v -> onUpdateSettings { it.copy(voiceOfflineOnly = v) } }
                        )
                    }
                    Spacer(Modifier.height(12.dp))
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("Auto-generate session summary", style = MaterialTheme.typography.titleMedium)
                            Text(
                                "Creates a grounded reflection when a focus session finishes.",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        Switch(
                            checked = state.settings.autoSummaryEnabled,
                            onCheckedChange = { v -> onUpdateSettings { it.copy(autoSummaryEnabled = v) } }
                        )
                    }
                }
            }

            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    SectionHeader("SnapGPT companion app")
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("Auto-launch SnapGPT when session starts", style = MaterialTheme.typography.titleMedium)
                            Text(
                                "Opens your companion study assistant automatically when starting focus.",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        Switch(
                            checked = state.settings.autoLaunchSnapGpt,
                            onCheckedChange = { v -> onUpdateSettings { it.copy(autoLaunchSnapGpt = v) } },
                            modifier = Modifier.testTag("ai_settings_snapgpt_switch")
                        )
                    }
                    Spacer(Modifier.height(10.dp))
                    OutlinedTextField(
                        value = snapPkg,
                        onValueChange = {
                            snapPkg = it
                            onUpdateSettings { s -> s.copy(snapGptPackage = it.trim().ifEmpty { "com.snapgpt.assistant" }) }
                        },
                        label = { Text("SnapGPT package name") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    Spacer(Modifier.height(10.dp))
                    OutlinedButton(
                        onClick = {
                            val ok = AppLauncherHelper.launchPackage(context, snapPkg)
                            if (!ok) {
                                onShowToast("SnapGPT ($snapPkg) is not installed on this device.")
                            }
                        },
                        modifier = Modifier.testTag("ai_settings_test_snapgpt")
                    ) {
                        Text("Test launch SnapGPT")
                    }
                }
            }

            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    SectionHeader("Active AI engine")
                    Text(
                        text = state.activeProvider?.name ?: "Built-in Gemini AI (Firebase AI Logic)",
                        style = MaterialTheme.typography.titleMedium
                    )
                    Spacer(Modifier.height(4.dp))
                    Text(
                        text = if (state.activeProvider == null) "Ready with zero API keys via App Check." else "Using custom provider profile.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Spacer(Modifier.height(10.dp))
                    Button(onClick = onOpenProviders) {
                        Text("Manage AI providers")
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun AiProvidersScreen(
    state: FocusFlowUiState,
    onBack: () -> Unit,
    onSelectProvider: (String?) -> Unit,
    onUpsertProvider: (AiProviderProfile, Boolean) -> Unit,
    onDeleteProvider: (String) -> Unit,
    onTestProvider: (AiProviderProfile?) -> Unit,
    onFetchModels: suspend (AiProviderProfile) -> Result<List<String>> = { Result.success(emptyList()) }
) {
    BackHandler(onBack = onBack)
    val scope = rememberCoroutineScope()
    var showDialog by remember { mutableStateOf(false) }
    var editingProvider by remember { mutableStateOf<AiProviderProfile?>(null) }
    var presetTypeForNew by remember { mutableStateOf(AiProviderType.FREE_LLM_API) }

    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text("AI Providers") },
                navigationIcon = {
                    IconButton(onClick = onBack, modifier = Modifier.testTag("providers_back")) {
                        Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = "Back")
                    }
                },
                actions = {
                    IconButton(
                        onClick = {
                            editingProvider = null
                            presetTypeForNew = AiProviderType.FREE_LLM_API
                            showDialog = true
                        },
                        modifier = Modifier.testTag("providers_add_button")
                    ) {
                        Icon(Icons.Filled.Add, contentDescription = "Add custom AI provider")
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
            // Built-in Firebase AI Logic card
            item {
                val isBuiltInActive = state.settings.activeProviderId == null
                FocusFlowCard(
                    modifier = Modifier.fillMaxWidth(),
                    borderColor = if (isBuiltInActive) MaterialTheme.colorScheme.primary
                    else MaterialTheme.colorScheme.outlineVariant
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text("Built-in Gemini AI (gemini-3.8-flash)", style = MaterialTheme.typography.titleMedium)
                            Text(
                                "Powered by Firebase AI Logic. Works out-of-the-box with no API key required.",
                                style = MaterialTheme.typography.bodySmall,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                        if (isBuiltInActive) {
                            Icon(Icons.Filled.CheckCircle, contentDescription = "Active", tint = MaterialTheme.colorScheme.primary)
                        }
                    }
                    Spacer(Modifier.height(10.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        if (!isBuiltInActive) {
                            Button(onClick = { onSelectProvider(null) }) { Text("Use built-in") }
                        }
                        OutlinedButton(
                            onClick = { onTestProvider(null) },
                            modifier = Modifier.testTag("providers_test_builtin")
                        ) {
                            Text("Test connection")
                        }
                    }
                }
            }

            // Quick FreeLLMAPI compatibility banner
            item {
                val hasFreeLlm = state.providers.any { it.type == AiProviderType.FREE_LLM_API }
                FocusFlowCard(
                    modifier = Modifier.fillMaxWidth(),
                    borderColor = MaterialTheme.colorScheme.secondary.copy(alpha = 0.45f)
                ) {
                    Text("FreeLLMAPI Unified Gateway", style = MaterialTheme.typography.titleMedium)
                    Spacer(Modifier.height(4.dp))
                    Text(
                        "Connect your FreeLLMAPI router (/v1/chat/completions & /v1/models) using a freellmapi-... key with auto failover routing (auto, auto:fast, auto:smart, auto:reliable).",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Spacer(Modifier.height(10.dp))
                    OutlinedButton(
                        onClick = {
                            val existingFreeLlm = state.providers.firstOrNull { it.type == AiProviderType.FREE_LLM_API }
                            editingProvider = existingFreeLlm
                            presetTypeForNew = AiProviderType.FREE_LLM_API
                            showDialog = true
                        },
                        modifier = Modifier.testTag("providers_quick_freellmapi")
                    ) {
                        Icon(Icons.Filled.Add, contentDescription = null, modifier = Modifier.size(16.dp))
                        Spacer(Modifier.width(6.dp))
                        Text(if (hasFreeLlm) "Configure FreeLLMAPI" else "Add FreeLLMAPI")
                    }
                }
            }

            state.providerTestStatus?.let { status ->
                item {
                    Surface(
                        shape = RoundedCornerShape(12.dp),
                        color = MaterialTheme.colorScheme.surfaceVariant
                    ) {
                        Text(
                            text = status,
                            style = MaterialTheme.typography.bodySmall,
                            modifier = Modifier.fillMaxWidth().padding(12.dp)
                        )
                    }
                }
            }

            if (state.providers.isNotEmpty()) {
                item { SectionHeader("Custom API providers") }
                items(state.providers, key = { it.id }) { p ->
                    val isActive = state.settings.activeProviderId == p.id
                    FocusFlowCard(
                        modifier = Modifier.fillMaxWidth(),
                        borderColor = if (isActive) MaterialTheme.colorScheme.primary
                        else MaterialTheme.colorScheme.outlineVariant
                    ) {
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Text(p.name, style = MaterialTheme.typography.titleMedium)
                                val resolvedModel = OpenAiCompatHelper.resolveModel(p)
                                val resolvedUrl = OpenAiCompatHelper.resolveBaseUrl(p)
                                Text(
                                    "${p.type.label} · $resolvedModel",
                                    style = MaterialTheme.typography.bodySmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                if (resolvedUrl.isNotBlank()) {
                                    Text(
                                        resolvedUrl,
                                        style = MaterialTheme.typography.labelSmall,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                            }
                            IconButton(
                                onClick = {
                                    editingProvider = p
                                    showDialog = true
                                },
                                modifier = Modifier.testTag("provider_edit_${p.id}")
                            ) {
                                Icon(Icons.Filled.Edit, contentDescription = "Edit provider")
                            }
                            IconButton(onClick = { onDeleteProvider(p.id) }) {
                                Icon(Icons.Filled.Delete, contentDescription = "Remove provider")
                            }
                        }
                        Spacer(Modifier.height(8.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            Button(
                                onClick = { onSelectProvider(p.id) },
                                enabled = !isActive
                            ) {
                                Text(if (isActive) "Active" else "Activate")
                            }
                            OutlinedButton(onClick = { onTestProvider(p) }) {
                                Text("Test")
                            }
                        }
                    }
                }
            }
        }
    }

    if (showDialog) {
        val initial = editingProvider
        var type by remember(initial, presetTypeForNew) {
            mutableStateOf(initial?.type ?: presetTypeForNew)
        }
        var name by remember(initial, presetTypeForNew) {
            mutableStateOf(
                initial?.name ?: if (presetTypeForNew == AiProviderType.FREE_LLM_API) "FreeLLMAPI" else "My Custom AI"
            )
        }
        var baseUrl by remember(initial, presetTypeForNew) {
            mutableStateOf(
                initial?.baseUrl ?: if (presetTypeForNew == AiProviderType.FREE_LLM_API) {
                    FreeLlmApiDefaults.DEFAULT_BASE_URL
                } else ""
            )
        }
        var model by remember(initial, presetTypeForNew) {
            mutableStateOf(
                initial?.model ?: if (presetTypeForNew == AiProviderType.FREE_LLM_API) {
                    FreeLlmApiDefaults.DEFAULT_MODEL
                } else ""
            )
        }
        var apiKey by remember(initial) { mutableStateOf(initial?.apiKey ?: "") }
        var fetchedModels by remember(initial) { mutableStateOf<List<String>>(emptyList()) }
        var fetchingModels by remember { mutableStateOf(false) }
        var fetchStatus by remember { mutableStateOf<String?>(null) }

        val needsKey = OpenAiCompatHelper.requiresApiKey(type)
        val canSave = (!needsKey || apiKey.isNotBlank()) &&
            (type != AiProviderType.OPENAI_COMPATIBLE || baseUrl.isNotBlank())

        AlertDialog(
            onDismissRequest = { showDialog = false },
            title = { Text(if (initial == null) "Add custom AI provider" else "Edit AI provider") },
            text = {
                Column(
                    modifier = Modifier.verticalScroll(rememberScrollState()),
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    OutlinedTextField(
                        value = name,
                        onValueChange = { name = it },
                        label = { Text("Profile name") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    FlowRow(
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        AiProviderType.entries.filter { it != AiProviderType.FIREBASE_AI }.forEach { t ->
                            FilterChip(
                                selected = type == t,
                                onClick = {
                                    type = t
                                    if (initial == null) {
                                        if (t == AiProviderType.FREE_LLM_API) {
                                            if (name == "My Custom AI") name = "FreeLLMAPI"
                                            if (baseUrl.isBlank()) baseUrl = FreeLlmApiDefaults.DEFAULT_BASE_URL
                                            if (model.isBlank()) model = FreeLlmApiDefaults.DEFAULT_MODEL
                                        } else {
                                            if (name == "FreeLLMAPI") name = t.label
                                            if (baseUrl == FreeLlmApiDefaults.DEFAULT_BASE_URL) baseUrl = ""
                                            if (model == FreeLlmApiDefaults.DEFAULT_MODEL) model = ""
                                        }
                                    }
                                },
                                label = { Text(t.label, maxLines = 1, softWrap = false) }
                            )
                        }
                    }

                    if (type == AiProviderType.FREE_LLM_API || type == AiProviderType.OPENAI_COMPATIBLE) {
                        OutlinedTextField(
                            value = baseUrl,
                            onValueChange = { baseUrl = it },
                            label = {
                                Text(
                                    if (type == AiProviderType.FREE_LLM_API) "FreeLLMAPI Base URL"
                                    else "Base URL"
                                )
                            },
                            placeholder = { Text(FreeLlmApiDefaults.DEFAULT_BASE_URL) },
                            singleLine = true,
                            modifier = Modifier.fillMaxWidth().testTag("provider_base_url_input")
                        )
                        if (type == AiProviderType.FREE_LLM_API) {
                            FlowRow(
                                horizontalArrangement = Arrangement.spacedBy(6.dp),
                                verticalArrangement = Arrangement.spacedBy(4.dp)
                            ) {
                                FilterChip(
                                    selected = baseUrl.trim() == FreeLlmApiDefaults.DEFAULT_BASE_URL,
                                    onClick = { baseUrl = FreeLlmApiDefaults.DEFAULT_BASE_URL },
                                    label = { Text("Emulator 10.0.2.2:3001", maxLines = 1, softWrap = false) }
                                )
                                FilterChip(
                                    selected = baseUrl.trim() == FreeLlmApiDefaults.LOCALHOST_BASE_URL,
                                    onClick = { baseUrl = FreeLlmApiDefaults.LOCALHOST_BASE_URL },
                                    label = { Text("localhost:3001", maxLines = 1, softWrap = false) }
                                )
                            }
                        }
                    }

                    OutlinedTextField(
                        value = model,
                        onValueChange = { model = it },
                        label = {
                            Text(
                                if (type == AiProviderType.FREE_LLM_API) "Model / routing mode (default: auto)"
                                else "Model ID (optional)"
                            )
                        },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth().testTag("provider_model_input")
                    )

                    if (type == AiProviderType.FREE_LLM_API) {
                        val chipModels = (FreeLlmApiDefaults.ROUTING_MODELS + fetchedModels).distinct().take(10)
                        FlowRow(
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            verticalArrangement = Arrangement.spacedBy(4.dp)
                        ) {
                            chipModels.forEach { m ->
                                FilterChip(
                                    selected = model.trim() == m,
                                    onClick = { model = m },
                                    label = { Text(m, maxLines = 1, softWrap = false) }
                                )
                            }
                        }
                    } else if (fetchedModels.isNotEmpty()) {
                        FlowRow(
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            verticalArrangement = Arrangement.spacedBy(4.dp)
                        ) {
                            fetchedModels.take(8).forEach { m ->
                                FilterChip(
                                    selected = model.trim() == m,
                                    onClick = { model = m },
                                    label = { Text(m, maxLines = 1, softWrap = false) }
                                )
                            }
                        }
                    }

                    OutlinedTextField(
                        value = apiKey,
                        onValueChange = { apiKey = it },
                        label = {
                            Text(
                                when {
                                    type == AiProviderType.FREE_LLM_API -> "FreeLLMAPI Token (freellmapi-...)"
                                    !needsKey -> "API Key (optional)"
                                    else -> "API Key"
                                }
                            )
                        },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth().testTag("provider_api_key_input")
                    )

                    OutlinedButton(
                        onClick = {
                            val probe = AiProviderProfile(
                                id = initial?.id ?: "probe",
                                name = name.trim().ifEmpty { type.label },
                                type = type,
                                baseUrl = baseUrl.trim(),
                                model = model.trim(),
                                apiKey = apiKey.trim()
                            )
                            fetchingModels = true
                            fetchStatus = null
                            scope.launch {
                                val res = onFetchModels(probe)
                                fetchingModels = false
                                res.onSuccess { list ->
                                    fetchedModels = list
                                    fetchStatus = "Loaded ${list.size} model(s) from /models."
                                }.onFailure { err ->
                                    fetchStatus = err.localizedMessage ?: "Failed to fetch models."
                                }
                            }
                        },
                        enabled = !fetchingModels && (!needsKey || apiKey.isNotBlank()),
                        modifier = Modifier.fillMaxWidth().testTag("provider_fetch_models")
                    ) {
                        if (fetchingModels) {
                            CircularProgressIndicator(modifier = Modifier.size(16.dp), strokeWidth = 2.dp)
                            Spacer(Modifier.width(8.dp))
                        }
                        Text(if (fetchingModels) "Fetching models..." else "Fetch /v1/models")
                    }

                    fetchStatus?.let { msg ->
                        Text(
                            text = msg,
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    }
                }
            },
            confirmButton = {
                Button(
                    onClick = {
                        onUpsertProvider(
                            AiProviderProfile(
                                id = initial?.id ?: UUID.randomUUID().toString(),
                                name = name.trim().ifEmpty { type.label },
                                type = type,
                                baseUrl = baseUrl.trim(),
                                model = model.trim(),
                                apiKey = apiKey.trim()
                            ),
                            true
                        )
                        showDialog = false
                    },
                    enabled = canSave,
                    modifier = Modifier.testTag("provider_save_button")
                ) { Text("Save & Activate") }
            },
            dismissButton = {
                TextButton(onClick = { showDialog = false }) { Text("Cancel") }
            }
        )
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun DataSettingsScreen(
    state: FocusFlowUiState,
    onBack: () -> Unit,
    onExportDatabaseJson: suspend () -> String,
    onImportDatabaseJson: (String) -> Unit,
    onExportSettingsJson: suspend () -> String,
    onImportSettingsJson: (String) -> Unit,
    onRegenerateSyncCode: () -> Unit,
    onDiscoverPeers: () -> Unit,
    onSyncWithPeer: (LanPeerInfo) -> Unit,
    onClearStudyData: () -> Unit,
    onShowToast: (String) -> Unit
) {
    BackHandler(onBack = onBack)
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    var showResetConfirm by remember { mutableStateOf(false) }

    val exportDbLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.CreateDocument("application/json")
    ) { uri ->
        if (uri != null) {
            scope.launch {
                runCatching {
                    val json = onExportDatabaseJson()
                    context.contentResolver.openOutputStream(uri)?.use { out ->
                        out.write(json.toByteArray(Charsets.UTF_8))
                    }
                }.onSuccess { onShowToast("Full backup exported.") }
                    .onFailure { onShowToast("Export failed: ${it.localizedMessage}") }
            }
        }
    }

    val importDbLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.OpenDocument()
    ) { uri ->
        if (uri != null) {
            val raw = runCatching {
                context.contentResolver.openInputStream(uri)?.bufferedReader()?.use { it.readText() }
            }.getOrNull()
            if (raw != null) onImportDatabaseJson(raw)
        }
    }

    val exportSettingsLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.CreateDocument("application/json")
    ) { uri ->
        if (uri != null) {
            scope.launch {
                runCatching {
                    val json = onExportSettingsJson()
                    context.contentResolver.openOutputStream(uri)?.use { out ->
                        out.write(json.toByteArray(Charsets.UTF_8))
                    }
                }.onSuccess { onShowToast("Settings exported.") }
                    .onFailure { onShowToast("Export failed: ${it.localizedMessage}") }
            }
        }
    }

    val importSettingsLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.OpenDocument()
    ) { uri ->
        if (uri != null) {
            val raw = runCatching {
                context.contentResolver.openInputStream(uri)?.bufferedReader()?.use { it.readText() }
            }.getOrNull()
            if (raw != null) onImportSettingsJson(raw)
        }
    }

    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text("Backup & Local Wi-Fi Sync") },
                navigationIcon = {
                    IconButton(onClick = onBack, modifier = Modifier.testTag("data_settings_back")) {
                        Icon(Icons.AutoMirrored.Filled.ArrowBack, contentDescription = "Back")
                    }
                }
            )
        }
    ) { padding ->
        LazyColumn(
            modifier = Modifier.fillMaxSize().padding(padding),
            contentPadding = PaddingValues(20.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp)
        ) {
            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    SectionHeader("JSON Backup & Restore")
                    Text(
                        "Save or restore your entire FocusFlow database (subjects, chapters, tasks, sessions, widgets, and rules) without extra storage permissions.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Spacer(Modifier.height(12.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Button(
                            onClick = { exportDbLauncher.launch("focusflow-backup.json") },
                            modifier = Modifier.weight(1f).testTag("data_export_db")
                        ) {
                            Icon(Icons.Filled.Upload, contentDescription = null, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("Export backup")
                        }
                        OutlinedButton(
                            onClick = { importDbLauncher.launch(arrayOf("application/json", "*/*")) },
                            modifier = Modifier.weight(1f).testTag("data_import_db")
                        ) {
                            Icon(Icons.Filled.Download, contentDescription = null, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("Restore")
                        }
                    }
                    Spacer(Modifier.height(10.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        OutlinedButton(
                            onClick = { exportSettingsLauncher.launch("focusflow-settings.json") },
                            modifier = Modifier.weight(1f)
                        ) { Text("Export settings") }
                        OutlinedButton(
                            onClick = { importSettingsLauncher.launch(arrayOf("application/json", "*/*")) },
                            modifier = Modifier.weight(1f)
                        ) { Text("Import settings") }
                    }
                }
            }

            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    SectionHeader("Local Wi-Fi peer sync")
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Column {
                            Text("Pairing code", style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            Text(state.settings.wifiSyncCode, style = MonoMetricMedium, color = MaterialTheme.colorScheme.primary)
                        }
                        OutlinedButton(onClick = onRegenerateSyncCode) {
                            Icon(Icons.Filled.Refresh, contentDescription = null, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(6.dp))
                            Text("New code")
                        }
                    }
                    Spacer(Modifier.height(10.dp))
                    Button(
                        onClick = onDiscoverPeers,
                        enabled = !state.lanSyncBusy,
                        modifier = Modifier.fillMaxWidth().testTag("data_discover_peers")
                    ) {
                        if (state.lanSyncBusy) {
                            CircularProgressIndicator(modifier = Modifier.size(16.dp), strokeWidth = 2.dp, color = MaterialTheme.colorScheme.onPrimary)
                        } else {
                            Icon(Icons.Filled.Wifi, contentDescription = null, modifier = Modifier.size(16.dp))
                        }
                        Spacer(Modifier.width(6.dp))
                        Text(if (state.lanSyncBusy) "Scanning Wi-Fi..." else "Scan local Wi-Fi peers")
                    }
                    state.lanSyncMessage?.let { msg ->
                        Spacer(Modifier.height(8.dp))
                        Text(msg, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                    }
                    state.settings.wifiSyncLastSyncedAt?.let { ts ->
                        Spacer(Modifier.height(4.dp))
                        Text(
                            text = "Last synced with ${state.settings.wifiSyncLastPeer ?: "peer"} on ${DateFormat.format("MMM d, h:mm a", Date(ts))}",
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.secondary
                        )
                    }
                    state.lanPeers.forEach { peer ->
                        Spacer(Modifier.height(8.dp))
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.SpaceBetween
                        ) {
                            Column(modifier = Modifier.weight(1f)) {
                                Text(peer.deviceName, style = MaterialTheme.typography.titleMedium)
                                Text(peer.hostAddress, style = MaterialTheme.typography.bodySmall, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                            OutlinedButton(onClick = { onSyncWithPeer(peer) }) {
                                Text("Sync now")
                            }
                        }
                    }
                }
            }

            item {
                FocusFlowCard(modifier = Modifier.fillMaxWidth()) {
                    SectionHeader("Danger zone")
                    OutlinedButton(
                        onClick = { showResetConfirm = true },
                        colors = ButtonDefaults.outlinedButtonColors(contentColor = MaterialTheme.colorScheme.error),
                        modifier = Modifier.fillMaxWidth().testTag("data_clear_study_data")
                    ) {
                        Text("Clear study history & tasks")
                    }
                }
            }
        }
    }

    if (showResetConfirm) {
        AlertDialog(
            onDismissRequest = { showResetConfirm = false },
            title = { Text("Clear study data?") },
            text = { Text("This deletes all recorded focus sessions, summaries, and tasks while preserving subjects, chapters, and shield rules.") },
            confirmButton = {
                Button(
                    onClick = {
                        onClearStudyData()
                        showResetConfirm = false
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = MaterialTheme.colorScheme.error)
                ) { Text("Clear data") }
            },
            dismissButton = {
                TextButton(onClick = { showResetConfirm = false }) { Text("Cancel") }
            }
        )
    }
}
