namespace FocusFlow.Infrastructure;

using FocusFlow.Core.AI;
using FocusFlow.Core.Domain.Services;
using FocusFlow.Infrastructure.Data;
using FocusFlow.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using System;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Database
        var dbPath = configuration.GetConnectionString("DefaultConnection")
            ?? "Data Source=focusflow.db";

        services.AddDbContext<FocusFlowDbContext>(options =>
        {
            options.UseSqlite(dbPath);
#if DEBUG
            options.EnableSensitiveDataLogging();
            options.EnableDetailedErrors();
#endif
        });

        // Ensure database is created
        services.AddScoped<IDbInitializer, DbInitializer>();

        // Repositories
        services.AddScoped<ISubjectRepository, SubjectRepository>();
        services.AddScoped<IChapterRepository, ChapterRepository>();
        services.AddScoped<IFocusSessionRepository, FocusSessionRepository>();
        services.AddScoped<ISessionChapterRepository, SessionChapterRepository>();
        services.AddScoped<ISessionTaskRepository, SessionTaskRepository>();
        services.AddScoped<IStudyTaskRepository, StudyTaskRepository>();
        services.AddScoped<ISubtaskRepository, SubtaskRepository>();

        // New adapter repositories for ViewModels
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<ITaskRepository, TaskRepository>();
        services.AddScoped<IStatisticsRepository, StatisticsRepository>();

        services.AddScoped<ICalendarEventRepository, CalendarEventRepository>();
        services.AddScoped<IRecurringClassRepository, RecurringClassRepository>();
        services.AddScoped<IDashboardWidgetRepository, DashboardWidgetRepository>();
        services.AddScoped<IStudyGoalRepository, StudyGoalRepository>();
        services.AddScoped<ISessionSummaryRepository, SessionSummaryRepository>();
        services.AddScoped<IAiProviderProfileRepository, AiProviderProfileRepository>();
        services.AddScoped<IWebsiteCatalogRepository, WebsiteCatalogRepository>();
        services.AddScoped<IStudyQuoteRepository, StudyQuoteRepository>();

        services.AddScoped<IBackupRecordRepository, BackupRecordRepository>();
        services.AddScoped<ISyncMetadataRepository, SyncMetadataRepository>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();

        // Blocking repositories (using Core Domain Models: BlockedApp, BlockedWebsite with Guid IDs)
        services.AddScoped<IBlockRuleRepository, BlockRuleRepository>();
        services.AddScoped<IBlockedAppRepository, BlockedAppRepository>();
        services.AddScoped<IBlockedWebsiteRepository, BlockedWebsiteRepository>();

        // Backup repository
        services.AddScoped<IBackupRepository, BackupRepository>();

        // HTTP Client for AI providers
        services.AddHttpClient<IStudyAiService, StudyAiService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(60);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FocusFlow/1.0");
        });

        // Core domain services are static classes - no DI registration needed
        return services;
    }
}

public interface IDbInitializer
{
    Task InitializeAsync();
}

public class DbInitializer : IDbInitializer
{
    private readonly FocusFlowDbContext _context;
    private readonly IServiceProvider _serviceProvider;

    public DbInitializer(FocusFlowDbContext context, IServiceProvider serviceProvider)
    {
        _context = context;
        _serviceProvider = serviceProvider;
    }

    public async Task InitializeAsync()
    {
        await _context.Database.EnsureCreatedAsync();

        // Apply any pending migrations (if using migrations)
        // await _context.Database.MigrateAsync();
    }
}