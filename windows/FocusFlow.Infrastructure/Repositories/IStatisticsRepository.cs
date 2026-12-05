namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

public interface IStatisticsRepository
{
    Task<StudyStatistics> GetStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<SubjectStatistics> GetSubjectStatisticsAsync(Guid subjectId, DateTime startDate, DateTime endDate);
    Task<List<SubjectStatistics>> GetAllSubjectStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<DailyStatistics> GetDailyStatisticsAsync(DateTime date);
    Task<List<DailyStatistics>> GetDailyStatisticsAsync(DateTime startDate, DateTime endDate);
    Task<WeeklyStatistics> GetWeeklyStatisticsAsync(DateTime weekStart);
    Task<MonthlyStatistics> GetMonthlyStatisticsAsync(int year, int month);
    Task<int> GetCurrentStreakAsync();
    Task<int> GetLongestStreakAsync();
    Task<AverageSessionStats> GetAverageSessionStatsAsync(Guid? subjectId);
    Task<List<FocusSessionEntity>> GetTopSessionsAsync(int count, Guid? subjectId = null);
    Task<TimeDistributionStats> GetTimeDistributionAsync(DateTime startDate, DateTime endDate);
    Task<Dictionary<DateTime, int>> GetDailyFocusMinutesAsync(DateTime startDate, DateTime endDate);
}