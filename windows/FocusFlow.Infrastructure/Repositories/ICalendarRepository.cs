namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

public interface ICalendarEventRepository
{
    Task<IReadOnlyList<CalendarEventEntity>> GetAllAsync();
    Task<IReadOnlyList<CalendarEventEntity>> GetByDateRangeAsync(DateTimeOffset start, DateTimeOffset end);
    Task<CalendarEventEntity?> GetByIdAsync(string id);
    Task<CalendarEventEntity> AddAsync(CalendarEventEntity entity);
    Task UpdateAsync(CalendarEventEntity entity);
    Task DeleteAsync(string id);
}

public interface IRecurringClassRepository
{
    Task<IReadOnlyList<RecurringClassEntity>> GetAllAsync();
    Task<RecurringClassEntity?> GetByIdAsync(string id);
    Task<RecurringClassEntity> AddAsync(RecurringClassEntity entity);
    Task UpdateAsync(RecurringClassEntity entity);
    Task DeleteAsync(string id);
}

public interface IDashboardWidgetRepository
{
    Task<IReadOnlyList<DashboardWidgetEntity>> GetAllAsync();
    Task<DashboardWidgetEntity?> GetByIdAsync(string id);
    Task<DashboardWidgetEntity> AddAsync(DashboardWidgetEntity entity);
    Task UpdateAsync(DashboardWidgetEntity entity);
    Task DeleteAsync(string id);
    Task ReorderAsync(IReadOnlyList<(string Id, int Order)> items);
}

public interface IStudyGoalRepository
{
    Task<IReadOnlyList<StudyGoalEntity>> GetAllAsync();
    Task<IReadOnlyList<StudyGoalEntity>> GetActiveAsync();
    Task<StudyGoalEntity?> GetByIdAsync(string id);
    Task<StudyGoalEntity> AddAsync(StudyGoalEntity entity);
    Task UpdateAsync(StudyGoalEntity entity);
    Task DeleteAsync(string id);
}

public interface ISessionSummaryRepository
{
    Task<SessionSummaryEntity?> GetBySessionIdAsync(string sessionId);
    Task<SessionSummaryEntity> AddAsync(SessionSummaryEntity entity);
}

public interface IAiProviderProfileRepository
{
    Task<IReadOnlyList<AiProviderProfileEntity>> GetAllAsync();
    Task<AiProviderProfileEntity?> GetActiveAsync();
    Task<AiProviderProfileEntity?> GetByIdAsync(string id);
    Task<AiProviderProfileEntity> AddAsync(AiProviderProfileEntity entity);
    Task UpdateAsync(AiProviderProfileEntity entity);
    Task DeleteAsync(string id);
    Task SetActiveAsync(string id);
}

public interface IStudyQuoteRepository
{
    Task<IReadOnlyList<StudyQuoteEntity>> GetAllAsync();
    Task<IReadOnlyList<StudyQuoteEntity>> GetByCategoryAsync(string category);
    Task<StudyQuoteEntity> GetRandomAsync();
}

public interface IWebsiteCatalogRepository
{
    Task<IReadOnlyList<WebsiteCatalogEntity>> GetAllAsync();
    Task<IReadOnlyList<WebsiteCatalogEntity>> GetByCategoryAsync(string category);
    Task<WebsiteCatalogEntity?> GetByDomainAsync(string domain);
}