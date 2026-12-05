namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using System.Collections.Generic;
using System.Threading.Tasks;

public interface IBackupRecordRepository
{
    Task<IReadOnlyList<BackupRecordEntity>> GetAllAsync();
    Task<BackupRecordEntity?> GetByIdAsync(string id);
    Task<BackupRecordEntity> AddAsync(BackupRecordEntity entity);
    Task DeleteAsync(string id);
    Task DeleteOlderThanAsync(DateTimeOffset cutoff);
}

public interface ISyncMetadataRepository
{
    Task<SyncMetadataEntity?> GetAsync(string entityType, string entityId);
    Task UpsertAsync(SyncMetadataEntity entity);
    Task DeleteAsync(string entityType, string entityId);
    Task<IReadOnlyList<SyncMetadataEntity>> GetByEntityTypeAsync(string entityType);
}

public interface ISettingsRepository
{
    Task<T?> GetAsync<T>(string key);
    Task SetAsync<T>(string key, T value);
    Task DeleteAsync(string key);
    Task<IReadOnlyList<SettingsEntity>> GetAllEntitiesAsync();
    Task<Dictionary<string, object>> GetAllAsync();
    Task SaveAllAsync(Dictionary<string, object> settings);
    Task ClearAsync();
}