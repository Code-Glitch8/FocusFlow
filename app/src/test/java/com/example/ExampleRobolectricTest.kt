package com.example

import android.content.Context
import androidx.test.core.app.ApplicationProvider
import com.example.ai.OpenAiCompatHelper
import com.example.ai.StudyAiService
import com.example.data.local.SubjectEntity
import com.example.model.AiProviderProfile
import com.example.model.AiProviderType
import com.example.model.SubjectPlan
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.io.BufferedInputStream
import java.net.ServerSocket
import java.nio.charset.StandardCharsets
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicBoolean
import kotlin.concurrent.thread

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class ExampleRobolectricTest {

    @Test
    fun `read string from context`() {
        val context = ApplicationProvider.getApplicationContext<Context>()
        val appName = context.getString(R.string.app_name)
        assertEquals("FocusFlow", appName)
    }

    @Test
    fun `extractJsonPayload handles markdown fences and bare arrays`() {
        val fenced = """
            Here are your tasks:
            ```json
            {"tasks":[{"title":"Solve Physics PYQs","minutes":45}]}
            ```
        """.trimIndent()
        val objJson = OpenAiCompatHelper.extractJsonPayload(fenced)
        assertTrue(objJson.startsWith("{"))
        assertTrue(objJson.contains("Solve Physics PYQs"))

        val arrayOnly = """[{"title":"Revise Mechanics","minutes":30}]"""
        val wrapped = OpenAiCompatHelper.extractJsonPayload(arrayOnly)
        assertTrue(wrapped.contains("\"tasks\""))
        assertTrue(wrapped.contains("Revise Mechanics"))
    }

    @Test
    fun `studyAiService works with FreeLLMAPI endpoints and response_format fallback`() = runTest {
        val recordedRequests = CopyOnWriteArrayList<String>()
        val server = ServerSocket(0)
        val port = server.localPort
        val running = AtomicBoolean(true)

        val worker = thread(isDaemon = true) {
            while (running.get()) {
                val socket = runCatching { server.accept() }.getOrNull() ?: break
                socket.use { s ->
                    val input = BufferedInputStream(s.getInputStream())
                    val rawHeaderBytes = StringBuilder()
                    while (true) {
                        val b = input.read()
                        if (b == -1) break
                        rawHeaderBytes.append(b.toChar())
                        if (rawHeaderBytes.endsWith("\r\n\r\n")) break
                    }
                    val headerText = rawHeaderBytes.toString()
                    val firstLine = headerText.lineSequence().firstOrNull().orEmpty()
                    val contentLength = headerText.lineSequence()
                        .firstOrNull { it.startsWith("Content-Length:", ignoreCase = true) }
                        ?.substringAfter(":")?.trim()?.toIntOrNull() ?: 0
                    val bodyBytes = ByteArray(contentLength)
                    var read = 0
                    while (read < contentLength) {
                        val n = input.read(bodyBytes, read, contentLength - read)
                        if (n <= 0) break
                        read += n
                    }
                    val reqBody = String(bodyBytes, StandardCharsets.UTF_8)
                    recordedRequests.add("$firstLine|$headerText|$reqBody")

                    val (statusLine, jsonResp) = when {
                        firstLine.startsWith("GET /v1/models") -> {
                            "200 OK" to """{"data":[{"id":"llama-3.3-70b-versatile"},{"id":"gemini-2.5-flash"}]}"""
                        }
                        firstLine.startsWith("POST /v1/chat/completions") && reqBody.contains("response_format") -> {
                            "400 Bad Request" to """{"error":{"message":"response_format is not supported by upstream provider"}}"""
                        }
                        firstLine.startsWith("POST /v1/chat/completions") && reqBody.contains("Reply with exactly") -> {
                            "200 OK" to """{"model":"groq/llama-3.3-70b","choices":[{"message":{"content":"FocusFlow AI ready."}}]}"""
                        }
                        firstLine.startsWith("POST /v1/chat/completions") && reqBody.contains("Focus time:") -> {
                            "200 OK" to """{"model":"auto","choices":[{"message":{"content":"Great job completing 40 minutes of Physics focus!"}}]}"""
                        }
                        firstLine.startsWith("POST /v1/chat/completions") -> {
                            val fencedTasks = "```json\n{\\\"tasks\\\":[{\\\"title\\\":\\\"Solve Physics Electrostatics PYQs\\\",\\\"minutes\\\":45}]}\n```"
                            "200 OK" to """{"model":"cerebras/llama-3.3","choices":[{"message":{"content":"$fencedTasks"}}]}"""
                        }
                        else -> "404 Not Found" to """{"error":"not found"}"""
                    }

                    val respBytes = jsonResp.toByteArray(StandardCharsets.UTF_8)
                    val httpResp = "HTTP/1.1 $statusLine\r\nContent-Type: application/json\r\nContent-Length: ${respBytes.size}\r\nConnection: close\r\n\r\n"
                    s.getOutputStream().write(httpResp.toByteArray(StandardCharsets.UTF_8))
                    s.getOutputStream().write(respBytes)
                    s.getOutputStream().flush()
                }
            }
        }

        try {
            val service = StudyAiService()
            val provider = AiProviderProfile(
                id = "free1",
                name = "FreeLLMAPI",
                type = AiProviderType.FREE_LLM_API,
                baseUrl = "http://127.0.0.1:$port",
                model = "",
                apiKey = "freellmapi-test-key"
            )

            // 1. /v1/models
            val models = service.fetchAvailableModels(provider)
            assertTrue(models.contains("auto"))
            assertTrue(models.contains("llama-3.3-70b-versatile"))

            // 2. Test connection
            val ping = service.testProviderConnection(provider)
            assertTrue(ping.contains("FocusFlow AI ready."))
            assertTrue(ping.contains("groq/llama-3.3-70b"))

            // 3. Task extraction with automatic 400 response_format fallback retry + fenced JSON
            val extracted = service.extractTasks(
                studentPlan = "Solve Physics Electrostatics PYQs for 45 minutes",
                subjectPlans = listOf(SubjectPlan(1L, "Physics", chaptersSummary = "Electrostatics")),
                subjects = listOf(SubjectEntity(id = 1L, name = "Physics")),
                chapters = emptyList(),
                activeProvider = provider
            )
            assertEquals(1, extracted.tasks.size)
            assertEquals("Solve Physics Electrostatics PYQs", extracted.tasks.first().title)
            assertTrue(extracted.providerUsed.contains("cerebras/llama-3.3"))

            // 4. Session summary
            val summary = service.generateSessionSummary(
                factsPrompt = "Focus time: 40 minutes, Subject: Physics",
                activeProvider = provider
            )
            assertTrue(summary.summary.contains("40 minutes"))

            // Verify Authorization Bearer header and model="auto" sent on chat calls
            val chatReqs = recordedRequests.filter { it.startsWith("POST /v1/chat/completions") }
            assertTrue(chatReqs.all { it.contains("Authorization: Bearer freellmapi-test-key", ignoreCase = true) })
            assertTrue(chatReqs.all { it.contains("\"model\":\"auto\"") })
        } finally {
            running.set(false)
            runCatching { server.close() }
            worker.join(1000)
        }
    }
}
