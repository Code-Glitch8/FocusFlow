namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

public interface IBlockRuleRepository
{
    Task<IReadOnlyList<BlockRule>> GetAllAsync();
    Task<BlockRule?> GetByIdAsync(Guid id);
    Task<BlockRule> AddAsync(BlockRule entity);
    Task<BlockRule> UpdateAsync(BlockRule entity);
    Task DeleteAsync(Guid id);
    Task<IReadOnlyList<BlockRule>> GetEnabledAsync();
}

public interface IBlockedAppRepository
{
    Task<IReadOnlyList<BlockedApp>> GetAllAsync();
    Task<BlockedApp?> GetByIdAsync(Guid id);
    Task<BlockedApp> AddAsync(BlockedApp entity);
    Task<BlockedApp> UpdateAsync(BlockedApp entity);
    Task DeleteAsync(Guid id);
    Task<IReadOnlyList<BlockedApp>> GetEnabledAsync();
}

public interface IBlockedWebsiteRepository
{
    Task<IReadOnlyList<BlockedWebsite>> GetAllAsync();
    Task<BlockedWebsite?> GetByIdAsync(Guid id);
    Task<BlockedWebsite> AddAsync(BlockedWebsite entity);
    Task<BlockedWebsite> UpdateAsync(BlockedWebsite entity);
    Task DeleteAsync(Guid id);
    Task<IReadOnlyList<BlockedWebsite>> GetEnabledAsync();
}

public interface IBackupRepository
{
    Task<BackupInfo> SaveBackupInfoAsync(BackupInfo backupInfo);
    Task<IReadOnlyList<BackupInfo>> GetBackupsAsync();
    Task<BackupInfo?> GetBackupAsync(Guid id);
    Task DeleteBackupAsync(Guid id);
    Task SaveAutoBackupSettingsAsync(int intervalHours, int maxBackups);
}