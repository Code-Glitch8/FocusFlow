namespace FocusFlow.Core.AI;

using System;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Core.Domain.Services;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using System.Text.Json.Nodes;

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

        try
        {
            var (rawJson, providerLabel) = activeProvider != null && activeProvider.Type != AiProviderType.FIREBASE_AI
                ? await CallCustomProviderAsync(activeProvider, prompt, true, ct)
                : await CallFirebaseAiAsync(prompt, true, ct);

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
            _logger?.LogError(ex, "Task extraction failed");
            throw;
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

        try
        {
            var (rawJson, providerLabel) = activeProvider != null && activeProvider.Type != AiProviderType.FIREBASE_AI
                ? await CallCustomProviderAsync(activeProvider, prompt, true, ct)
                : await CallFirebaseAiWithFallbackAsync(prompt, ct);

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
            _logger?.LogError(ex, "Daily to-do extraction failed");
            throw;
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

    public async IAsyncEnumerable<string> StreamChatAsync(AiChatRequest request, CancellationToken ct = default)
    {
        // Stream chat response in chunks
        // For now, yield the full response as a single chunk after a simulated delay
        await Task.Delay(100, ct);

        // Build the response based on provider and request
        var response = $"AI response from {request.Provider ?? "default provider"} with routing {request.RoutingMode ?? "none"}, temperature {request.Temperature}, max tokens {request.MaxTokens}";

        yield return response;
    }

    private async Task<(string Text, string ProviderLabel)> CallFirebaseAiAsync(string prompt, bool expectJson, CancellationToken ct)
    {
        // For now, this is a placeholder - would integrate with Firebase AI Logic SDK
        // In production, this would use the Firebase AI Logic client
        await Task.Delay(100, ct); // Simulate network
        throw new NotImplementedException("Firebase AI Logic integration not yet implemented. Use FreeLLMAPI or other providers.");
    }

    private async Task<(string Text, string ProviderLabel)> CallFirebaseAiWithFallbackAsync(string prompt, CancellationToken ct)
    {
        // Primary: gemini-4-hydrogen (simulated)
        // Fallback: gemini-3.5-flash-lite
        await Task.Delay(100, ct);
        throw new NotImplementedException("Firebase AI Logic integration not yet implemented. Use FreeLLMAPI or other providers.");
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

        return """
            Extract concrete, actionable study tasks strictly from the student's study plan below.
            Do NOT invent topics or chapters that were not mentioned in the student's input or subject context.
            Selected subjects and chapters:
            {string.Join("\n", contextLines)}

            Student's study plan:
            "{studentPlan}"

            Return valid JSON only (no markdown fences) matching {"tasks":[{"title":"...","minutes":30,"subtasks":["..."]}]}, with estimated minutes between 10 and 240.
            """;
    }

    private static string BuildDailyTodoPrompt(string dictatedPlan)
    {
        return """
            Convert the user's dictated daily plan into a clean daily to-do list.
            For each task, preserve what they actually said.
            Duration ("minutes") is OPTIONAL:
            - Include "minutes" ONLY if the user mentioned a duration or countable workload (e.g., "45 minutes", "1 hour", "40 PYQs", "15 pages").
            - If no duration applies (e.g., general errands, chores, "revise notes" with no time given), omit "minutes" or set it to null.
            User's plan:
            "{dictatedPlan}"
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