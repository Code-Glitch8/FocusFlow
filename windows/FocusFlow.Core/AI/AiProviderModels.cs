namespace FocusFlow.Core.AI;

using FocusFlow.Core.Domain.Models;
using System.Text.Json.Serialization;

public static class FreeLlmApiDefaults
{
    public const string DefaultBaseUrl = "http://localhost:3001/v1";
    public const string DefaultModel = "auto";
    public static readonly IReadOnlyList<string> RoutingModels = new[]
    {
        "auto",
        "auto:fast",
        "auto:smart",
        "auto:reliable"
    };
}

public static class OpenAiCompatHelper
{
    public static void ValidateProviderConfig(AiProviderProfile provider)
    {
        if (provider == null)
            throw new ArgumentNullException(nameof(provider));

        var baseUrl = ResolveBaseUrl(provider);
        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new InvalidOperationException("Base URL is required for this provider type.");

        if (RequiresApiKey(provider.Type) && string.IsNullOrWhiteSpace(provider.ApiKey))
            throw new InvalidOperationException($"API key is required for {provider.Type} provider.");
    }

    public static bool RequiresApiKey(AiProviderType type) => type switch
    {
        AiProviderType.FIREBASE_AI => false,
        AiProviderType.FREE_LLM_API => false,
        AiProviderType.OPENAI_COMPATIBLE => false,
        AiProviderType.OPENAI => true,
        AiProviderType.GEMINI => true,
        AiProviderType.OPENROUTER => true,
        _ => true
    };

    public static string ResolveBaseUrl(AiProviderProfile provider)
    {
        var raw = provider.Type switch
        {
            AiProviderType.FREE_LLM_API => string.IsNullOrWhiteSpace(provider.BaseUrl) ? FreeLlmApiDefaults.DefaultBaseUrl : provider.BaseUrl.Trim(),
            AiProviderType.OPENROUTER => string.IsNullOrWhiteSpace(provider.BaseUrl) ? "https://openrouter.ai/api/v1" : provider.BaseUrl.Trim(),
            AiProviderType.OPENAI => string.IsNullOrWhiteSpace(provider.BaseUrl) ? "https://api.openai.com/v1" : provider.BaseUrl.Trim(),
            AiProviderType.GEMINI => string.IsNullOrWhiteSpace(provider.BaseUrl) ? "https://generativelanguage.googleapis.com/v1beta" : provider.BaseUrl.Trim(),
            AiProviderType.OPENAI_COMPATIBLE => provider.BaseUrl.Trim(),
            AiProviderType.FIREBASE_AI => "",
            _ => provider.BaseUrl.Trim()
        };

        if (string.IsNullOrWhiteSpace(raw))
            return "";

        var clean = raw.TrimEnd('/');

        var suffixes = new[] { "/chat/completions", "/completions", "/models" };
        foreach (var suffix in suffixes)
        {
            if (clean.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                clean = clean[..^suffix.Length].TrimEnd('/');
                break;
            }
        }

        if (provider.Type == AiProviderType.FREE_LLM_API)
        {
            try
            {
                var uri = new Uri(clean);
                var path = uri.AbsolutePath;
                if (string.IsNullOrWhiteSpace(path) || path == "/")
                {
                    clean = $"{clean}/v1";
                }
            }
            catch
            {
                clean = $"{clean}/v1";
            }
        }

        return clean;
    }

    public static string ResolveModel(AiProviderProfile provider)
    {
        var custom = provider.Model?.Trim() ?? "";
        if (!string.IsNullOrEmpty(custom))
            return custom;

        return provider.Type switch
        {
            AiProviderType.FREE_LLM_API => FreeLlmApiDefaults.DefaultModel,
            AiProviderType.OPENROUTER => "openai/gpt-4o-mini",
            AiProviderType.GEMINI => "gemini-3.8-flash",
            AiProviderType.OPENAI => "gpt-4o-mini",
            AiProviderType.OPENAI_COMPATIBLE => "gpt-4o-mini",
            AiProviderType.FIREBASE_AI => "gemini-3.8-flash",
            _ => "gpt-4o-mini"
        };
    }

    public static string ExtractJsonPayload(string rawText)
    {
        var text = rawText.Trim();

        if (text.StartsWith("```"))
        {
            text = System.Text.RegularExpressions.Regex.Replace(text, @"^```(?:json|JSON)?\s*\n?", "");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\n?```\s*$", "");
            text = text.Trim();
        }

        var firstBrace = text.IndexOf('{');
        var firstBracket = text.IndexOf('[');

        if (firstBrace >= 0 && (firstBracket < 0 || firstBrace < firstBracket))
        {
            var lastBrace = text.LastIndexOf('}');
            if (lastBrace > firstBrace)
            {
                return text.Substring(firstBrace, lastBrace - firstBrace + 1).Trim();
            }
        }
        else if (firstBracket >= 0)
        {
            var lastBracket = text.LastIndexOf(']');
            if (lastBracket > firstBracket)
            {
                var arraySlice = text.Substring(firstBracket, lastBracket - firstBracket + 1).Trim();
                return $"{{\"tasks\":{arraySlice}}}";
            }
        }

        return text;
    }

    public static (string Content, string? RoutedModel) ExtractContentFromChatResponse(string respBody)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(respBody);
        var root = doc.RootElement;

        var routedModel = root.TryGetProperty("model", out var modelProp) && modelProp.ValueKind == System.Text.Json.JsonValueKind.String
            ? modelProp.GetString()?.Trim()
            : null;

        if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var choice in choices.EnumerateArray())
            {
                if (choice.TryGetProperty("message", out var message))
                {
                    if (message.TryGetProperty("content", out var content))
                    {
                        string text;
                        if (content.ValueKind == System.Text.Json.JsonValueKind.String)
                        {
                            text = content.GetString()?.Trim() ?? "";
                        }
                        else if (content.ValueKind == System.Text.Json.JsonValueKind.Array)
                        {
                            var sb = new System.Text.StringBuilder();
                            foreach (var part in content.EnumerateArray())
                            {
                                if (part.ValueKind == System.Text.Json.JsonValueKind.Object)
                                {
                                    if (part.TryGetProperty("text", out var txt) && txt.ValueKind == System.Text.Json.JsonValueKind.String)
                                    {
                                        var t = txt.GetString();
                                        if (!string.IsNullOrWhiteSpace(t)) sb.Append(t);
                                    }
                                    else if (part.TryGetProperty("content", out var cnt) && cnt.ValueKind == System.Text.Json.JsonValueKind.String)
                                    {
                                        var t = cnt.GetString();
                                        if (!string.IsNullOrWhiteSpace(t)) sb.Append(t);
                                    }
                                }
                                else if (part.ValueKind == System.Text.Json.JsonValueKind.String)
                                {
                                    sb.Append(part.GetString());
                                }
                            }
                            text = sb.ToString().Trim();
                        }
                        else
                        {
                            text = "";
                        }

                        if (!string.IsNullOrWhiteSpace(text))
                            return (text, routedModel);
                    }
                }

                if (choice.TryGetProperty("text", out var legacyText) && legacyText.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    var t = legacyText.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(t))
                        return (t, routedModel);
                }
            }
        }

        if (root.TryGetProperty("output_text", out var outputText) && outputText.ValueKind == System.Text.Json.JsonValueKind.String)
        {
            var t = outputText.GetString()?.Trim();
            if (!string.IsNullOrWhiteSpace(t))
                return (t, routedModel);
        }

        throw new InvalidOperationException("Provider returned an empty completion response.");
    }

    public static IReadOnlyList<string> ParseModelsList(string respBody, bool isGemini)
    {
        var trimmed = respBody.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return Array.Empty<string>();

        using var doc = System.Text.Json.JsonDocument.Parse(trimmed);
        var root = doc.RootElement;

        if (root.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            var results = new List<string>();
            foreach (var item in root.EnumerateArray())
            {
                if (item.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    var s = item.GetString()?.Trim();
                    if (!string.IsNullOrEmpty(s)) results.Add(s);
                }
                else if (item.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    var id = item.TryGetProperty("id", out var idProp) ? idProp.GetString()?.Trim() : null;
                    if (string.IsNullOrEmpty(id))
                        id = item.TryGetProperty("name", out var nameProp) ? nameProp.GetString()?.Trim() : null;
                    if (!string.IsNullOrEmpty(id)) results.Add(id!);
                }
            }
            return results.Distinct().ToList();
        }

        if (root.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            var key = isGemini ? "models" : "data";
            var arr = root.TryGetProperty(key, out var arrProp) ? arrProp
                : root.TryGetProperty("models", out var mProp) ? mProp
                : root.TryGetProperty("data", out var dProp) ? dProp
                : default;

            if (arr.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                var results = new List<string>();
                foreach (var item in arr.EnumerateArray())
                {
                    if (item.ValueKind != System.Text.Json.JsonValueKind.Object) continue;
                    var rawId = item.TryGetProperty("id", out var idProp) ? idProp.GetString()?.Trim() : null;
                    if (string.IsNullOrEmpty(rawId))
                        rawId = item.TryGetProperty("name", out var nProp) ? nProp.GetString()?.Trim() : null;
                    if (string.IsNullOrEmpty(rawId)) continue;

                    var cleaned = isGemini ? rawId.Replace("models/", "") : rawId;
                    if (!string.IsNullOrEmpty(cleaned))
                        results.Add(cleaned);
                }
                return results.Distinct().ToList();
            }
        }

        return Array.Empty<string>();
    }
}

public class AiGrounding
{
    public static IReadOnlyList<DraftStudyTask> KeepGrounded(
        IReadOnlyList<DraftStudyTask> aiTasks,
        string studentPlan,
        IReadOnlyList<SubjectPlan> subjectPlans,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters)
    {
        var planLower = studentPlan.ToLowerInvariant();
        var subjectNames = subjectPlans
            .Select(sp => subjects.FirstOrDefault(s => s.Id == sp.SubjectId)?.Name.ToLowerInvariant())
            .Where(n => !string.IsNullOrEmpty(n))
            .ToHashSet();

        var chapterNames = subjectPlans
            .SelectMany(sp => sp.ChapterIds)
            .Select(chId => chapters.FirstOrDefault(c => c.Id == chId)?.Name.ToLowerInvariant())
            .Where(n => !string.IsNullOrEmpty(n))
            .ToHashSet();

        return aiTasks.Where(task =>
        {
            var titleLower = task.Title.ToLowerInvariant();

            // Check if task title relates to student's plan
            var hasPlanOverlap = subjectNames.Any(sn => titleLower.Contains(sn)) ||
                                 chapterNames.Any(cn => titleLower.Contains(cn)) ||
                                 planLower.Contains(titleLower) ||
                                 titleLower.Split(' ').Any(w => w.Length > 3 && planLower.Contains(w));

            // Check subject/chapter alignment
            var subjectMatch = !task.SubjectId.HasValue ||
                               subjectPlans.Any(sp => sp.SubjectId == task.SubjectId.Value);

            var chapterMatch = !task.ChapterId.HasValue ||
                               subjectPlans.SelectMany(sp => sp.ChapterIds).Contains(task.ChapterId.Value);

            return hasPlanOverlap && subjectMatch && chapterMatch;
        }).ToList();
    }

    public static bool NumbersMatchFacts(string summary, string factsPrompt)
    {
        // Extract numbers from both texts and compare
        var summaryNumbers = System.Text.RegularExpressions.Regex.Matches(summary, @"\d+")
            .Select(m => int.Parse(m.Value))
            .Where(n => n > 0 && n < 10000)
            .ToHashSet();

        var factNumbers = System.Text.RegularExpressions.Regex.Matches(factsPrompt, @"\d+")
            .Select(m => int.Parse(m.Value))
            .Where(n => n > 0 && n < 10000)
            .ToHashSet();

        if (summaryNumbers.Count == 0) return true;
        if (factNumbers.Count == 0) return true;

        // At least 50% of summary numbers should appear in facts
        var matching = summaryNumbers.Count(n => factNumbers.Contains(n));
        return (double)matching / summaryNumbers.Count >= 0.5;
    }
}