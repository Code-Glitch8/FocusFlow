namespace FocusFlow.Core.Domain.Services;

using FocusFlow.Core.Domain.Models;

public static class EarnedBreakCalculator
{
    public static (bool HasBreak, int BreakMinutes, bool IsLongBreak) CheckBreakEligibility(
        int completedTasksSinceLastBreak,
        BreakConfig config)
    {
        if (config.EnableLongBreak && completedTasksSinceLastBreak >= config.TasksForLongBreak)
        {
            return (true, config.LongBreakMinutes, true);
        }

        if (completedTasksSinceLastBreak >= config.TasksForShortBreak)
        {
            return (true, config.ShortBreakMinutes, false);
        }

        return (false, 0, false);
    }

    public static int GetTasksUntilNextBreak(int completedTasksSinceLastBreak, BreakConfig config)
    {
        if (config.EnableLongBreak && completedTasksSinceLastBreak < config.TasksForLongBreak)
        {
            return config.TasksForLongBreak - completedTasksSinceLastBreak;
        }

        if (completedTasksSinceLastBreak < config.TasksForShortBreak)
        {
            return config.TasksForShortBreak - completedTasksSinceLastBreak;
        }

        return config.EnableLongBreak ? config.TasksForLongBreak : config.TasksForShortBreak;
    }

    public static BreakConfig GetDefaultConfig() => new BreakConfig();
}