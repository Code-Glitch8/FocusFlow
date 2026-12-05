namespace FocusFlow.Core.Domain.Services;

using FocusFlow.Core.Domain.Models;
using System.Text.RegularExpressions;

public static class StudyPlanParser
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> SubjectKeywords = new Dictionary<string, IReadOnlyList<string>>
    {
        ["mathematics"] = new[] { "math", "maths", "mathematics", "algebra", "calculus", "geometry", "trigonometr", "probability", "binomial", "quadratic", "inequalit", "conic", "permutation", "sequence", "limit" },
        ["physics"] = new[] { "physics", "kinematics", "gravitation", "optics", "mechanics", "rotational", "waves", "oscillation", "kinetic", "fluid", "motion", "newton", "work, energy" },
        ["chemistry"] = new[] { "chemistry", "chem", "organic", "inorganic", "equilibrium", "redox", "hydrocarbon", "mole", "atom", "periodic", "bonding", "enthalpy" },
        ["biology"] = new[] { "biology", "bio", "cell", "genetics", "anatomy", "botany", "zoology", "photosynthesis", "respiration", "enzyme" },
        ["computer science"] = new[] { "coding", "code", "programming", "python", "kotlin", "java", "algorithm", "sql" },
        ["english"] = new[] { "english", "essay", "grammar", "comprehension", "literature", "poem" },
        ["history"] = new[] { "history", "civilization", "revolution", "empire", "constitution" }
    };

    private static readonly Regex HoursRegex = new(@"(\d+(?:\.\d+)?)\s*(?:hours?|hrs?|hr)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MinsRegex = new(@"(\d+)\s*(?:minutes?|mins?|min)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex QuestionsRegex = new(@"(\d+)\s*(?:(?!hours?|hrs?|hr|minutes?|mins?|min|days?|weeks?|months?|pages?|pgs?)[a-z]+\s+)?(?:questions?|qs?|problems?|mcqs?|numericals?|sums?|exercises?|pyqs?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PagesRegex = new(@"(\d+)\s*(?:pages?|pgs?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SplitRegex = new(@"\s*(?:\n+|;|(?<=.)\.\s+|\band\s+(?=(?:i\s+am|i'm|also|then|do(?:ing)?|solv(?:e|ing)|revis(?:e|ing)|review(?:ing)?|read(?:ing)?|practic(?:e|ing)|study(?:ing)?|finish(?:ing)?|complet(?:e|ing)|work(?:ing)?|pack|buy|call|email|clean|write|prepare|watch|check|make)\b)|\bthen\s+)\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DailyCommaSplitRegex = new(@"\s*,\s*(?=[a-zA-Z0-9])", RegexOptions.Compiled);
    private static readonly Regex CleanPrefixRegex = new(@"^(?:i\s+am\s+|i'm\s+|i\s+need\s+to\s+|need\s+to\s+|want\s+to\s+|going\s+to\s+|also\s+|then\s+|and\s+)+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<DraftStudyTask> ParseLocal(
        string rawPlan,
        IReadOnlyList<SubjectPlan> subjectPlans,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        TaskOrigin origin = TaskOrigin.AI_TEXT)
    {
        var trimmed = rawPlan.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return Array.Empty<DraftStudyTask>();

        var clauses = SplitRegex.Split(trimmed)
            .Select(c => c.Trim().TrimEnd('.', ',', ';'))
            .Where(c => c.Length >= 3)
            .ToList();

        if (clauses.Count == 0)
            clauses.Add(trimmed);

        var seenKeys = new HashSet<string>();
        var results = new List<DraftStudyTask>();

        foreach (var clause in clauses)
        {
            var cleaned = CleanTitle(clause);
            if (cleaned.Length < 3)
                continue;

            var matchedSubject = MatchSubject(clause, subjectPlans, subjects);
            var matchedChapter = MatchChapter(clause, matchedSubject?.Id, subjectPlans, chapters);
            var effectiveSubjectId = matchedChapter?.SubjectId ?? matchedSubject?.Id
                ?? subjectPlans.FirstOrDefault()?.SubjectId;

            var minutes = EstimateMinutes(clause);
            var dedupeKey = $"{matchedChapter?.Id ?? 0}|{cleaned.ToLowerInvariant()}";

            if (!seenKeys.Add(dedupeKey))
                continue;

            var subtasks = BuildSubtasksIfLong(cleaned, minutes);

            results.Add(new DraftStudyTask(
                Id: Guid.NewGuid().ToString(),
                Title: char.ToUpperInvariant(cleaned[0]) + cleaned[1..],
                EstimatedMinutes: minutes,
                SubjectId: effectiveSubjectId,
                ChapterId: matchedChapter?.Id,
                Subtasks: subtasks,
                Origin: origin,
                DedupeKey: dedupeKey
            ));
        }

        return results;
    }

    public static IReadOnlyList<DailyTodoDraft> ParseDailyTodos(
        string rawPlan,
        IReadOnlyList<SubjectEntity> subjects,
        IReadOnlyList<ChapterEntity> chapters,
        TaskOrigin origin = TaskOrigin.AI_VOICE)
    {
        var trimmed = rawPlan.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return Array.Empty<DailyTodoDraft>();

        var clauses = SplitRegex.Split(trimmed)
            .SelectMany(part =>
            {
                if (part.Contains(',') && !part.ToLowerInvariant().Contains("work, energy"))
                    return DailyCommaSplitRegex.Split(part);
                return new[] { part };
            })
            .Select(c => c.Trim().TrimEnd('.', ',', ';'))
            .Where(c => c.Length >= 2)
            .ToList();

        if (clauses.Count == 0)
            clauses.Add(trimmed);

        var seenKeys = new HashSet<string>();
        var results = new List<DailyTodoDraft>();

        foreach (var clause in clauses)
        {
            var cleaned = CleanTitle(clause);
            if (cleaned.Length < 2)
                continue;

            var matchedSubject = MatchSubject(clause, Array.Empty<SubjectPlan>(), subjects);
            var matchedChapter = MatchChapter(clause, matchedSubject?.Id, Array.Empty<SubjectPlan>(), chapters);
            var effectiveSubjectId = matchedChapter?.SubjectId ?? matchedSubject?.Id;

            var hasWorkloadEstimate = HasExplicitDuration(clause) ||
                QuestionsRegex.IsMatch(clause) ||
                PagesRegex.IsMatch(clause);

            var optionalMinutes = hasWorkloadEstimate ? EstimateMinutes(clause) : (int?)null;

            var dedupeKey = $"{matchedChapter?.Id ?? 0}|{cleaned.ToLowerInvariant()}";
            if (!seenKeys.Add(dedupeKey))
                continue;

            results.Add(new DailyTodoDraft(
                Id: Guid.NewGuid().ToString(),
                Title: char.ToUpperInvariant(cleaned[0]) + cleaned[1..],
                EstimatedMinutes: optionalMinutes,
                SubjectId: effectiveSubjectId,
                ChapterId: matchedChapter?.Id,
                Subtasks: Array.Empty<SubtaskDraft>(),
                Origin: origin
            ));
        }

        return results;
    }

    public static bool HasExplicitDuration(string text)
    {
        var lower = text.ToLowerInvariant();
        return lower.Contains("half an hour") ||
            lower.Contains("half hour") ||
            lower.Contains("thirty min") ||
            lower.Contains("twenty min") ||
            lower.Contains("forty five min") ||
            lower.Contains("one hour") ||
            lower.Contains("an hour") ||
            HoursRegex.IsMatch(lower) ||
            MinsRegex.IsMatch(lower);
    }

    public static int EstimateMinutes(string text)
    {
        var lower = text.ToLowerInvariant();
        int minutes = 30;

        if (lower.Contains("half an hour") || lower.Contains("half hour") || lower.Contains("thirty min") || lower.Contains("30 min") || lower.Contains("30m"))
            minutes = 30;
        else if (lower.Contains("twenty min") || lower.Contains("20 min"))
            minutes = 20;
        else if (lower.Contains("fifteen min") || lower.Contains("15 min"))
            minutes = 15;
        else if (lower.Contains("forty five min") || lower.Contains("45 min"))
            minutes = 45;
        else if (lower.Contains("one hour") || lower.Contains("an hour"))
            minutes = 60;
        else if (HoursRegex.IsMatch(lower))
        {
            var match = HoursRegex.Match(lower);
            var hrs = double.TryParse(match.Groups[1].Value, out var h) ? h : 1.0;
            minutes = (int)Math.Round(hrs * 60);
        }
        else if (MinsRegex.IsMatch(lower))
        {
            var match = MinsRegex.Match(lower);
            minutes = int.TryParse(match.Groups[1].Value, out var m) ? m : 30;
        }
        else if (QuestionsRegex.IsMatch(lower))
        {
            var match = QuestionsRegex.Match(lower);
            var count = int.TryParse(match.Groups[1].Value, out var c) ? c : 10;
            minutes = count * 2;
        }
        else if (PagesRegex.IsMatch(lower))
        {
            var match = PagesRegex.Match(lower);
            var pages = int.TryParse(match.Groups[1].Value, out var p) ? p : 8;
            minutes = pages * 3;
        }
        else if (new[] { "mock test", "exam", "full paper", "test paper", "sample paper" }.Any(lower.Contains))
            minutes = 60;
        else if (new[] { "revise", "revising", "revision", "review", "read", "notes", "summary", "flashcards" }.Any(lower.Contains))
            minutes = 20;
        else if (new[] { "math", "maths", "mathematics", "equation", "quadratic", "algebra", "calculus", "derivation", "physics", "numerical", "coding", "project", "problem set" }.Any(lower.Contains))
            minutes = 30;
        else if (new[] { "solve", "solving", "practice", "practicing", "homework", "assignment", "worksheet", "doing" }.Any(lower.Contains))
            minutes = 30;

        minutes = Math.Clamp(minutes, 10, 240);
        return ((minutes + 2) / 5) * 5;
    }

    private static string CleanTitle(string raw)
    {
        var current = raw.Trim();
        while (true)
        {
            var next = CleanPrefixRegex.Replace(current, "").Trim();
            if (next == current)
                break;
            current = next;
        }
        return current.Length > 120 ? current[..120] : current;
    }

    private static SubjectEntity? MatchSubject(
        string clause,
        IReadOnlyList<SubjectPlan> subjectPlans,
        IReadOnlyList<SubjectEntity> subjects)
    {
        var lower = clause.ToLowerInvariant();

        foreach (var plan in subjectPlans)
        {
            var subj = subjects.FirstOrDefault(s => s.Id == plan.SubjectId);
            if (subj != null && lower.Contains(subj.Name.ToLowerInvariant()))
                return subj;
        }

        foreach (var (canonName, keywords) in SubjectKeywords)
        {
            if (keywords.Any(k => lower.Contains(k)))
            {
                var exact = subjects.FirstOrDefault(s => s.Name.Equals(canonName, StringComparison.OrdinalIgnoreCase));
                if (exact != null)
                    return exact;
            }
        }

        return subjects.FirstOrDefault(s => lower.Contains(s.Name.ToLowerInvariant()));
    }

    private static ChapterEntity? MatchChapter(
        string clause,
        long? preferredSubjectId,
        IReadOnlyList<SubjectPlan> subjectPlans,
        IReadOnlyList<ChapterEntity> chapters)
    {
        var tokens = Tokenize(clause);
        if (tokens.Count == 0)
            return null;

        IEnumerable<ChapterEntity> candidateChapters;

        if (preferredSubjectId.HasValue)
        {
            candidateChapters = chapters.Where(c => c.SubjectId == preferredSubjectId.Value);
        }
        else if (subjectPlans.Count > 0)
        {
            var ids = subjectPlans.SelectMany(p => p.ChapterIds).ToHashSet();
            candidateChapters = ids.Count > 0
                ? chapters.Where(c => ids.Contains(c.Id))
                : chapters;
        }
        else
        {
            candidateChapters = chapters;
        }

        ChapterEntity? best = null;
        var bestScore = 0;

        foreach (var chapter in candidateChapters)
        {
            var chapterTokens = Tokenize(chapter.Name);
            if (chapterTokens.Count == 0)
                continue;

            var score = 0;
            foreach (var ct in chapterTokens)
            {
                var ctStem = ct.Length >= 5 ? ct[..5] : ct;
                if (tokens.Any(t =>
                    t == ct ||
                    (t.Length >= 4 && ct.Length >= 4 && t[..4] == ct[..4]) ||
                    (ctStem.Length >= 4 && t.StartsWith(ctStem))))
                {
                    score += ct.Length >= 6 ? 2 : 1;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = chapter;
            }
        }

        return bestScore > 0 ? best : null;
    }

    private static List<string> Tokenize(string text)
    {
        var stopWords = new HashSet<string> { "and", "the", "for", "with", "into", "from", "some", "basic", "principles", "chapter", "study", "revise", "solve" };
        return text.ToLowerInvariant()
            .Split(new[] { ' ', '\t', '\n', '\r', ',', '.', ';', ':', '-', '_', '(', ')', '[', ']', '{', '}' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 3 && !stopWords.Contains(t))
            .ToList();
    }

    private static IReadOnlyList<SubtaskDraft> BuildSubtasksIfLong(string title, int minutes)
    {
        if (minutes < 45)
            return Array.Empty<SubtaskDraft>();

        return new[]
        {
            new SubtaskDraft(Guid.NewGuid().ToString(), $"Review core concepts for {title}"),
            new SubtaskDraft(Guid.NewGuid().ToString(), "Complete practice problems & verify")
        };
    }
}