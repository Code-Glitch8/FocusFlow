namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TaskStatus = FocusFlow.Core.Domain.Models.TaskStatus;

public class SubjectRepository : ISubjectRepository
{
    private readonly FocusFlowDbContext _context;

    public SubjectRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<SubjectEntity>> GetAllAsync()
    {
        return await _context.Subjects
            .OrderBy(s => s.Order)
            .ToListAsync();
    }

    public async Task<SubjectEntity?> GetByIdAsync(long id)
    {
        return await _context.Subjects
            .Include(s => s.Chapters)
            .FirstOrDefaultAsync(s => s.Id == id);
    }

    public async Task<SubjectEntity> AddAsync(SubjectEntity subject)
    {
        _context.Subjects.Add(subject);
        await _context.SaveChangesAsync();
        return subject;
    }

    public async Task UpdateAsync(SubjectEntity subject)
    {
        _context.Subjects.Update(subject);
        await _context.SaveChangesAsync();
    }

    public async Task<SubjectEntity?> UpdateAsync(long id, SubjectEntity subject)
    {
        var existing = await _context.Subjects.FindAsync(id);
        if (existing != null)
        {
            existing.Name = subject.Name;
            existing.Description = subject.Description;
            existing.IsBuiltIn = subject.IsBuiltIn;
            existing.Order = subject.Order;
            await _context.SaveChangesAsync();
            return existing;
        }
        return null;
    }

    public async Task DeleteAsync(long id)
    {
        var subject = await _context.Subjects.FindAsync(id);
        if (subject != null)
        {
            _context.Subjects.Remove(subject);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<SubjectEntity>> GetBuiltInAsync()
    {
        return await _context.Subjects
            .Where(s => s.IsBuiltIn)
            .OrderBy(s => s.Order)
            .ToListAsync();
    }

    public async Task<SubjectEntity?> CreateAsync(SubjectEntity subject)
    {
        _context.Subjects.Add(subject);
        await _context.SaveChangesAsync();
        return subject;
    }

    public async Task<IReadOnlyList<SubjectEntity>> GetActiveAsync()
    {
        return await _context.Subjects
            .Where(s => !s.IsBuiltIn)
            .OrderBy(s => s.Order)
            .ToListAsync();
    }
}

public class ChapterRepository : IChapterRepository
{
    private readonly FocusFlowDbContext _context;

    public ChapterRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<ChapterEntity>> GetAllAsync()
    {
        return await _context.Chapters
            .OrderBy(c => c.SubjectId)
            .ThenBy(c => c.Order)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<ChapterEntity>> GetBySubjectIdAsync(long subjectId)
    {
        return await _context.Chapters
            .Where(c => c.SubjectId == subjectId)
            .OrderBy(c => c.Order)
            .ToListAsync();
    }

    public async Task<ChapterEntity?> GetByIdAsync(long id)
    {
        return await _context.Chapters
            .Include(c => c.Subject)
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public async Task<ChapterEntity> AddAsync(ChapterEntity chapter)
    {
        _context.Chapters.Add(chapter);
        await _context.SaveChangesAsync();
        return chapter;
    }

    public async Task UpdateAsync(ChapterEntity chapter)
    {
        _context.Chapters.Update(chapter);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(long id)
    {
        var chapter = await _context.Chapters.FindAsync(id);
        if (chapter != null)
        {
            _context.Chapters.Remove(chapter);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<ChapterEntity>> GetBuiltInAsync()
    {
        return await _context.Chapters
            .Where(c => c.IsBuiltIn)
            .OrderBy(c => c.SubjectId)
            .ThenBy(c => c.Order)
            .ToListAsync();
    }
}

public class FocusSessionRepository : IFocusSessionRepository
{
    private readonly FocusFlowDbContext _context;

    public FocusSessionRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<FocusSessionEntity>> GetAllAsync()
    {
        return await _context.FocusSessions
            .OrderByDescending(s => s.StartedAt)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<FocusSessionEntity>> GetByDateRangeAsync(DateTimeOffset start, DateTimeOffset end)
    {
        var startMs = start.ToUnixTimeMilliseconds();
        var endMs = end.ToUnixTimeMilliseconds();

        return await _context.FocusSessions
            .Where(s => s.StartedAt >= startMs && s.StartedAt < endMs)
            .OrderByDescending(s => s.StartedAt)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<FocusSessionEntity>> GetSessionsAsync(DateTime start, DateTime end)
    {
        var startMs = new DateTimeOffset(start).ToUnixTimeMilliseconds();
        var endMs = new DateTimeOffset(end).ToUnixTimeMilliseconds();

        return await _context.FocusSessions
            .Where(s => s.StartedAt >= startMs && s.StartedAt < endMs)
            .OrderByDescending(s => s.StartedAt)
            .ToListAsync();
    }

    public async Task<FocusSessionEntity?> GetByIdAsync(string id)
    {
        return await _context.FocusSessions
            .Include(s => s.SessionChapters)
            .Include(s => s.SessionTasks)
            .FirstOrDefaultAsync(s => s.Id == id);
    }

    public async Task<FocusSessionEntity?> GetActiveSessionAsync()
    {
        return await _context.FocusSessions
            .Where(s => s.Status == SessionStatus.Active || s.Status == SessionStatus.Paused)
            .OrderByDescending(s => s.StartedAt)
            .FirstOrDefaultAsync();
    }

    public async Task<FocusSessionEntity> AddAsync(FocusSessionEntity session)
    {
        _context.FocusSessions.Add(session);
        await _context.SaveChangesAsync();
        return session;
    }

    public async Task UpdateAsync(FocusSessionEntity session)
    {
        _context.FocusSessions.Update(session);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        var session = await _context.FocusSessions.FindAsync(id);
        if (session != null)
        {
            _context.FocusSessions.Remove(session);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<FocusSessionEntity>> GetCompletedSessionsAsync()
    {
        return await _context.FocusSessions
            .Where(s => s.Status == SessionStatus.Completed)
            .OrderByDescending(s => s.StartedAt)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<FocusSessionEntity>> GetRecentSessionsAsync(long? subjectId, int count)
    {
        var query = _context.FocusSessions.AsQueryable();

        if (subjectId.HasValue)
        {
            query = query.Where(s => s.SubjectId == subjectId);
        }

        return await query
            .OrderByDescending(s => s.StartedAt)
            .Take(count)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<FocusSessionEntity>> GetSessionsBySubjectAsync(long subjectId, DateTimeOffset start, DateTimeOffset end)
    {
        var startMs = start.ToUnixTimeMilliseconds();
        var endMs = end.ToUnixTimeMilliseconds();

        return await _context.FocusSessions
            .Where(s => s.SubjectId == subjectId && s.StartedAt >= startMs && s.StartedAt < endMs)
            .OrderBy(s => s.StartedAt)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<FocusSessionEntity>> GetUpcomingSessionsAsync(int count)
    {
        return await _context.FocusSessions
            .Where(s => s.Status != SessionStatus.Completed && s.Status != SessionStatus.Active)
            .OrderBy(s => s.StartedAt)
            .Take(count)
            .ToListAsync();
    }
}

public class SessionChapterRepository : ISessionChapterRepository
{
    private readonly FocusFlowDbContext _context;

    public SessionChapterRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<SessionChapterEntity>> GetBySessionIdAsync(string sessionId)
    {
        return await _context.SessionChapters
            .Where(sc => sc.SessionId == sessionId)
            .ToListAsync();
    }

    public async Task AddRangeAsync(IEnumerable<SessionChapterEntity> entities)
    {
        await _context.SessionChapters.AddRangeAsync(entities);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteBySessionIdAsync(string sessionId)
    {
        var entities = await _context.SessionChapters
            .Where(sc => sc.SessionId == sessionId)
            .ToListAsync();

        if (entities.Count > 0)
        {
            _context.SessionChapters.RemoveRange(entities);
            await _context.SaveChangesAsync();
        }
    }
}

public class SessionTaskRepository : ISessionTaskRepository
{
    private readonly FocusFlowDbContext _context;

    public SessionTaskRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<SessionTaskEntity>> GetBySessionIdAsync(string sessionId)
    {
        return await _context.SessionTasks
            .Where(st => st.SessionId == sessionId)
            .ToListAsync();
    }

    public async Task AddRangeAsync(IEnumerable<SessionTaskEntity> entities)
    {
        await _context.SessionTasks.AddRangeAsync(entities);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(SessionTaskEntity entity)
    {
        _context.SessionTasks.Update(entity);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteBySessionIdAsync(string sessionId)
    {
        var entities = await _context.SessionTasks
            .Where(st => st.SessionId == sessionId)
            .ToListAsync();

        if (entities.Count > 0)
        {
            _context.SessionTasks.RemoveRange(entities);
            await _context.SaveChangesAsync();
        }
    }
}

public class StudyTaskRepository : IStudyTaskRepository
{
    private readonly FocusFlowDbContext _context;

    public StudyTaskRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<StudyTaskEntity>> GetAllAsync()
    {
        return await _context.StudyTasks
            .Include(t => t.Subtasks)
            .OrderBy(t => t.Order)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<StudyTaskEntity>> GetByStatusAsync(TaskStatus status)
    {
        return await _context.StudyTasks
            .Include(t => t.Subtasks)
            .Where(t => t.Status == status)
            .OrderBy(t => t.Order)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<StudyTaskEntity>> GetBySubjectIdAsync(long subjectId)
    {
        return await _context.StudyTasks
            .Include(t => t.Subtasks)
            .Where(t => t.SubjectId == subjectId)
            .OrderBy(t => t.Order)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<StudyTaskEntity>> GetByChapterIdAsync(long chapterId)
    {
        return await _context.StudyTasks
            .Include(t => t.Subtasks)
            .Where(t => t.ChapterId == chapterId)
            .OrderBy(t => t.Order)
            .ToListAsync();
    }

    public async Task<StudyTaskEntity?> GetByIdAsync(string id)
    {
        return await _context.StudyTasks
            .Include(t => t.Subtasks)
            .FirstOrDefaultAsync(t => t.Id == id);
    }

    public async Task<StudyTaskEntity> AddAsync(StudyTaskEntity task)
    {
        _context.StudyTasks.Add(task);
        await _context.SaveChangesAsync();
        return task;
    }

    public async Task UpdateAsync(StudyTaskEntity task)
    {
        _context.StudyTasks.Update(task);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        var task = await _context.StudyTasks.FindAsync(id);
        if (task != null)
        {
            _context.StudyTasks.Remove(task);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<int> GetNextOrderAsync()
    {
        var maxOrder = await _context.StudyTasks.MaxAsync(t => (int?)t.Order) ?? 0;
        return maxOrder + 1;
    }
}

public class SubtaskRepository : ISubtaskRepository
{
    private readonly FocusFlowDbContext _context;

    public SubtaskRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<SubtaskEntity>> GetByParentTaskIdAsync(string parentTaskId)
    {
        return await _context.Subtasks
            .Where(s => s.ParentTaskId == parentTaskId)
            .OrderBy(s => s.Order)
            .ToListAsync();
    }

    public async Task AddRangeAsync(IEnumerable<SubtaskEntity> entities)
    {
        await _context.Subtasks.AddRangeAsync(entities);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(SubtaskEntity entity)
    {
        _context.Subtasks.Update(entity);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteByParentTaskIdAsync(string parentTaskId)
    {
        var entities = await _context.Subtasks
            .Where(s => s.ParentTaskId == parentTaskId)
            .ToListAsync();

        if (entities.Count > 0)
        {
            _context.Subtasks.RemoveRange(entities);
            await _context.SaveChangesAsync();
        }
    }
}