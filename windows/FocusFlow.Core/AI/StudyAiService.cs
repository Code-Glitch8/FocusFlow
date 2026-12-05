namespace FocusFlow.Core.AI;

using System;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Core.Domain.Services;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
using System.Runtime.CompilerServices;
using System.Net.Http.Headers;

public interface IStudyAiService
{
    Task<AiExtractResult> ExtractTasksAsync(
        string studentPlan,
        IReadOnlyList<SubjectPlan> subjectPlans,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        AiProviderProfile? activeProvider,
        TaskOrigin origin = TaskOrigin.AI_TEXT,
        CancellationToken ct = default);

    Task<DailyTodoExtractResult> ExtractDailyTodosAsync(
        string dictatedPlan,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        AiProviderProfile? activeProvider,
        TaskOrigin origin = TaskOrigin.AI_VOICE,
        CancellationToken ct = default);

    Task<AiSummaryResult> GenerateSessionSummaryAsync(
        string factsPrompt,
        AiProviderProfile? activeProvider,
        CancellationToken ct = default);

    Task<string> TestProviderConnectionAsync(AiProviderProfile? provider, CancellationToken ct = default);

    Task<IReadOnlyList<string>> FetchAvailableModelsAsync(AiProviderProfile provider, CancellationToken ct = default);

    Task InitializeAsync(CancellationToken ct = default);

    IAsyncEnumerable<string> StreamChatAsync(AiChatRequest request, CancellationToken ct = default);

    Task<Dictionary<string, ProviderStatus>> GetProviderStatusAsync(CancellationToken ct = default);
}

public class ProviderStatus
{
    public bool IsAvailable { get; set; }
    public int AvgLatencyMs { get; set; }
    public double SuccessRate { get; set; }
    public string? LastError { get; set; }
    public DateTime? LastChecked { get; set; }
}

public class StudyAiService : IStudyAiService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<StudyAiService>? _logger;
    private const string DefaultGeminiModel = "gemini-3.8-flash";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public StudyAiService(HttpClient httpClient, ILogger<StudyAiService>? logger = null)
    {
        _httpClient = httpClient;
        _logger = logger;
        _httpClient.Timeout = TimeSpan.FromSeconds(60);
    }

    public async Task<AiExtractResult> ExtractTasksAsync(
        string studentPlan,
        IReadOnlyList<SubjectPlan> subjectPlans,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        AiProviderProfile? activeProvider,
        TaskOrigin origin = TaskOrigin.AI_TEXT,
        CancellationToken ct = default)
    {
        var localBaseline = StudyPlanParser.ParseLocal(studentPlan, subjectPlans, subjects, chapters, origin);
        var prompt = BuildExtractPrompt(studentPlan, subjectPlans);

        if (activeProvider == null || activeProvider.Type == AiProviderType.FIREBASE_AI)
        {
            return new AiExtractResult
            {
                Tasks = localBaseline,
                ProviderUsed = "Local parser",
                Warning = "No configured remote AI provider was available; tasks were extracted with the offline parser."
            };
        }

        try
        {
            var (rawJson, providerLabel) = await CallCustomProviderAsync(activeProvider, prompt, true, ct);

            var parsed = ParseTasksJson(rawJson, subjectPlans, subjects, chapters, origin);
            var grounded = AiGrounding.KeepGrounded(parsed, studentPlan, subjectPlans, subjects, chapters);
            var finalTasks = grounded.Count > 0 ? grounded : localBaseline;

            return new AiExtractResult
                {
                    Tasks = finalTasks,
                    ProviderUsed = providerLabel,
                    Warning = grounded.Count == 0 && localBaseline.Count > 0
                        ? "Filtered ungrounded suggestions and kept local parser matches."
                        : null
                };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (TimeoutException)
        {
            _logger?.LogError("Task extraction timed out");
            throw new InvalidOperationException("AI request timed out after 60 seconds. Please try again.");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Task extraction failed; falling back to the offline parser.");
            return new AiExtractResult
            {
                Tasks = localBaseline,
                ProviderUsed = "Local parser",
                Warning = $"Remote AI was unavailable ({ex.Message}). Used locally parsed tasks instead."
            };
        }
    }

    public async Task<DailyTodoExtractResult> ExtractDailyTodosAsync(
        string dictatedPlan,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        AiProviderProfile? activeProvider,
        TaskOrigin origin = TaskOrigin.AI_VOICE,
        CancellationToken ct = default)
    {
        var localBaseline = StudyPlanParser.ParseDailyTodos(dictatedPlan, subjects, chapters, origin);
        var prompt = BuildDailyTodoPrompt(dictatedPlan);

        if (activeProvider == null || activeProvider.Type == AiProviderType.FIREBASE_AI)
        {
            return new DailyTodoExtractResult
            {
                Tasks = localBaseline,
                ProviderUsed = "Local parser",
                Warning = "No configured remote AI provider was available; dictated tasks were parsed offline."
            };
        }

        try
        {
            var (rawJson, providerLabel) = await CallCustomProviderAsync(activeProvider, prompt, true, ct);

            var parsed = ParseDailyTodosJson(rawJson, subjects, chapters, origin);
            var finalTasks = parsed.Count > 0 ? parsed : localBaseline;

            return new DailyTodoExtractResult
                {
                    Tasks = finalTasks,
                    ProviderUsed = providerLabel,
                    Warning = parsed.Count == 0 && localBaseline.Count > 0
                        ? "Used offline parser for your dictated to-do items."
                        : null
                };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (TimeoutException)
        {
            _logger?.LogError("Daily to-do extraction timed out");
            throw new InvalidOperationException("AI request timed out. Please try again.");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Daily to-do extraction failed; falling back to the offline parser.");
            return new DailyTodoExtractResult
            {
                Tasks = localBaseline,
                ProviderUsed = "Local parser",
                Warning = $"Remote AI was unavailable ({ex.Message}). Used locally parsed tasks instead."
            };
        }
    }

    public async Task<AiSummaryResult> GenerateSessionSummaryAsync(
        string factsPrompt,
        AiProviderProfile? activeProvider,
        CancellationToken ct = default)
    {
        try
        {
            var (rawText, providerLabel) = activeProvider != null && activeProvider.Type != AiProviderType.FIREBASE_AI
                ? await CallCustomProviderAsync(activeProvider, factsPrompt, false, ct)
                : await CallFirebaseAiAsync(factsPrompt, false, ct);

            var text = rawText.Trim();
            if (string.IsNullOrWhiteSpace(text))
                throw new InvalidOperationException("Gemini returned an empty summary.");

            var numbersOk = AiGrounding.NumbersMatchFacts(text, factsPrompt);

            return new AiSummaryResult
                {
                    Summary = text,
                    ProviderUsed = providerLabel,
                    Warning = !numbersOk ? "Review numbers carefully — some figures may be estimates." : null
                };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (TimeoutException)
        {
            _logger?.LogError("Summary generation timed out");
            throw new InvalidOperationException("Summary generation timed out after 60 seconds.");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Summary generation failed");
            throw;
        }
    }

    public async Task<string> TestProviderConnectionAsync(AiProviderProfile? provider, CancellationToken ct = default)
    {
        var prompt = "Reply with exactly: FocusFlow AI ready.";

        if (provider == null || provider.Type == AiProviderType.FIREBASE_AI)
        {
            var (text, _) = await CallFirebaseAiAsync(prompt, false, ct);
            return string.IsNullOrWhiteSpace(text) ? "Connected to Firebase AI Logic." : text.Trim();
        }
        else
        {
            OpenAiCompatHelper.ValidateProviderConfig(provider);
            var (text, routedModel) = await CallCustomProviderAsync(provider, prompt, false, ct);
            return !string.IsNullOrWhiteSpace(routedModel) ? $"{text} (model: {routedModel})" : text;
        }
    }

    public async Task<IReadOnlyList<string>> FetchAvailableModelsAsync(AiProviderProfile provider, CancellationToken ct = default)
    {
        if (provider.Type == AiProviderType.FIREBASE_AI)
            return new[] { DefaultGeminiModel };

        var baseUrl = OpenAiCompatHelper.ResolveBaseUrl(provider);
        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new InvalidOperationException("Base URL is required to fetch models.");

        if (OpenAiCompatHelper.RequiresApiKey(provider.Type) && string.IsNullOrWhiteSpace(provider.ApiKey))
            throw new InvalidOperationException("Enter an API key first.");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                provider.Type == AiProviderType.GEMINI
                    ? $"{baseUrl}/models?key={provider.ApiKey.Trim()}"
                    : $"{baseUrl}/models");

            request.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

            if (provider.Type != AiProviderType.GEMINI && !string.IsNullOrWhiteSpace(provider.ApiKey))
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", provider.ApiKey.Trim());
            }

            using var response = await _httpClient.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {body[..Math.Min(220, body.Length)]}");

            var fetched = OpenAiCompatHelper.ParseModelsList(body, provider.Type == AiProviderType.GEMINI);

            if (provider.Type == AiProviderType.FREE_LLM_API)
            {
                return FreeLlmApiDefaults.RoutingModels.Concat(fetched).Distinct().ToList();
            }

            return fetched;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to fetch models");
            throw;
        }
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        // Initialization logic - can be overridden by subclasses or used for setup
        await Task.CompletedTask;
    }

    public async Task<Dictionary<string, ProviderStatus>> GetProviderStatusAsync(CancellationToken ct = default)
    {
        var status = new Dictionary<string, ProviderStatus>();

        // Check each configured provider
        var providers = new[]
        {
            new { Id = "freellmapi", Name = "FreeLLMAPI", BaseUrl = "http://localhost:3001/v1" },
            new { Id = "openai", Name = "OpenAI", BaseUrl = "https://api.openai.com/v1" },
            new { Id = "anthropic", Name = "Anthropic", BaseUrl = "https://api.anthropic.com" },
            new { Id = "google", Name = "Google Gemini", BaseUrl = "https://generativelanguage.googleapis.com" },
            new { Id = "ollama", Name = "Ollama (Local)", BaseUrl = "http://localhost:11434" }
        };

        foreach (var provider in providers)
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var isAvailable = await TestProviderConnection(provider.BaseUrl, ct);
                sw.Stop();

                status[provider.Id] = new ProviderStatus
                {
                    IsAvailable = isAvailable,
                    AvgLatencyMs = isAvailable ? (int)sw.ElapsedMilliseconds : 0,
                    SuccessRate = isAvailable ? 1.0 : 0.0,
                    LastError = isAvailable ? null : "Connection failed",
                    LastChecked = DateTime.UtcNow
                };
            }
            catch (Exception ex)
            {
                status[provider.Id] = new ProviderStatus
                {
                    IsAvailable = false,
                    AvgLatencyMs = 0,
                    SuccessRate = 0.0,
                    LastError = ex.Message,
                    LastChecked = DateTime.UtcNow
                };
            }
        }

        return status;
    }

    private async Task<bool> TestProviderConnection(string baseUrl, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/models");
            request.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await _httpClient.SendAsync(request, ct);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async IAsyncEnumerable<string> StreamChatAsync(
        AiChatRequest request,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (request.Messages.Count == 0)
            yield break;

        var providerId = (request.Provider ?? "freellmapi").Trim().ToLowerInvariant();
        var apiKey = ResolveChatApiKey(providerId, request.ApiKey);
        var baseUrl = string.IsNullOrWhiteSpace(request.BaseUrl)
            ? ResolveChatBaseUrl(providerId)
            : request.BaseUrl.Trim().TrimEnd('/');
        var model = ResolveChatModel(providerId, request.Model, request.RoutingMode);

        if (providerId is "google" or "gemini" or "firebase_ai" or "firebase-ai")
        {
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException("Gemini chat requires a key. Set AI.google.ApiKey or GEMINI_API_KEY in your environment.");

            await foreach (var chunk in StreamGeminiChatAsync(baseUrl, apiKey, model, request, ct))
                yield return chunk;
            yield break;
        }

        if (providerId == "anthropic" ||
            (providerId == "openai_compatible" && baseUrl.Contains("api.anthropic.com", StringComparison.OrdinalIgnoreCase)))
        {
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException("Anthropic chat requires an API key. Set AI.anthropic.ApiKey or ANTHROPIC_API_KEY.");

            await foreach (var chunk in StreamAnthropicChatAsync(baseUrl, apiKey, model, request, ct))
                yield return chunk;
            yield break;
        }

        var endpoint = ResolveOpenAiChatEndpoint(baseUrl);
        var messages = new JsonArray();
        foreach (var message in request.Messages)
        {
            messages.Add(new JsonObject
            {
                ["role"] = NormalizeChatRole(message.Role),
                ["content"] = message.Content
            });
        }

        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = messages,
            ["temperature"] = Math.Clamp(request.Temperature, 0d, 2d),
            ["max_tokens"] = Math.Clamp(request.MaxTokens <= 0 ? 2048 : request.MaxTokens, 1, 32768),
            ["stream"] = true
        };

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(body.ToJsonString(JsonOptions), Encoding.UTF8, "application/json")
        };
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        if (!string.IsNullOrWhiteSpace(apiKey))
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        if (providerId == "freellmapi")
        {
            httpRequest.Headers.TryAddWithoutValidation("x-freellmapi-model", model);
        }

        using var response = await _httpClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"AI provider returned HTTP {(int)response.StatusCode}: {Truncate(errorBody, 500)}");
        }

        await using var responseStream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(responseStream, Encoding.UTF8);
        while (true)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line == null) break;
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;

            var payload = line[5..].Trim();
            if (payload.Length == 0 || payload == "[DONE]") continue;

            var chunk = ExtractOpenAiStreamDelta(payload);
            if (!string.IsNullOrEmpty(chunk))
                yield return chunk;
        }
    }

    private async IAsyncEnumerable<string> StreamGeminiChatAsync(
        string baseUrl,
        string apiKey,
        string model,
        AiChatRequest request,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (!baseUrl.Contains("/v1beta", StringComparison.OrdinalIgnoreCase) &&
            !baseUrl.Contains("/v1", StringComparison.OrdinalIgnoreCase))
            baseUrl = baseUrl.TrimEnd('/') + "/v1beta";

        var contents = new JsonArray();
        var systemText = new List<string>();
        foreach (var message in request.Messages)
        {
            if (message.Role.Equals("system", StringComparison.OrdinalIgnoreCase))
            {
                systemText.Add(message.Content);
                continue;
            }

            contents.Add(new JsonObject
            {
                ["role"] = message.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user",
                ["parts"] = new JsonArray(new JsonObject { ["text"] = message.Content })
            });
        }

        var body = new JsonObject
        {
            ["contents"] = contents,
            ["generationConfig"] = new JsonObject
            {
                ["temperature"] = Math.Clamp(request.Temperature, 0d, 2d),
                ["maxOutputTokens"] = Math.Clamp(request.MaxTokens <= 0 ? 2048 : request.MaxTokens, 1, 32768)
            }
        };
        if (systemText.Count > 0)
        {
            body["systemInstruction"] = new JsonObject
            {
                ["parts"] = new JsonArray(new JsonObject { ["text"] = string.Join("\n\n", systemText) })
            };
        }

        var url = $"{baseUrl.TrimEnd('/')}/models/{Uri.EscapeDataString(model)}:streamGenerateContent?alt=sse&key={Uri.EscapeDataString(apiKey)}";
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body.ToJsonString(JsonOptions), Encoding.UTF8, "application/json")
        };
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var response = await _httpClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Gemini returned HTTP {(int)response.StatusCode}: {Truncate(errorBody, 500)}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (true)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line == null) break;
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
            var payload = line[5..].Trim();
            if (payload.Length == 0) continue;

            var chunk = ExtractGeminiStreamDelta(payload);
            if (!string.IsNullOrEmpty(chunk))
                yield return chunk;
        }
    }

    private async IAsyncEnumerable<string> StreamAnthropicChatAsync(
        string baseUrl,
        string apiKey,
        string model,
        AiChatRequest request,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var endpointBase = baseUrl.TrimEnd('/');
        if (endpointBase.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            endpointBase = endpointBase[..^3];
        var endpoint = endpointBase + "/v1/messages";

        var systemMessages = request.Messages
            .Where(m => m.Role.Equals("system", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Content);
        var userMessages = new JsonArray();
        foreach (var message in request.Messages.Where(m => !m.Role.Equals("system", StringComparison.OrdinalIgnoreCase)))
        {
            userMessages.Add(new JsonObject
            {
                ["role"] = message.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user",
                ["content"] = message.Content
            });
        }

        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = Math.Clamp(request.MaxTokens <= 0 ? 2048 : request.MaxTokens, 1, 32768),
            ["temperature"] = Math.Clamp(request.Temperature, 0d, 1d),
            ["messages"] = userMessages,
            ["stream"] = true
        };
        var systemPrompt = string.Join("\n\n", systemMessages);
        if (!string.IsNullOrWhiteSpace(systemPrompt)) body["system"] = systemPrompt;

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(body.ToJsonString(JsonOptions), Encoding.UTF8, "application/json")
        };
        httpRequest.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        httpRequest.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
        httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var response = await _httpClient.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Anthropic returned HTTP {(int)response.StatusCode}: {Truncate(errorBody, 500)}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (true)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line == null) break;
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
            var payload = line[5..].Trim();
            if (payload.Length == 0 || payload == "[DONE]") continue;

            var chunk = ExtractAnthropicStreamDelta(payload);
            if (!string.IsNullOrEmpty(chunk))
                yield return chunk;
        }
    }

    private static string ResolveChatApiKey(string providerId, string? suppliedKey)
    {
        if (!string.IsNullOrWhiteSpace(suppliedKey)) return suppliedKey.Trim();
        var environmentVariable = providerId switch
        {
            "openai" => "OPENAI_API_KEY",
            "google" or "gemini" => "GEMINI_API_KEY",
            "anthropic" => "ANTHROPIC_API_KEY",
            "openrouter" => "OPENROUTER_API_KEY",
            "firebase_ai" or "firebase-ai" => "FOCUSFLOW_GEMINI_API_KEY",
            _ => "FOCUSFLOW_AI_API_KEY"
        };
        return Environment.GetEnvironmentVariable(environmentVariable)?.Trim() ?? "";
    }

    private static string ResolveChatBaseUrl(string providerId) => providerId switch
    {
        "freellmapi" => FreeLlmApiDefaults.DefaultBaseUrl,
        "openai" => "https://api.openai.com/v1",
        "google" or "gemini" => "https://generativelanguage.googleapis.com/v1beta",
        "anthropic" => "https://api.anthropic.com",
        "openrouter" => "https://openrouter.ai/api/v1",
        "ollama" => "http://localhost:11434/v1",
        "firebase_ai" or "firebase-ai" => "https://generativelanguage.googleapis.com/v1beta",
        _ => "http://localhost:3001/v1"
    };

    private static string ResolveChatModel(string providerId, string? suppliedModel, string? routingMode)
    {
        if (providerId == "freellmapi")
        {
            var mode = (routingMode ?? "auto").Trim().ToLowerInvariant();
            var route = mode switch
            {
                "fast" => "auto:fast",
                "smart" => "auto:smart",
                "reliable" => "auto:reliable",
                _ => "auto"
            };
            if (string.IsNullOrWhiteSpace(suppliedModel) || suppliedModel.Equals("auto", StringComparison.OrdinalIgnoreCase))
                return route;
        }

        if (!string.IsNullOrWhiteSpace(suppliedModel)) return suppliedModel.Trim();
        return providerId switch
        {
            "openai" => "gpt-4o-mini",
            "google" or "gemini" => DefaultGeminiModel,
            "anthropic" => "claude-3-5-sonnet-latest",
            "openrouter" => "openai/gpt-4o-mini",
            "ollama" => "llama3.1",
            _ => FreeLlmApiDefaults.DefaultModel
        };
    }

    private static string ResolveOpenAiChatEndpoint(string baseUrl)
    {
        var clean = baseUrl.TrimEnd('/');
        if (clean.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            return clean;
        return clean.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
            ? clean + "/chat/completions"
            : clean + "/v1/chat/completions";
    }

    private static string NormalizeChatRole(string role) =>
        role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" :
        role.Equals("system", StringComparison.OrdinalIgnoreCase) ? "system" : "user";

    private static string ExtractOpenAiStreamDelta(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) ||
            choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            return "";

        var choice = choices[0];
        if (!choice.TryGetProperty("delta", out var delta) ||
            !delta.TryGetProperty("content", out var content))
            return "";

        if (content.ValueKind == JsonValueKind.String)
            return content.GetString() ?? "";
        if (content.ValueKind == JsonValueKind.Array)
        {
            var builder = new StringBuilder();
            foreach (var part in content.EnumerateArray())
            {
                if (part.ValueKind == JsonValueKind.Object &&
                    part.TryGetProperty("text", out var text) &&
                    text.ValueKind == JsonValueKind.String)
                    builder.Append(text.GetString());
            }
            return builder.ToString();
        }
        return "";
    }

    private static string ExtractGeminiStreamDelta(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) ||
            candidates.ValueKind != JsonValueKind.Array || candidates.GetArrayLength() == 0)
            return "";

        var candidate = candidates[0];
        if (!candidate.TryGetProperty("content", out var content) ||
            !content.TryGetProperty("parts", out var parts) ||
            parts.ValueKind != JsonValueKind.Array)
            return "";

        return string.Concat(parts.EnumerateArray()
            .Where(part => part.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
            .Select(part => part.GetProperty("text").GetString()));
    }

    private static string ExtractAnthropicStreamDelta(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        if (!doc.RootElement.TryGetProperty("type", out var type) ||
            type.GetString() != "content_block_delta")
            return "";
        if (!doc.RootElement.TryGetProperty("delta", out var delta) ||
            !delta.TryGetProperty("text", out var text))
            return "";
        return text.GetString() ?? "";
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength] + "…";

    private async Task<(string Text, string ProviderLabel)> CallFirebaseAiAsync(string prompt, bool expectJson, CancellationToken ct)
    {
        var apiKey = Environment.GetEnvironmentVariable("FOCUSFLOW_GEMINI_API_KEY")
            ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Firebase AI is not configured for Windows. Configure a Gemini API key or select FreeLLMAPI/OpenAI in AI Providers.");

        var provider = new AiProviderProfile(
            "firebase-ai", "Gemini API", AiProviderType.GEMINI,
            "https://generativelanguage.googleapis.com/v1beta", apiKey,
            DefaultGeminiModel, true);
        var (text, _) = await CallCustomProviderAsync(provider, prompt, expectJson, ct);
        return (text, "Gemini API");
    }

    private async Task<(string Text, string ProviderLabel)> CallFirebaseAiWithFallbackAsync(string prompt, CancellationToken ct)
    {
        return await CallFirebaseAiAsync(prompt, true, ct);
    }

    private async Task<(string Text, string ProviderLabel)> CallCustomProviderAsync(
        AiProviderProfile provider,
        string prompt,
        bool expectJson,
        CancellationToken ct)
    {
        OpenAiCompatHelper.ValidateProviderConfig(provider);

        var baseUrl = OpenAiCompatHelper.ResolveBaseUrl(provider);
        var model = OpenAiCompatHelper.ResolveModel(provider);

        if (provider.Type == AiProviderType.GEMINI)
        {
            var url = $"{baseUrl}/models/{model}:generateContent?key={provider.ApiKey.Trim()}";

            var bodyObj = new JsonObject
            {
                ["contents"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["parts"] = new JsonArray
                        {
                            new JsonObject { ["text"] = prompt }
                        }
                    }
                }
            };

            if (expectJson)
            {
                bodyObj["generationConfig"] = new JsonObject { ["responseMimeType"] = "application/json" };
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(bodyObj.ToJsonString(JsonOptions), System.Text.Encoding.UTF8, "application/json")
            };

            using var response = await _httpClient.SendAsync(request, ct);
            var respBody = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {respBody}");

            using var doc = JsonDocument.Parse(respBody);
            var text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString() ?? "";

            return (text, model);
        }
        else
        {
            // OpenAI-compatible
            var (content, routedModel) = await ExecuteChatRequestAsync(baseUrl, model, provider.ApiKey, prompt, expectJson, ct);
            var label = !string.IsNullOrWhiteSpace(routedModel) && provider.Type == AiProviderType.FREE_LLM_API
                ? $"{provider.Name} ({routedModel})"
                : provider.Name;

            return (content, label);
        }
    }

    private async Task<(string Content, string? RoutedModel)> ExecuteChatRequestAsync(
        string baseUrl,
        string model,
        string? apiKey,
        string prompt,
        bool expectJson,
        CancellationToken ct)
    {
        var bodyObj = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = prompt
                }
            }
        };

        if (expectJson)
        {
            bodyObj["response_format"] = new JsonObject { ["type"] = "json_object" };
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/chat/completions")
        {
            Content = new StringContent(bodyObj.ToJsonString(JsonOptions), System.Text.Encoding.UTF8, "application/json")
        };

        request.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey.Trim());
        }

        using var response = await _httpClient.SendAsync(request, ct);
        var respBody = await response.Content.ReadAsStringAsync(ct);

        var headerModel = response.Headers.TryGetValues("x-freellmapi-model", out var h1) ? h1.FirstOrDefault()
            : response.Headers.TryGetValues("x-model", out var h2) ? h2.FirstOrDefault()
            : response.Headers.TryGetValues("x-freellmapi-provider", out var h3) ? h3.FirstOrDefault()
            : null;

        if (!response.IsSuccessStatusCode)
        {
            // Retry without response_format if 400/422
            if ((response.StatusCode == System.Net.HttpStatusCode.BadRequest ||
                 response.StatusCode == (System.Net.HttpStatusCode)422) && expectJson)
            {
                bodyObj.Remove("response_format");
                request.Content = new StringContent(bodyObj.ToJsonString(JsonOptions), System.Text.Encoding.UTF8, "application/json");

                using var retryResponse = await _httpClient.SendAsync(request, ct);
                var retryBody = await retryResponse.Content.ReadAsStringAsync(ct);

                headerModel = retryResponse.Headers.TryGetValues("x-freellmapi-model", out h1) ? h1.FirstOrDefault()
                    : retryResponse.Headers.TryGetValues("x-model", out h2) ? h2.FirstOrDefault()
                    : retryResponse.Headers.TryGetValues("x-freellmapi-provider", out h3) ? h3.FirstOrDefault()
                    : null;

                if (!retryResponse.IsSuccessStatusCode)
                    throw new InvalidOperationException($"HTTP {(int)retryResponse.StatusCode}: {retryBody}");

                var (retryContent, retryBodyModel) = OpenAiCompatHelper.ExtractContentFromChatResponse(retryBody);
                return (retryContent, retryBodyModel ?? headerModel);
            }

            throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {respBody}");
        }

        var (resultContent, finalBodyModel) = OpenAiCompatHelper.ExtractContentFromChatResponse(respBody);
        return (resultContent, finalBodyModel ?? headerModel);
    }

    private static IReadOnlyList<DraftStudyTask> ParseTasksJson(
        string rawJson,
        IReadOnlyList<SubjectPlan> subjectPlans,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        TaskOrigin origin)
    {
        var normalizedJson = OpenAiCompatHelper.ExtractJsonPayload(rawJson);
        using var doc = JsonDocument.Parse(normalizedJson);
        var root = doc.RootElement;

        var arr = root.TryGetProperty("tasks", out var t) ? t
            : root.TryGetProperty("items", out var i) ? i
            : root.TryGetProperty("study_tasks", out var st) ? st
            : default;

        if (arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<DraftStudyTask>();

        var results = new List<DraftStudyTask>();
        var firstSubjectId = subjectPlans.FirstOrDefault()?.SubjectId;

        foreach (var item in arr.EnumerateArray())
        {
            var title = item.TryGetProperty("title", out var titleProp) ? titleProp.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(title))
                continue;

            var mins = item.TryGetProperty("minutes", out var mProp) && mProp.ValueKind == JsonValueKind.Number
                ? mProp.GetInt32()
                : 25;
            mins = Math.Clamp(mins, 10, 240);

            var matchedLocal = StudyPlanParser.ParseLocal(title, subjectPlans, subjects, chapters, origin).FirstOrDefault();

            var subtasks = new List<SubtaskDraft>();
            if (item.TryGetProperty("subtasks", out var subsProp) && subsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var sub in subsProp.EnumerateArray())
                {
                    var subTitle = sub.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(subTitle))
                        subtasks.Add(new SubtaskDraft(Guid.NewGuid().ToString(), subTitle));
                }
            }

            results.Add(new FocusFlow.Core.Domain.Models.DraftStudyTask(
                Guid.NewGuid().ToString(),
                title,
                mins,
                matchedLocal?.SubjectId ?? firstSubjectId,
                matchedLocal?.ChapterId,
                subtasks,
                origin
            ));
        }

        return results;
    }

    private static IReadOnlyList<DailyTodoDraft> ParseDailyTodosJson(
        string rawJson,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        TaskOrigin origin)
    {
        var normalizedJson = OpenAiCompatHelper.ExtractJsonPayload(rawJson);
        using var doc = JsonDocument.Parse(normalizedJson);
        var root = doc.RootElement;

        var arr = root.TryGetProperty("tasks", out var t) ? t
            : root.TryGetProperty("items", out var i) ? i
            : root.TryGetProperty("todos", out var td) ? td
            : default;

        if (arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<DailyTodoDraft>();

        var results = new List<DailyTodoDraft>();

        foreach (var item in arr.EnumerateArray())
        {
            var title = item.TryGetProperty("title", out var titleProp) ? titleProp.GetString()?.Trim() : null;
            if (string.IsNullOrWhiteSpace(title))
                continue;

            int? rawMinutes = null;
            if (item.TryGetProperty("minutes", out var mProp))
            {
                if (mProp.ValueKind != JsonValueKind.Null && mProp.ValueKind == JsonValueKind.Number)
                {
                    var m = mProp.GetInt32();
                    if (m >= 5 && m <= 360)
                        rawMinutes = m;
                }
            }

            var matchedLocal = StudyPlanParser.ParseDailyTodos(title, subjects, chapters, origin).FirstOrDefault();

            results.Add(new FocusFlow.Core.Domain.Models.DailyTodoDraft(
                Guid.NewGuid().ToString(),
                title,
                rawMinutes ?? matchedLocal?.EstimatedMinutes,
                matchedLocal?.SubjectId,
                matchedLocal?.ChapterId,
                Array.Empty<FocusFlow.Core.Domain.Models.SubtaskDraft>(),
                origin
            ));
        }

        return results;
    }

    private static string BuildExtractPrompt(string studentPlan, IReadOnlyList<SubjectPlan> subjectPlans)
    {
        var contextLines = subjectPlans.Count > 0
            ? subjectPlans.Select(sp => $"- {sp.SubjectName}: {sp.ChaptersSummary}")
            : new[] { "- General study" };

        return $$"""
            Extract concrete, actionable study tasks strictly from the student's study plan below.
            Do NOT invent topics or chapters that were not mentioned in the student's input or subject context.
            Selected subjects and chapters:
            {{string.Join("\n", contextLines)}}

            Student's study plan:
            "{{studentPlan}}"

            Return valid JSON only (no markdown fences) matching {"tasks":[{"title":"...","minutes":30,"subtasks":["..."]}]}, with estimated minutes between 10 and 240.
            """;
    }

    private static string BuildDailyTodoPrompt(string dictatedPlan)
    {
        return $$"""
            Convert the user's dictated daily plan into a clean daily to-do list.
            For each task, preserve what they actually said.
            Duration ("minutes") is OPTIONAL:
            - Include "minutes" ONLY if the user mentioned a duration or countable workload (e.g., "45 minutes", "1 hour", "40 PYQs", "15 pages").
            - If no duration applies (e.g., general errands, chores, "revise notes" with no time given), omit "minutes" or set it to null.
            User's plan:
            "{{dictatedPlan}}"
            Return valid JSON only: {"tasks":[{"title":"...","minutes":30}]} or {"tasks":[{"title":"...","minutes":null}]}.
            """;
    }
}

public static class JsonExtensions
{
    public static string ToJsonString(this JsonNode node, JsonSerializerOptions? options = null)
    {
        return JsonSerializer.Serialize(node, options);
    }
}