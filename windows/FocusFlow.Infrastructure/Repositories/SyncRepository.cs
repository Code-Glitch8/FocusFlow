namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public class BackupRecordRepository : IBackupRecordRepository
{
    private readonly FocusFlowDbContext _context;

    public BackupRecordRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<BackupRecordEntity>> GetAllAsync()
    {
        return await _context.BackupRecords
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync();
    }

    public async Task<BackupRecordEntity?> GetByIdAsync(string id)
    {
        return await _context.BackupRecords.FindAsync(id);
    }

    public async Task<BackupRecordEntity> AddAsync(BackupRecordEntity entity)
    {
        _context.BackupRecords.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task DeleteAsync(string id)
    {
        var entity = await _context.BackupRecords.FindAsync(id);
        if (entity != null)
        {
            _context.BackupRecords.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task DeleteOlderThanAsync(DateTimeOffset cutoff)
    {
        var cutoffMs = cutoff.ToUnixTimeMilliseconds();
        var entities = await _context.BackupRecords
            .Where(b => b.CreatedAt < cutoffMs)
            .ToListAsync();

        if (entities.Count > 0)
        {
            _context.BackupRecords.RemoveRange(entities);
            await _context.SaveChangesAsync();
        }
    }
}

public class SyncMetadataRepository : ISyncMetadataRepository
{
    private readonly FocusFlowDbContext _context;

    public SyncMetadataRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<SyncMetadataEntity?> GetAsync(string entityType, string entityId)
    {
        var id = $"{entityType}:{entityId}";
        return await _context.SyncMetadata.FindAsync(id);
    }

    public async Task UpsertAsync(SyncMetadataEntity entity)
    {
        entity.Id = $"{entity.EntityType}:{entity.EntityId}";
        var existing = await _context.SyncMetadata.FindAsync(entity.Id);
        if (existing != null)
        {
            existing.LastSyncedAt = entity.LastSyncedAt;
            existing.Checksum = entity.Checksum;
        }
        else
        {
            _context.SyncMetadata.Add(entity);
        }
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string entityType, string entityId)
    {
        var id = $"{entityType}:{entityId}";
        var entity = await _context.SyncMetadata.FindAsync(id);
        if (entity != null)
        {
            _context.SyncMetadata.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<SyncMetadataEntity>> GetByEntityTypeAsync(string entityType)
    {
        return await _context.SyncMetadata
            .Where(s => s.EntityType == entityType)
            .ToListAsync();
    }
}

public class SettingsRepository : ISettingsRepository
{
    private readonly FocusFlowDbContext _context;

    public SettingsRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<T?> GetAsync<T>(string key)
    {
        var entity = await _context.Settings.FindAsync(key);
        if (entity == null)
            return default;

        try
        {
            return JsonSerializer.Deserialize<T>(entity.ValueJson);
        }
        catch
        {
            return default;
        }
    }

    public async Task SetAsync<T>(string key, T value)
    {
        var json = JsonSerializer.Serialize(value);
        var entity = await _context.Settings.FindAsync(key);
        if (entity != null)
        {
            entity.ValueJson = json;
        }
        else
        {
            entity = new SettingsEntity { Key = key, ValueJson = json };
            _context.Settings.Add(entity);
        }
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(string key)
    {
        var entity = await _context.Settings.FindAsync(key);
        if (entity != null)
        {
            _context.Settings.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<SettingsEntity>> GetAllEntitiesAsync()
    {
        return await _context.Settings.ToListAsync();
    }

    public async Task<Dictionary<string, object>> GetAllAsync()
    {
        var entities = await _context.Settings.ToListAsync();
        var result = new Dictionary<string, object>();
        foreach (var entity in entities)
        {
            try
            {
                result[entity.Key] = JsonSerializer.Deserialize<object>(entity.ValueJson)!;
            }
            catch
            {
                result[entity.Key] = entity.ValueJson;
            }
        }
        return result;
    }

    public async Task SaveAllAsync(Dictionary<string, object> settings)
    {
        foreach (var kvp in settings)
        {
            var json = JsonSerializer.Serialize(kvp.Value);
            var entity = await _context.Settings.FindAsync(kvp.Key);
            if (entity != null)
            {
                entity.ValueJson = json;
            }
            else
            {
                entity = new SettingsEntity { Key = kvp.Key, ValueJson = json };
                _context.Settings.Add(entity);
            }
        }
        await _context.SaveChangesAsync();
    }

    public async Task ClearAsync()
    {
        _context.Settings.RemoveRange(_context.Settings);
        await _context.SaveChangesAsync();
    }
}