namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

public interface ISessionRepository
{
    Task<IReadOnlyList<FocusSessionEntity>> GetAllAsync();
    Task<IReadOnlyList<FocusSessionEntity>> GetByDateRangeAsync(DateTimeOffset start, DateTimeOffset end);
    Task<IReadOnlyList<FocusSessionEntity>> GetSessionsAsync(DateTime start, DateTime end);
    Task<FocusSessionEntity?> GetByIdAsync(string id);
    Task<FocusSessionEntity?> GetActiveSessionAsync();
    Task<FocusSessionEntity> AddAsync(FocusSessionEntity session);
    Task UpdateAsync(FocusSessionEntity session);
    Task DeleteAsync(string id);
    Task<IReadOnlyList<FocusSessionEntity>> GetCompletedSessionsAsync();
    Task<IReadOnlyList<FocusSessionEntity>> GetUpcomingSessionsAsync(int count);
    Task<IReadOnlyList<FocusSessionEntity>> GetSessionsBySubjectAsync(long subjectId, DateTimeOffset start, DateTimeOffset end);
}