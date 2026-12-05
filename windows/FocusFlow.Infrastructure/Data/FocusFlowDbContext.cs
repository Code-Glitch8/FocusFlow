namespace FocusFlow.Infrastructure.Data;

using FocusFlow.Core.Domain.Models;
using Microsoft.EntityFrameworkCore;

public class FocusFlowDbContext : DbContext
{
    public DbSet<SubjectEntity> Subjects => Set<SubjectEntity>();
    public DbSet<ChapterEntity> Chapters => Set<ChapterEntity>();
    public DbSet<FocusSessionEntity> FocusSessions => Set<FocusSessionEntity>();
    public DbSet<SessionChapterEntity> SessionChapters => Set<SessionChapterEntity>();
    public DbSet<SessionTaskEntity> SessionTasks => Set<SessionTaskEntity>();
    public DbSet<StudyTaskEntity> StudyTasks => Set<StudyTaskEntity>();
    public DbSet<SubtaskEntity> Subtasks => Set<SubtaskEntity>();
    public DbSet<CalendarEventEntity> CalendarEvents => Set<CalendarEventEntity>();
    public DbSet<RecurringClassEntity> RecurringClasses => Set<RecurringClassEntity>();
    public DbSet<DashboardWidgetEntity> DashboardWidgets => Set<DashboardWidgetEntity>();
    public DbSet<StudyGoalEntity> StudyGoals => Set<StudyGoalEntity>();
    public DbSet<SessionSummaryEntity> SessionSummaries => Set<SessionSummaryEntity>();
    public DbSet<AiProviderProfileEntity> AiProviderProfiles => Set<AiProviderProfileEntity>();
    public DbSet<BlockedAppEntity> BlockedApps => Set<BlockedAppEntity>();
    public DbSet<AllowedAppEntity> AllowedApps => Set<AllowedAppEntity>();
    public DbSet<BlockedApp> BlockedAppsCore => Set<BlockedApp>();
    public DbSet<BlockedWebsite> BlockedWebsitesCore => Set<BlockedWebsite>();
    public DbSet<BlockRule> BlockRulesCore => Set<BlockRule>();
    public DbSet<AppCatalogEntity> AppCatalog => Set<AppCatalogEntity>();
    public DbSet<WebsiteCatalogEntity> WebsiteCatalog => Set<WebsiteCatalogEntity>();
    public DbSet<StudyQuoteEntity> StudyQuotes => Set<StudyQuoteEntity>();
    public DbSet<BackupRecordEntity> BackupRecords => Set<BackupRecordEntity>();
    public DbSet<SyncMetadataEntity> SyncMetadata => Set<SyncMetadataEntity>();
    public DbSet<SettingsEntity> Settings => Set<SettingsEntity>();

    public FocusFlowDbContext(DbContextOptions<FocusFlowDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // SubjectEntity
        modelBuilder.Entity<SubjectEntity>(entity =>
        {
            entity.ToTable("subjects");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Color).IsRequired().HasMaxLength(7);
            entity.Property(e => e.Icon).HasMaxLength(50);
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.HasIndex(e => e.Order);
        });

        // ChapterEntity
        modelBuilder.Entity<ChapterEntity>(entity =>
        {
            entity.ToTable("chapters");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.TargetMinutes).IsRequired();
            entity.HasOne(e => e.Subject)
                .WithMany(s => s.Chapters)
                .HasForeignKey(e => e.SubjectId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.SubjectId);
            entity.HasIndex(e => e.Order);
        });

        // FocusSessionEntity
        modelBuilder.Entity<FocusSessionEntity>(entity =>
        {
            entity.ToTable("focus_sessions");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.StartedAt).IsRequired();
            entity.Property(e => e.EndedAt).IsRequired(false);
            entity.Property(e => e.PlannedDurationMinutes).IsRequired(false);
            entity.Property(e => e.Status).IsRequired();
            entity.Property(e => e.BreakMsCompleted).IsRequired();
            entity.Property(e => e.BreakStartedAt).IsRequired(false);
            entity.Property(e => e.BreakEndsAt).IsRequired(false);
            entity.Property(e => e.TotalBreakMinutes).IsRequired();
            entity.Property(e => e.BreakConfigJson).IsRequired();
            entity.Property(e => e.SessionType).IsRequired();
            entity.Property(e => e.IsOpenEnded).IsRequired();
            entity.HasIndex(e => e.StartedAt);
            entity.HasIndex(e => e.Status);
        });

        // SessionChapterEntity
        modelBuilder.Entity<SessionChapterEntity>(entity =>
        {
            entity.ToTable("session_chapters");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.SessionId).IsRequired();
            entity.Property(e => e.SubjectId).IsRequired();
            entity.Property(e => e.ChapterId).IsRequired(false);
            entity.HasIndex(e => e.SessionId);
            entity.HasIndex(e => e.SubjectId);
            entity.HasIndex(e => e.ChapterId);
        });

        // SessionTaskEntity
        modelBuilder.Entity<SessionTaskEntity>(entity =>
        {
            entity.ToTable("session_tasks");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.SessionId).IsRequired();
            entity.Property(e => e.TaskId).IsRequired();
            entity.Property(e => e.ChapterId).IsRequired(false);
            entity.Property(e => e.Completed).IsRequired();
            entity.Property(e => e.CompletedAt).IsRequired(false);
            entity.HasIndex(e => e.SessionId);
            entity.HasIndex(e => e.TaskId);
        });

        // StudyTaskEntity
        modelBuilder.Entity<StudyTaskEntity>(entity =>
        {
            entity.ToTable("study_tasks");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Title).IsRequired().HasMaxLength(500);
            entity.Property(e => e.SubjectId).IsRequired(false);
            entity.Property(e => e.ChapterId).IsRequired(false);
            entity.Property(e => e.EstimatedMinutes).IsRequired();
            entity.Property(e => e.Status).IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.Property(e => e.CompletedAt).IsRequired(false);
            entity.Property(e => e.Order).IsRequired();
            entity.Property(e => e.Origin).IsRequired();
            entity.Property(e => e.ParentTaskId).IsRequired(false);
            entity.Property(e => e.IsSubtask).IsRequired();
            entity.HasIndex(e => e.SubjectId);
            entity.HasIndex(e => e.ChapterId);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.ParentTaskId);
        });

        // SubtaskEntity
        modelBuilder.Entity<SubtaskEntity>(entity =>
        {
            entity.ToTable("subtasks");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.ParentTaskId).IsRequired();
            entity.Property(e => e.Title).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Completed).IsRequired();
            entity.Property(e => e.CompletedAt).IsRequired(false);
            entity.Property(e => e.Order).IsRequired();
            entity.HasOne(e => e.ParentTask)
                .WithMany(t => t.Subtasks)
                .HasForeignKey(e => e.ParentTaskId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(e => e.ParentTaskId);
        });

        // CalendarEventEntity
        modelBuilder.Entity<CalendarEventEntity>(entity =>
        {
            entity.ToTable("calendar_events");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.StartAt).IsRequired();
            entity.Property(e => e.EndAt).IsRequired();
            entity.Property(e => e.Type).IsRequired();
            entity.Property(e => e.SubjectId).IsRequired(false);
            entity.Property(e => e.ChapterId).IsRequired(false);
            entity.Property(e => e.RecurrenceRule).IsRequired(false);
            entity.Property(e => e.IsAllDay).IsRequired();
            entity.HasIndex(e => e.StartAt);
            entity.HasIndex(e => e.Type);
        });

        // RecurringClassEntity
        modelBuilder.Entity<RecurringClassEntity>(entity =>
        {
            entity.ToTable("recurring_classes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Type).IsRequired();
            entity.Property(e => e.DaysOfWeekJson).IsRequired();
            entity.Property(e => e.StartTime).IsRequired();
            entity.Property(e => e.EndTime).IsRequired();
            entity.Property(e => e.SubjectId).IsRequired(false);
            entity.Property(e => e.Color).IsRequired().HasMaxLength(7);
            entity.HasIndex(e => e.Type);
        });

        // DashboardWidgetEntity
        modelBuilder.Entity<DashboardWidgetEntity>(entity =>
        {
            entity.ToTable("dashboard_widgets");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Type).IsRequired();
            entity.Property(e => e.ConfigJson).IsRequired();
            entity.Property(e => e.IsEnabled).IsRequired();
            entity.Property(e => e.Order).IsRequired();
            entity.HasIndex(e => e.Order);
        });

        // StudyGoalEntity
        modelBuilder.Entity<StudyGoalEntity>(entity =>
        {
            entity.ToTable("study_goals");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.SubjectId).IsRequired(false);
            entity.Property(e => e.ChapterId).IsRequired(false);
            entity.Property(e => e.TargetMinutes).IsRequired();
            entity.Property(e => e.Period).IsRequired();
            entity.Property(e => e.StartDate).IsRequired();
            entity.Property(e => e.EndDate).IsRequired();
            entity.Property(e => e.IsActive).IsRequired();
            entity.HasIndex(e => e.IsActive);
            entity.HasIndex(e => new { e.SubjectId, e.ChapterId, e.Period });
        });

        // SessionSummaryEntity
        modelBuilder.Entity<SessionSummaryEntity>(entity =>
        {
            entity.ToTable("session_summaries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.SessionId).IsRequired();
            entity.Property(e => e.SummaryText).IsRequired();
            entity.Property(e => e.ProviderUsed).IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.HasIndex(e => e.SessionId);
        });

        // AiProviderProfileEntity
        modelBuilder.Entity<AiProviderProfileEntity>(entity =>
        {
            entity.ToTable("ai_provider_profiles");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Type).IsRequired();
            entity.Property(e => e.BaseUrl).IsRequired(false);
            entity.Property(e => e.ApiKey).IsRequired(false);
            entity.Property(e => e.Model).IsRequired(false);
            entity.Property(e => e.IsActive).IsRequired();
        });

        // BlockedAppEntity
        modelBuilder.Entity<BlockedAppEntity>(entity =>
        {
            entity.ToTable("blocked_apps");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.PackageName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Label).IsRequired().HasMaxLength(100);
            entity.Property(e => e.IsSystemApp).IsRequired();
            entity.HasIndex(e => e.PackageName).IsUnique();
        });

        // AllowedAppEntity
        modelBuilder.Entity<AllowedAppEntity>(entity =>
        {
            entity.ToTable("allowed_apps");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.PackageName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Label).IsRequired().HasMaxLength(100);
            entity.HasIndex(e => e.PackageName).IsUnique();
        });

        // AppCatalogEntity
        modelBuilder.Entity<AppCatalogEntity>(entity =>
        {
            entity.ToTable("app_catalog");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.PackageName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Label).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Category).IsRequired().HasMaxLength(50);
            entity.Property(e => e.IsDistracting).IsRequired();
            entity.HasIndex(e => e.PackageName).IsUnique();
            entity.HasIndex(e => e.Category);
        });

        // WebsiteCatalogEntity
        modelBuilder.Entity<WebsiteCatalogEntity>(entity =>
        {
            entity.ToTable("website_catalog");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Domain).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Label).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Category).IsRequired().HasMaxLength(50);
            entity.Property(e => e.IsDistracting).IsRequired();
            entity.HasIndex(e => e.Domain).IsUnique();
            entity.HasIndex(e => e.Category);
        });

        // StudyQuoteEntity
        modelBuilder.Entity<StudyQuoteEntity>(entity =>
        {
            entity.ToTable("study_quotes");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.Text).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Author).HasMaxLength(100);
            entity.Property(e => e.Category).HasMaxLength(50);
        });

        // BackupRecordEntity
        modelBuilder.Entity<BackupRecordEntity>(entity =>
        {
            entity.ToTable("backup_records");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.FilePath).IsRequired().HasMaxLength(500);
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.Property(e => e.SizeBytes).IsRequired();
            entity.Property(e => e.Checksum).IsRequired().HasMaxLength(64);
            entity.Property(e => e.Type).IsRequired();
            entity.HasIndex(e => e.CreatedAt);
        });

        // SyncMetadataEntity
        modelBuilder.Entity<SyncMetadataEntity>(entity =>
        {
            entity.ToTable("sync_metadata");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedNever();
            entity.Property(e => e.EntityType).IsRequired().HasMaxLength(100);
            entity.Property(e => e.EntityId).IsRequired().HasMaxLength(200);
            entity.Property(e => e.LastSyncedAt).IsRequired();
            entity.Property(e => e.Checksum).IsRequired().HasMaxLength(64);
            entity.HasIndex(e => new { e.EntityType, e.EntityId }).IsUnique();
        });

        // SettingsEntity
        modelBuilder.Entity<SettingsEntity>(entity =>
        {
            entity.ToTable("settings");
            entity.HasKey(e => e.Key);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(100);
            entity.Property(e => e.ValueJson).IsRequired();
        });

        // BlockedApp (Core domain model)
        modelBuilder.Entity<BlockedApp>(entity =>
        {
            entity.ToTable("blocked_apps_core");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.ProcessName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Action).IsRequired();
            entity.Property(e => e.Schedule).IsRequired();
            entity.Property(e => e.IsEnabled).IsRequired();
            entity.Property(e => e.AddedAt).IsRequired();
            entity.Property(e => e.TimesBlocked).IsRequired();
            entity.Property(e => e.BlockReason).HasMaxLength(500);
            entity.HasIndex(e => e.ProcessName);
            entity.HasIndex(e => e.IsEnabled);
        });

        // BlockedWebsite (Core domain model)
        modelBuilder.Entity<BlockedWebsite>(entity =>
        {
            entity.ToTable("blocked_websites_core");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Url).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Domain).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Action).IsRequired();
            entity.Property(e => e.Schedule).IsRequired();
            entity.Property(e => e.IsEnabled).IsRequired();
            entity.Property(e => e.AddedAt).IsRequired();
            entity.Property(e => e.TimesBlocked).IsRequired();
            entity.Property(e => e.BlockType).HasMaxLength(50);
            entity.HasIndex(e => e.Domain);
            entity.HasIndex(e => e.IsEnabled);
        });

        // BlockRule (Core domain model)
        modelBuilder.Entity<BlockRule>(entity =>
        {
            entity.ToTable("block_rules");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.RuleType).IsRequired();
            entity.Property(e => e.Pattern).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Action).IsRequired();
            entity.Property(e => e.Schedule).IsRequired();
            entity.Property(e => e.IsEnabled).IsRequired();
            entity.Property(e => e.Priority).IsRequired();
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.Property(e => e.UpdatedAt).IsRequired();
            entity.HasIndex(e => e.RuleType);
            entity.HasIndex(e => e.IsEnabled);
            entity.HasIndex(e => e.Priority);
        });

        // Seed data
        SeedData.Seed(modelBuilder);
    }
}