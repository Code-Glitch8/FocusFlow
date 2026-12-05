namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using System.Collections.Generic;
using System.Threading.Tasks;
using TaskStatus = FocusFlow.Core.Domain.Models.TaskStatus;

public interface ISubjectRepository
{
    Task<IReadOnlyList<SubjectEntity>> GetAllAsync();
    Task<SubjectEntity?> GetByIdAsync(long id);
    Task<SubjectEntity> AddAsync(SubjectEntity subject);
    Task UpdateAsync(SubjectEntity subject);
    Task DeleteAsync(long id);
    Task<IReadOnlyList<SubjectEntity>> GetBuiltInAsync();
    Task<SubjectEntity?> CreateAsync(SubjectEntity subject);
    Task<SubjectEntity?> UpdateAsync(long id, SubjectEntity subject);
    Task<IReadOnlyList<SubjectEntity>> GetActiveAsync();
}

public interface IChapterRepository
{
    Task<IReadOnlyList<ChapterEntity>> GetAllAsync();
    Task<IReadOnlyList<ChapterEntity>> GetBySubjectIdAsync(long subjectId);
    Task<ChapterEntity?> GetByIdAsync(long id);
    Task<ChapterEntity> AddAsync(ChapterEntity chapter);
    Task UpdateAsync(ChapterEntity chapter);
    Task DeleteAsync(long id);
    Task<IReadOnlyList<ChapterEntity>> GetBuiltInAsync();
}

public interface IFocusSessionRepository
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
    Task<IReadOnlyList<FocusSessionEntity>> GetRecentSessionsAsync(long? subjectId, int count);
    Task<IReadOnlyList<FocusSessionEntity>> GetSessionsBySubjectAsync(long subjectId, DateTimeOffset start, DateTimeOffset end);
    Task<IReadOnlyList<FocusSessionEntity>> GetUpcomingSessionsAsync(int count);
}

public interface ISessionChapterRepository
{
    Task<IReadOnlyList<SessionChapterEntity>> GetBySessionIdAsync(string sessionId);
    Task AddRangeAsync(IEnumerable<SessionChapterEntity> entities);
    Task DeleteBySessionIdAsync(string sessionId);
}

public interface ISessionTaskRepository
{
    Task<IReadOnlyList<SessionTaskEntity>> GetBySessionIdAsync(string sessionId);
    Task AddRangeAsync(IEnumerable<SessionTaskEntity> entities);
    Task UpdateAsync(SessionTaskEntity entity);
    Task DeleteBySessionIdAsync(string sessionId);
}

public interface IStudyTaskRepository
{
    Task<IReadOnlyList<StudyTaskEntity>> GetAllAsync();
    Task<IReadOnlyList<StudyTaskEntity>> GetByStatusAsync(TaskStatus status);
    Task<IReadOnlyList<StudyTaskEntity>> GetBySubjectIdAsync(long subjectId);
    Task<IReadOnlyList<StudyTaskEntity>> GetByChapterIdAsync(long chapterId);
    Task<StudyTaskEntity?> GetByIdAsync(string id);
    Task<StudyTaskEntity> AddAsync(StudyTaskEntity task);
    Task UpdateAsync(StudyTaskEntity task);
    Task DeleteAsync(string id);
    Task<int> GetNextOrderAsync();
}

public interface ISubtaskRepository
{
    Task<IReadOnlyList<SubtaskEntity>> GetByParentTaskIdAsync(string parentTaskId);
    Task AddRangeAsync(IEnumerable<SubtaskEntity> entities);
    Task UpdateAsync(SubtaskEntity entity);
    Task DeleteByParentTaskIdAsync(string parentTaskId);
}