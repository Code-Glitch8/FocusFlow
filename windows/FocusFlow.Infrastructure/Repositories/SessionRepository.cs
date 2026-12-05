namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public class SessionRepository : ISessionRepository
{
    private readonly FocusFlowDbContext _context;

    public SessionRepository(FocusFlowDbContext context)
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
            .Where(s => s.StartedAt < endMs && (s.EndedAt == null || s.EndedAt > startMs))
            .OrderBy(s => s.StartedAt)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<FocusSessionEntity>> GetSessionsAsync(DateTime start, DateTime end)
    {
        var startMs = new DateTimeOffset(start).ToUnixTimeMilliseconds();
        var endMs = new DateTimeOffset(end).ToUnixTimeMilliseconds();
        return await _context.FocusSessions
            .Where(s => s.StartedAt < endMs && (s.EndedAt == null || s.EndedAt > startMs))
            .OrderBy(s => s.StartedAt)
            .ToListAsync();
    }

    public async Task<FocusSessionEntity?> GetByIdAsync(string id)
    {
        return await _context.FocusSessions.FindAsync(id);
    }

    public async Task<FocusSessionEntity?> GetActiveSessionAsync()
    {
        return await _context.FocusSessions
            .Where(s => s.Status == SessionStatus.Active ||
                        s.Status == SessionStatus.OnBreak ||
                        s.Status == SessionStatus.Paused)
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
        var entity = await _context.FocusSessions.FindAsync(id);
        if (entity != null)
        {
            _context.FocusSessions.Remove(entity);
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

    public async Task<IReadOnlyList<FocusSessionEntity>> GetUpcomingSessionsAsync(int count)
    {
        return await _context.FocusSessions
            .Where(s => s.Status != SessionStatus.Completed && s.Status != SessionStatus.Active)
            .OrderBy(s => s.StartedAt)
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
}