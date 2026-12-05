namespace FocusFlow.Core.Domain.Services;

public static class WindowsProcessPolicy
{
    private static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "registry", "smss", "csrss", "wininit", "winlogon", "services",
        "lsass", "lsm", "svchost", "spoolsv", "taskhost", "taskhostw", "dwm",
        "explorer", "taskmgr", "conhost", "fontdrvhost", "memory compression",
        "system idle process", "sihost", "ctfmon", "runtimebroker", "dllhost",
        "audiodg", "securityhealthservice", "securityhealthsystray", "wudfhost",
        "searchhost", "startmenuexperiencehost", "shellexperiencehost", "applicationframehost",
        "focusflow"
    };

    /// <summary>
    /// Matches only explicitly configured app identifiers. An empty selection never means
    /// "block everything"; protected Windows processes are never eligible for blocking.
    /// </summary>
    public static bool ShouldBlock(
        string processName,
        string? executablePath,
        IReadOnlyCollection<string>? blockedIdentifiers,
        IReadOnlyCollection<string>? allowedIdentifiers = null)
    {
        if (string.IsNullOrWhiteSpace(processName) || IsProtectedProcess(processName))
            return false;

        if (blockedIdentifiers == null || blockedIdentifiers.Count == 0)
            return false;

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Normalize(processName)
        };

        if (!string.IsNullOrWhiteSpace(executablePath))
            candidates.Add(Normalize(executablePath));

        if (allowedIdentifiers != null &&
            allowedIdentifiers.Any(rule => candidates.Contains(Normalize(rule))))
            return false;

        return blockedIdentifiers.Any(rule =>
            !string.IsNullOrWhiteSpace(rule) && candidates.Contains(Normalize(rule)));
    }

    public static bool IsProtectedProcess(string processName) =>
        ProtectedProcesses.Contains(Normalize(processName));

    private static string Normalize(string value)
    {
        var clean = value.Trim().Trim('"').Replace('\\', '/');
        var separator = clean.LastIndexOf('/');
        if (separator >= 0)
            clean = clean[(separator + 1)..];

        if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            clean = clean[..^4];

        return clean.Trim();
    }
}
