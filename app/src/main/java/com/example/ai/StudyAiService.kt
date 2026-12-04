package com.example.ai

import android.util.Log
import com.example.data.local.ChapterEntity
import com.example.data.local.SubjectEntity
import com.example.domain.AiGrounding
import com.example.domain.StudyPlanParser
import com.example.model.AiExtractResult
import com.example.model.AiProviderProfile
import com.example.model.AiProviderType
import com.example.model.AiSummaryResult
import com.example.model.DailyTodoDraft
import com.example.model.DailyTodoExtractResult
import com.example.model.DraftStudyTask
import com.example.model.SubjectPlan
import com.example.model.SubtaskDraft
import com.example.model.TaskOrigin
import com.google.firebase.Firebase
import com.google.firebase.ai.GenerativeModel
import com.google.firebase.ai.ai
import com.google.firebase.ai.type.QuotaExceededException
import com.google.firebase.ai.type.RequestTimeoutException
import com.google.firebase.ai.type.Schema
import com.google.firebase.ai.type.ServerException
import com.google.firebase.ai.type.ThinkingLevel
import com.google.firebase.ai.type.generationConfig
import com.google.firebase.ai.type.thinkingConfig
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.TimeoutCancellationException
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.ensureActive
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeout
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import org.json.JSONArray
import org.json.JSONObject
import java.net.URI
import java.util.UUID
import java.util.concurrent.TimeUnit

private const val TAG = "StudyAiService"
private const val DEFAULT_GEMINI_MODEL = "gemini-3.8-flash"

object FreeLlmApiDefaults {
    const val DEFAULT_BASE_URL = "http://10.0.2.2:3001/v1"
    const val LOCALHOST_BASE_URL = "http://localhost:3001/v1"
    const val DEFAULT_MODEL = "auto"
    val ROUTING_MODELS = listOf("auto", "auto:fast", "auto:smart", "auto:reliable")
}

object OpenAiCompatHelper {

    fun requiresApiKey(type: AiProviderType): Boolean = when (type) {
        AiProviderType.FIREBASE_AI,
        AiProviderType.FREE_LLM_API,
        AiProviderType.OPENAI_COMPATIBLE -> false
        AiProviderType.OPENAI,
        AiProviderType.GEMINI,
        AiProviderType.OPENROUTER -> true
    }

    fun resolveBaseUrl(provider: AiProviderProfile): String {
        val raw = when (provider.type) {
            AiProviderType.FREE_LLM_API -> provider.baseUrl.trim().ifBlank { FreeLlmApiDefaults.DEFAULT_BASE_URL }
            AiProviderType.OPENROUTER -> provider.baseUrl.trim().ifBlank { "https://openrouter.ai/api/v1" }
            AiProviderType.OPENAI -> provider.baseUrl.trim().ifBlank { "https://api.openai.com/v1" }
            AiProviderType.GEMINI -> provider.baseUrl.trim().ifBlank { "https://generativelanguage.googleapis.com/v1beta" }
            AiProviderType.OPENAI_COMPATIBLE -> provider.baseUrl.trim()
            AiProviderType.FIREBASE_AI -> ""
        }
        var clean = raw.trimEnd('/')
        if (clean.isEmpty()) return ""

        val suffixes = listOf("/chat/completions", "/completions", "/models")
        for (suffix in suffixes) {
            if (clean.endsWith(suffix, ignoreCase = true)) {
                clean = clean.dropLast(suffix.length).trimEnd('/')
                break
            }
        }

        if (provider.type == AiProviderType.FREE_LLM_API) {
            val path = runCatching { URI(clean).path }.getOrNull().orEmpty()
            if (path.isBlank() || path == "/") {
                clean = "$clean/v1"
            }
        }
        return clean
    }

    fun resolveModel(provider: AiProviderProfile): String {
        val custom = provider.model.trim()
        if (custom.isNotEmpty()) return custom
        return when (provider.type) {
            AiProviderType.FREE_LLM_API -> FreeLlmApiDefaults.DEFAULT_MODEL
            AiProviderType.OPENROUTER -> "openai/gpt-4o-mini"
            AiProviderType.GEMINI -> DEFAULT_GEMINI_MODEL
            AiProviderType.OPENAI,
            AiProviderType.OPENAI_COMPATIBLE -> "gpt-4o-mini"
            AiProviderType.FIREBASE_AI -> DEFAULT_GEMINI_MODEL
        }
    }

    fun extractJsonPayload(rawText: String): String {
        var text = rawText.trim()
        if (text.startsWith("```")) {
            text = text
                .replace(Regex("^```(?:json|JSON)?\\s*\\n?"), "")
                .replace(Regex("\\n?```\\s*$"), "")
                .trim()
        }

        val firstBrace = text.indexOf('{')
        val firstBracket = text.indexOf('[')

        if (firstBrace >= 0 && (firstBracket < 0 || firstBrace < firstBracket)) {
            val lastBrace = text.lastIndexOf('}')
            if (lastBrace > firstBrace) {
                return text.substring(firstBrace, lastBrace + 1).trim()
            }
        } else if (firstBracket >= 0) {
            val lastBracket = text.lastIndexOf(']')
            if (lastBracket > firstBracket) {
                val arraySlice = text.substring(firstBracket, lastBracket + 1).trim()
                return JSONObject().put("tasks", JSONArray(arraySlice)).toString()
            }
        }
        return text
    }

    fun extractContentFromChatResponse(respBody: String): Pair<String, String?> {
        val parsed = JSONObject(respBody)
        val routedModel = parsed.optString("model").trim().ifBlank { null }
        val choices = parsed.optJSONArray("choices")
        if (choices != null && choices.length() > 0) {
            val choice = choices.getJSONObject(0)
            val message = choice.optJSONObject("message")
            if (message != null) {
                val contentAny = message.opt("content")
                val text = when (contentAny) {
                    is String -> contentAny.trim()
                    is JSONArray -> {
                        buildString {
                            for (i in 0 until contentAny.length()) {
                                val part = contentAny.opt(i)
                                when (part) {
                                    is JSONObject -> {
                                        val txt = part.optString("text").ifBlank { part.optString("content") }
                                        if (txt.isNotBlank()) append(txt)
                                    }
                                    is String -> append(part)
                                }
                            }
                        }.trim()
                    }
                    else -> ""
                }
                if (text.isNotBlank()) return text to routedModel
            }
            val legacyText = choice.optString("text").trim()
            if (legacyText.isNotBlank()) return legacyText to routedModel
        }
        val outputText = parsed.optString("output_text").trim()
        if (outputText.isNotBlank()) return outputText to routedModel
        throw IllegalStateException("Provider returned an empty completion response.")
    }

    fun parseModelsList(respBody: String, isGemini: Boolean): List<String> {
        val trimmed = respBody.trim()
        if (trimmed.isEmpty()) return emptyList()
        if (trimmed.startsWith("[")) {
            val arr = JSONArray(trimmed)
            return (0 until arr.length()).mapNotNull { i ->
                when (val item = arr.opt(i)) {
                    is String -> item.trim().takeIf { it.isNotEmpty() }
                    is JSONObject -> item.optString("id").ifBlank { item.optString("name") }.trim().takeIf { it.isNotEmpty() }
                    else -> null
                }
            }.distinct()
        }
        val obj = JSONObject(trimmed)
        val key = if (isGemini) "models" else "data"
        val arr = obj.optJSONArray(key) ?: obj.optJSONArray("models") ?: obj.optJSONArray("data") ?: JSONArray()
        return (0 until arr.length()).mapNotNull { i ->
            val item = arr.optJSONObject(i) ?: return@mapNotNull null
            val rawId = item.optString("id").ifBlank { item.optString("name") }.trim()
            val cleaned = if (isGemini) rawId.removePrefix("models/") else rawId
            cleaned.takeIf { it.isNotEmpty() }
        }.distinct()
    }
}

class StudyAiService {

    private val httpClient by lazy {
        OkHttpClient.Builder()
            .connectTimeout(20, TimeUnit.SECONDS)
            .readTimeout(45, TimeUnit.SECONDS)
            .build()
    }

    private val extractSchema by lazy {
        Schema.obj(
            properties = mapOf(
                "tasks" to Schema.array(
                    items = Schema.obj(
                        properties = mapOf(
                            "title" to Schema.string(description = "Concise study task title derived from the student's plan"),
                            "minutes" to Schema.integer(description = "Estimated duration in minutes, 10 to 240"),
                            "subtasks" to Schema.array(
                                items = Schema.string(),
                                description = "Optional 0-3 short actionable subtasks"
                            )
                        ),
                        optionalProperties = listOf("subtasks")
                    ),
                    description = "Actionable study tasks grounded in the student's input"
                )
            )
        )
    }

    private val dailyTodoSchema by lazy {
        Schema.obj(
            properties = mapOf(
                "tasks" to Schema.array(
                    items = Schema.obj(
                        properties = mapOf(
                            "title" to Schema.string(description = "Concise daily to-do item from the user's dictated plan"),
                            "minutes" to Schema.integer(description = "Estimated duration in minutes only if mentioned or clearly a study block; omit or null if no time applies", nullable = true)
                        ),
                        optionalProperties = listOf("minutes")
                    ),
                    description = "Daily to-do items grounded in the user's input"
                )
            )
        )
    }

    private val dailyTodoPrimaryModel by lazy {
        Firebase.ai.generativeModel(
            modelName = "gemini-4-hydrogen",
            generationConfig = generationConfig {
                responseMimeType = "application/json"
                responseSchema = dailyTodoSchema
                maxOutputTokens = 4096
                thinkingConfig = thinkingConfig {
                    thinkingLevel = ThinkingLevel.LOW
                }
            }
        )
    }

    private val dailyTodoFallbackModel by lazy {
        Firebase.ai.generativeModel(
            modelName = "gemini-3.5-flash-lite",
            generationConfig = generationConfig {
                responseMimeType = "application/json"
                responseSchema = dailyTodoSchema
                maxOutputTokens = 4096
                thinkingConfig = thinkingConfig {
                    thinkingLevel = ThinkingLevel.MINIMAL
                }
            }
        )
    }

    private val firebaseStructuredModel by lazy {
        Firebase.ai.generativeModel(
            modelName = DEFAULT_GEMINI_MODEL,
            generationConfig = generationConfig {
                responseMimeType = "application/json"
                responseSchema = extractSchema
            }
        )
    }

    private val firebaseTextModel by lazy {
        Firebase.ai.generativeModel(
            modelName = DEFAULT_GEMINI_MODEL
        )
    }

    suspend fun extractTasks(
        studentPlan: String,
        subjectPlans: List<SubjectPlan>,
        subjects: List<SubjectEntity>,
        chapters: List<ChapterEntity>,
        activeProvider: AiProviderProfile?,
        origin: TaskOrigin = TaskOrigin.AI_TEXT
    ): AiExtractResult {
        val localBaseline = StudyPlanParser.parseLocal(
            rawPlan = studentPlan,
            subjectPlans = subjectPlans,
            subjects = subjects,
            chapters = chapters,
            origin = origin
        )

        val prompt = buildExtractPrompt(studentPlan, subjectPlans)

        return try {
            val (rawJson, providerLabel) = if (activeProvider != null && activeProvider.type != AiProviderType.FIREBASE_AI) {
                validateProviderConfig(activeProvider)
                val reply = callCustomProvider(activeProvider, prompt, expectJson = true)
                val label = if (reply.routedModel != null && activeProvider.type == AiProviderType.FREE_LLM_API) {
                    "${activeProvider.name} (${reply.routedModel})"
                } else {
                    activeProvider.name
                }
                reply.text to label
            } else {
                val response = withTimeout(60_000L) {
                    firebaseStructuredModel.generateContent(prompt)
                }
                val text = response.text
                if (text.isNullOrBlank()) {
                    throw IllegalStateException("Gemini returned an empty response.")
                }
                text to "Built-in Gemini AI ($DEFAULT_GEMINI_MODEL)"
            }

            val parsed = runCatching {
                parseTasksJson(rawJson, subjectPlans, subjects, chapters, origin)
            }.getOrElse { parseErr ->
                Log.w(TAG, "Falling back to local parser after malformed AI JSON", parseErr)
                emptyList()
            }
            val grounded = AiGrounding.keepGrounded(parsed, studentPlan, subjectPlans, subjects, chapters)
            val finalTasks = grounded.ifEmpty { localBaseline }

            AiExtractResult(
                tasks = finalTasks,
                providerUsed = providerLabel,
                warning = if (grounded.isEmpty() && localBaseline.isNotEmpty()) {
                    "Filtered ungrounded suggestions and kept local parser matches."
                } else null
            )
        } catch (e: TimeoutCancellationException) {
            Log.e(TAG, "Task extraction timed out", e)
            throw IllegalStateException("AI request timed out after 60 seconds. Please try again.")
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            Log.e(TAG, "Task extraction failed", e)
            throw e
        }
    }

    private fun isTransientAiFailure(e: Exception): Boolean {
        if (e is RequestTimeoutException || e is QuotaExceededException) return true
        if (e is ServerException) {
            val message = e.message.orEmpty().lowercase()
            if ("app check" in message || Regex("""\b(?:400|401|403)\b""").containsMatchIn(message)) {
                return false
            }
            return Regex("""\b(?:429|503|504)\b""").containsMatchIn(message) ||
                listOf("unavailable", "overloaded", "high demand", "resource exhausted", "resource_exhausted", "quota", "rate limit", "too many requests", "deadline exceeded").any { it in message }
        }
        return false
    }

    private suspend fun streamWithFallback(
        primary: GenerativeModel,
        fallback: GenerativeModel,
        prompt: String
    ): String {
        suspend fun streamOnce(model: GenerativeModel): String {
            val buffer = StringBuilder()
            model.generateContentStream(prompt).collect { chunk ->
                buffer.append(chunk.text.orEmpty())
            }
            return buffer.toString()
        }

        try {
            return withTimeout(25_000L) { streamOnce(primary) }
        } catch (e: TimeoutCancellationException) {
            currentCoroutineContext().ensureActive()
            Log.w(TAG, "Daily to-do primary model timed out; falling back", e)
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            if (!isTransientAiFailure(e)) throw e
            Log.w(TAG, "Daily to-do primary model transient failure; falling back", e)
        }
        return withTimeout(35_000L) { streamOnce(fallback) }
    }

    suspend fun extractDailyTodos(
        dictatedPlan: String,
        subjects: List<SubjectEntity>,
        chapters: List<ChapterEntity>,
        activeProvider: AiProviderProfile?,
        origin: TaskOrigin = TaskOrigin.AI_VOICE
    ): DailyTodoExtractResult {
        val localBaseline = StudyPlanParser.parseDailyTodos(
            rawPlan = dictatedPlan,
            subjects = subjects,
            chapters = chapters,
            origin = origin
        )
        val prompt = buildDailyTodoPrompt(dictatedPlan)

        return try {
            val (rawJson, providerLabel) = if (activeProvider != null && activeProvider.type != AiProviderType.FIREBASE_AI) {
                validateProviderConfig(activeProvider)
                val reply = callCustomProvider(activeProvider, prompt, expectJson = true)
                val label = if (reply.routedModel != null && activeProvider.type == AiProviderType.FREE_LLM_API) {
                    "${activeProvider.name} (${reply.routedModel})"
                } else {
                    activeProvider.name
                }
                reply.text to label
            } else {
                val streamed = streamWithFallback(dailyTodoPrimaryModel, dailyTodoFallbackModel, prompt)
                if (streamed.isBlank()) {
                    throw IllegalStateException("Gemini returned an empty response.")
                }
                streamed to "Built-in Gemini AI (gemini-4-hydrogen)"
            }

            val parsed = runCatching {
                parseDailyTodosJson(rawJson, subjects, chapters, origin)
            }.getOrElse { parseErr ->
                Log.w(TAG, "Falling back to local daily parser after malformed AI JSON", parseErr)
                emptyList()
            }
            val finalTasks = parsed.ifEmpty { localBaseline }

            DailyTodoExtractResult(
                tasks = finalTasks,
                providerUsed = providerLabel,
                warning = if (parsed.isEmpty() && localBaseline.isNotEmpty()) {
                    "Used offline parser for your dictated to-do items."
                } else null
            )
        } catch (e: TimeoutCancellationException) {
            Log.e(TAG, "Daily to-do extraction timed out", e)
            throw IllegalStateException("AI request timed out. Please try again.")
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            Log.e(TAG, "Daily to-do extraction failed", e)
            throw e
        }
    }

    suspend fun generateSessionSummary(
        factsPrompt: String,
        activeProvider: AiProviderProfile?
    ): AiSummaryResult {
        return try {
            val (rawText, providerLabel) = if (activeProvider != null && activeProvider.type != AiProviderType.FIREBASE_AI) {
                validateProviderConfig(activeProvider)
                val reply = callCustomProvider(activeProvider, factsPrompt, expectJson = false)
                val label = if (reply.routedModel != null && activeProvider.type == AiProviderType.FREE_LLM_API) {
                    "${activeProvider.name} (${reply.routedModel})"
                } else {
                    activeProvider.name
                }
                reply.text to label
            } else {
                val response = withTimeout(60_000L) {
                    firebaseTextModel.generateContent(factsPrompt)
                }
                val text = response.text?.trim()
                if (text.isNullOrBlank()) {
                    throw IllegalStateException("Gemini returned an empty summary.")
                }
                text to "Built-in Gemini AI ($DEFAULT_GEMINI_MODEL)"
            }

            val numbersOk = AiGrounding.numbersMatchFacts(rawText, factsPrompt)
            AiSummaryResult(
                summary = rawText.trim(),
                providerUsed = providerLabel,
                warning = if (!numbersOk) "Review numbers carefully — some figures may be estimates." else null
            )
        } catch (e: TimeoutCancellationException) {
            Log.e(TAG, "Summary generation timed out", e)
            throw IllegalStateException("Summary generation timed out after 60 seconds.")
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            Log.e(TAG, "Summary generation failed", e)
            throw e
        }
    }

    suspend fun testProviderConnection(provider: AiProviderProfile?): String {
        val prompt = "Reply with exactly: FocusFlow AI ready."
        return if (provider == null || provider.type == AiProviderType.FIREBASE_AI) {
            val response = withTimeout(60_000L) {
                firebaseTextModel.generateContent(prompt)
            }
            response.text?.trim().orEmpty().ifBlank { "Connected to Firebase AI Logic." }
        } else {
            validateProviderConfig(provider)
            val reply = callCustomProvider(provider, prompt, expectJson = false)
            if (!reply.routedModel.isNullOrBlank()) {
                "${reply.text} (model: ${reply.routedModel})"
            } else {
                reply.text
            }
        }
    }

    suspend fun fetchAvailableModels(provider: AiProviderProfile): List<String> = withContext(Dispatchers.IO) {
        if (provider.type == AiProviderType.FIREBASE_AI) {
            return@withContext listOf(DEFAULT_GEMINI_MODEL)
        }
        val base = OpenAiCompatHelper.resolveBaseUrl(provider)
        require(base.isNotBlank()) { "Base URL is required to fetch models." }
        if (OpenAiCompatHelper.requiresApiKey(provider.type) && provider.apiKey.isBlank()) {
            throw IllegalStateException("Enter an API key first.")
        }

        val reqBuilder = if (provider.type == AiProviderType.GEMINI) {
            Request.Builder().url("$base/models?key=${provider.apiKey.trim()}").get()
        } else {
            Request.Builder()
                .url("$base/models")
                .header("Accept", "application/json")
                .apply {
                    if (provider.apiKey.isNotBlank()) {
                        header("Authorization", "Bearer ${provider.apiKey.trim()}")
                    }
                }
                .get()
        }

        val (isSuccess, code, body) = withTimeout(20_000L) {
            httpClient.newCall(reqBuilder.build()).execute().use { resp ->
                Triple(resp.isSuccessful, resp.code, resp.body?.string().orEmpty())
            }
        }
        if (!isSuccess) {
            throw IllegalStateException("HTTP $code: ${body.take(220)}")
        }
        val fetched = OpenAiCompatHelper.parseModelsList(body, isGemini = provider.type == AiProviderType.GEMINI)
        if (provider.type == AiProviderType.FREE_LLM_API) {
            (FreeLlmApiDefaults.ROUTING_MODELS + fetched).distinct()
        } else {
            fetched
        }
    }

    private fun validateProviderConfig(provider: AiProviderProfile) {
        if (OpenAiCompatHelper.requiresApiKey(provider.type) && provider.apiKey.isBlank()) {
            throw IllegalStateException("${provider.name} has no API key configured.")
        }
        if (provider.type != AiProviderType.FIREBASE_AI && provider.type != AiProviderType.GEMINI) {
            val base = OpenAiCompatHelper.resolveBaseUrl(provider)
            if (base.isBlank()) {
                throw IllegalStateException("Base URL is required for ${provider.name}.")
            }
        }
    }

    private fun buildExtractPrompt(studentPlan: String, subjectPlans: List<SubjectPlan>): String {
        val contextLines = if (subjectPlans.isNotEmpty()) {
            subjectPlans.joinToString("\n") { "- ${it.subjectName}: ${it.chaptersSummary.ifBlank { "general" }}" }
        } else {
            "- General study"
        }
        return """
            Extract concrete, actionable study tasks strictly from the student's study plan below.
            Do NOT invent topics or chapters that were not mentioned in the student's input or subject context.
            Selected subjects and chapters:
            $contextLines

            Student's study plan:
            "$studentPlan"

            Return valid JSON only (no markdown fences) matching {"tasks":[{"title":"...","minutes":30,"subtasks":["..."]}]}, with estimated minutes between 10 and 240.
        """.trimIndent()
    }

    private fun parseTasksJson(
        rawJson: String,
        subjectPlans: List<SubjectPlan>,
        subjects: List<SubjectEntity>,
        chapters: List<ChapterEntity>,
        origin: TaskOrigin
    ): List<DraftStudyTask> {
        val normalizedJson = OpenAiCompatHelper.extractJsonPayload(rawJson)
        val obj = JSONObject(normalizedJson)
        val arr = obj.optJSONArray("tasks")
            ?: obj.optJSONArray("items")
            ?: obj.optJSONArray("study_tasks")
            ?: JSONArray()
        return buildList {
            for (i in 0 until arr.length()) {
                val item = arr.optJSONObject(i) ?: continue
                val title = item.optString("title").trim()
                if (title.isBlank()) continue
                val mins = item.optInt("minutes", 25).coerceIn(10, 240)
                val matchedLocal = StudyPlanParser.parseLocal(title, subjectPlans, subjects, chapters, origin).firstOrNull()
                val subsArr = item.optJSONArray("subtasks") ?: JSONArray()
                val subtasks = (0 until subsArr.length()).mapNotNull { j ->
                    subsArr.optString(j).trim().takeIf { it.isNotEmpty() }?.let {
                        SubtaskDraft(UUID.randomUUID().toString(), it)
                    }
                }
                add(
                    DraftStudyTask(
                        id = UUID.randomUUID().toString(),
                        title = title,
                        estimatedMinutes = mins,
                        subjectId = matchedLocal?.subjectId ?: subjectPlans.firstOrNull()?.subjectId,
                        chapterId = matchedLocal?.chapterId,
                        subtasks = subtasks,
                        origin = origin
                    )
                )
            }
        }
    }

    private fun buildDailyTodoPrompt(dictatedPlan: String): String {
        return """
            Convert the user's dictated daily plan into a clean daily to-do list.
            For each task, preserve what they actually said.
            Duration ("minutes") is OPTIONAL:
            - Include "minutes" ONLY if the user mentioned a duration or countable workload (e.g., "45 minutes", "1 hour", "40 PYQs", "15 pages").
            - If no duration applies (e.g., general errands, chores, "revise notes" with no time given), omit "minutes" or set it to null.
            User's plan:
            "$dictatedPlan"
            Return valid JSON only: {"tasks":[{"title":"...","minutes":30}]} or {"tasks":[{"title":"...","minutes":null}]}.
        """.trimIndent()
    }

    private fun parseDailyTodosJson(
        rawJson: String,
        subjects: List<SubjectEntity>,
        chapters: List<ChapterEntity>,
        origin: TaskOrigin
    ): List<DailyTodoDraft> {
        val normalizedJson = OpenAiCompatHelper.extractJsonPayload(rawJson)
        val obj = JSONObject(normalizedJson)
        val arr = obj.optJSONArray("tasks")
            ?: obj.optJSONArray("items")
            ?: obj.optJSONArray("todos")
            ?: JSONArray()
        return buildList {
            for (i in 0 until arr.length()) {
                val item = arr.optJSONObject(i) ?: continue
                val title = item.optString("title").trim()
                if (title.isBlank()) continue
                val rawMinutes = if (item.isNull("minutes") || !item.has("minutes")) null else {
                    val m = item.optInt("minutes", 0)
                    if (m in 5..360) m else null
                }
                val matchedLocal = StudyPlanParser.parseDailyTodos(title, subjects, chapters, origin).firstOrNull()
                add(
                    DailyTodoDraft(
                        id = UUID.randomUUID().toString(),
                        title = title,
                        estimatedMinutes = rawMinutes ?: matchedLocal?.estimatedMinutes,
                        subjectId = matchedLocal?.subjectId,
                        chapterId = matchedLocal?.chapterId,
                        subtasks = emptyList(),
                        origin = origin
                    )
                )
            }
        }
    }

    private data class ProviderReply(
        val text: String,
        val routedModel: String? = null
    )

    private suspend fun callCustomProvider(
        provider: AiProviderProfile,
        prompt: String,
        expectJson: Boolean
    ): ProviderReply = withContext(Dispatchers.IO) {
        withTimeout(60_000L) {
            val jsonMedia = "application/json; charset=utf-8".toMediaType()
            when (provider.type) {
                AiProviderType.GEMINI -> {
                    val model = OpenAiCompatHelper.resolveModel(provider)
                    val base = OpenAiCompatHelper.resolveBaseUrl(provider)
                    val url = "$base/models/$model:generateContent?key=${provider.apiKey.trim()}"
                    val bodyObj = JSONObject().apply {
                        put("contents", JSONArray().put(JSONObject().apply {
                            put("parts", JSONArray().put(JSONObject().put("text", prompt)))
                        }))
                        if (expectJson) {
                            put("generationConfig", JSONObject().put("responseMimeType", "application/json"))
                        }
                    }
                    val req = Request.Builder()
                        .url(url)
                        .post(bodyObj.toString().toRequestBody(jsonMedia))
                        .build()
                    val (isSuccess, code, respBody) = httpClient.newCall(req).execute().use { resp ->
                        Triple(resp.isSuccessful, resp.code, resp.body?.string().orEmpty())
                    }
                    if (!isSuccess) {
                        throw IllegalStateException("HTTP $code: $respBody")
                    }
                    val parsed = JSONObject(respBody)
                    val text = parsed.getJSONArray("candidates")
                        .getJSONObject(0)
                        .getJSONObject("content")
                        .getJSONArray("parts")
                        .getJSONObject(0)
                        .getString("text")
                    ProviderReply(text = text, routedModel = model)
                }
                else -> {
                    val base = OpenAiCompatHelper.resolveBaseUrl(provider)
                    require(base.isNotBlank()) { "Base URL is required for OpenAI-compatible providers." }
                    val model = OpenAiCompatHelper.resolveModel(provider)

                    fun executeChatRequest(includeJsonFormat: Boolean): Pair<Int, Pair<String, String?>> {
                        val bodyObj = JSONObject().apply {
                            put("model", model)
                            put("messages", JSONArray().put(JSONObject().apply {
                                put("role", "user")
                                put("content", prompt)
                            }))
                            if (includeJsonFormat) {
                                put("response_format", JSONObject().put("type", "json_object"))
                            }
                        }
                        val reqBuilder = Request.Builder()
                            .url("$base/chat/completions")
                            .header("Content-Type", "application/json")
                            .header("Accept", "application/json")
                            .post(bodyObj.toString().toRequestBody(jsonMedia))
                        if (provider.apiKey.isNotBlank()) {
                            reqBuilder.header("Authorization", "Bearer ${provider.apiKey.trim()}")
                        }
                        return httpClient.newCall(reqBuilder.build()).execute().use { resp ->
                            val headerModel = resp.header("x-freellmapi-model")
                                ?: resp.header("x-model")
                                ?: resp.header("x-freellmapi-provider")
                            val respBody = resp.body?.string().orEmpty()
                            resp.code to (respBody to headerModel)
                        }
                    }

                    var (statusCode, resultPair) = executeChatRequest(includeJsonFormat = expectJson)
                    // Some free-tier upstream providers behind FreeLLMAPI or custom gateways reject response_format
                    if (statusCode in listOf(400, 422) && expectJson) {
                        val retry = executeChatRequest(includeJsonFormat = false)
                        statusCode = retry.first
                        resultPair = retry.second
                    }

                    val (respBody, headerModel) = resultPair
                    if (statusCode !in 200..299) {
                        throw IllegalStateException("HTTP $statusCode: $respBody")
                    }
                    val (content, bodyModel) = OpenAiCompatHelper.extractContentFromChatResponse(respBody)
                    ProviderReply(
                        text = content,
                        routedModel = bodyModel ?: headerModel
                    )
                }
            }
        }
    }
}
