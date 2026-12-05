namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public class CalendarEventRepository : ICalendarEventRepository
{
    private readonly FocusFlowDbContext _context;

    public CalendarEventRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<CalendarEventEntity>> GetAllAsync()
    {
        return await _context.CalendarEvents
            .OrderBy(e => e.StartAt)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<CalendarEventEntity>> GetByDateRangeAsync(DateTimeOffset start, DateTimeOffset end)
    {
        return await _context.CalendarEvents
            .Where(e => e.StartAt < end && e.EndAt > start)
            .OrderBy(e => e.StartAt)
            .ToListAsync();
    }

    public async Task<CalendarEventEntity?> GetByIdAsync(string id)
    {
        return await _context.CalendarEvents.FindAsync(id);
    }

    public async Task<CalendarEventEntity> AddAsync(CalendarEventEntity entity)
    {
        _context.CalendarEvents.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task UpdateAsync(CalendarEventEntity entity)
    {
        _context.CalendarEvents.Update(entity);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        var entity = await _context.CalendarEvents.FindAsync(id);
        if (entity != null)
        {
            _context.CalendarEvents.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }
}

public class RecurringClassRepository : IRecurringClassRepository
{
    private readonly FocusFlowDbContext _context;

    public RecurringClassRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<RecurringClassEntity>> GetAllAsync()
    {
        return await _context.RecurringClasses
            .OrderBy(r => r.Type)
            .ToListAsync();
    }

    public async Task<RecurringClassEntity?> GetByIdAsync(string id)
    {
        return await _context.RecurringClasses.FindAsync(id);
    }

    public async Task<RecurringClassEntity> AddAsync(RecurringClassEntity entity)
    {
        _context.RecurringClasses.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task UpdateAsync(RecurringClassEntity entity)
    {
        _context.RecurringClasses.Update(entity);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        var entity = await _context.RecurringClasses.FindAsync(id);
        if (entity != null)
        {
            _context.RecurringClasses.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }
}

public class DashboardWidgetRepository : IDashboardWidgetRepository
{
    private readonly FocusFlowDbContext _context;

    public DashboardWidgetRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<DashboardWidgetEntity>> GetAllAsync()
    {
        return await _context.DashboardWidgets
            .OrderBy(w => w.Order)
            .ToListAsync();
    }

    public async Task<DashboardWidgetEntity?> GetByIdAsync(string id)
    {
        return await _context.DashboardWidgets.FindAsync(id);
    }

    public async Task<DashboardWidgetEntity> AddAsync(DashboardWidgetEntity entity)
    {
        _context.DashboardWidgets.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task UpdateAsync(DashboardWidgetEntity entity)
    {
        _context.DashboardWidgets.Update(entity);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        var entity = await _context.DashboardWidgets.FindAsync(id);
        if (entity != null)
        {
            _context.DashboardWidgets.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task ReorderAsync(IReadOnlyList<(string Id, int Order)> items)
    {
        foreach (var (id, order) in items)
        {
            var entity = await _context.DashboardWidgets.FindAsync(id);
            if (entity != null)
            {
                entity.Order = order;
            }
        }
        await _context.SaveChangesAsync();
    }
}

public class StudyGoalRepository : IStudyGoalRepository
{
    private readonly FocusFlowDbContext _context;

    public StudyGoalRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<StudyGoalEntity>> GetAllAsync()
    {
        return await _context.StudyGoals
            .OrderByDescending(g => g.StartDate)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<StudyGoalEntity>> GetActiveAsync()
    {
        return await _context.StudyGoals
            .Where(g => g.IsActive)
            .OrderBy(g => g.Period)
            .ThenBy(g => g.StartDate)
            .ToListAsync();
    }

    public async Task<StudyGoalEntity?> GetByIdAsync(string id)
    {
        return await _context.StudyGoals.FindAsync(id);
    }

    public async Task<StudyGoalEntity> AddAsync(StudyGoalEntity entity)
    {
        _context.StudyGoals.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task UpdateAsync(StudyGoalEntity entity)
    {
        _context.StudyGoals.Update(entity);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        var entity = await _context.StudyGoals.FindAsync(id);
        if (entity != null)
        {
            _context.StudyGoals.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }
}

public class SessionSummaryRepository : ISessionSummaryRepository
{
    private readonly FocusFlowDbContext _context;

    public SessionSummaryRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<SessionSummaryEntity?> GetBySessionIdAsync(string sessionId)
    {
        return await _context.SessionSummaries
            .FirstOrDefaultAsync(s => s.SessionId == sessionId);
    }

    public async Task<SessionSummaryEntity> AddAsync(SessionSummaryEntity entity)
    {
        _context.SessionSummaries.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }
}

public class AiProviderProfileRepository : IAiProviderProfileRepository
{
    private readonly FocusFlowDbContext _context;

    public AiProviderProfileRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<AiProviderProfileEntity>> GetAllAsync()
    {
        return await _context.AiProviderProfiles
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.Name)
            .ToListAsync();
    }

    public async Task<AiProviderProfileEntity?> GetActiveAsync()
    {
        return await _context.AiProviderProfiles
            .FirstOrDefaultAsync(p => p.IsActive);
    }

    public async Task<AiProviderProfileEntity?> GetByIdAsync(string id)
    {
        return await _context.AiProviderProfiles.FindAsync(id);
    }

    public async Task<AiProviderProfileEntity> AddAsync(AiProviderProfileEntity entity)
    {
        _context.AiProviderProfiles.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task UpdateAsync(AiProviderProfileEntity entity)
    {
        _context.AiProviderProfiles.Update(entity);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string id)
    {
        var entity = await _context.AiProviderProfiles.FindAsync(id);
        if (entity != null)
        {
            _context.AiProviderProfiles.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task SetActiveAsync(string id)
    {
        var all = await _context.AiProviderProfiles.ToListAsync();
        foreach (var p in all)
        {
            p.IsActive = p.Id == id;
        }
        await _context.SaveChangesAsync();
    }
}

public class StudyQuoteRepository : IStudyQuoteRepository
{
    private readonly FocusFlowDbContext _context;

    public StudyQuoteRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<StudyQuoteEntity>> GetAllAsync()
    {
        return await _context.StudyQuotes
            .OrderBy(q => q.Category)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<StudyQuoteEntity>> GetByCategoryAsync(string category)
    {
        return await _context.StudyQuotes
            .Where(q => q.Category == category)
            .ToListAsync();
    }

    public async Task<StudyQuoteEntity> GetRandomAsync()
    {
        var count = await _context.StudyQuotes.CountAsync();
        if (count == 0)
            return new StudyQuoteEntity { Id = "default", Text = "Stay focused, stay brilliant!", Category = "Default" };

        var skip = Random.Shared.Next(count);
        return await _context.StudyQuotes
            .Skip(skip)
            .FirstAsync();
    }
}

public class WebsiteCatalogRepository : IWebsiteCatalogRepository
{
    private readonly FocusFlowDbContext _context;

    public WebsiteCatalogRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<WebsiteCatalogEntity>> GetAllAsync()
    {
        return await _context.WebsiteCatalog
            .OrderBy(w => w.Category)
            .ThenBy(w => w.Label)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<WebsiteCatalogEntity>> GetByCategoryAsync(string category)
    {
        return await _context.WebsiteCatalog
            .Where(w => w.Category == category)
            .OrderBy(w => w.Label)
            .ToListAsync();
    }

    public async Task<WebsiteCatalogEntity?> GetByDomainAsync(string domain)
    {
        return await _context.WebsiteCatalog
            .FirstOrDefaultAsync(w => w.Domain == domain);
    }
}