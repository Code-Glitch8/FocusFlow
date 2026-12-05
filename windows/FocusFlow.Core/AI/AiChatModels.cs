namespace FocusFlow.Core.AI;

public class AiMessage
{
    public string Role { get; set; } = "";
    public string Content { get; set; } = "";
}

public class AiChatRequest
{
    public List<AiMessage> Messages { get; set; } = new();
    public double Temperature { get; set; }
    public int MaxTokens { get; set; }
    public string? Provider { get; set; }
    public string? RoutingMode { get; set; }
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public string? Model { get; set; }
    public bool Stream { get; set; }
}

public class AiChatResponse
{
    public string Content { get; set; } = "";
    public bool IsComplete { get; set; }
    public int TokensUsed { get; set; }
}

public class AiExtractResult
{
    public IReadOnlyList<FocusFlow.Core.Domain.Models.DraftStudyTask> Tasks { get; set; } = Array.Empty<FocusFlow.Core.Domain.Models.DraftStudyTask>();
    public string ProviderUsed { get; set; } = "";
    public string? Warning { get; set; }
}

public class DailyTodoExtractResult
{
    public IReadOnlyList<FocusFlow.Core.Domain.Models.DailyTodoDraft> Tasks { get; set; } = Array.Empty<FocusFlow.Core.Domain.Models.DailyTodoDraft>();
    public string ProviderUsed { get; set; } = "";
    public string? Warning { get; set; }
}

public class AiSummaryResult
{
    public string Summary { get; set; } = "";
    public string ProviderUsed { get; set; } = "";
    public string? Warning { get; set; }
}