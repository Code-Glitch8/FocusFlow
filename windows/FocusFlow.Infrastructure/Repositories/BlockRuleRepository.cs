namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public class BlockRuleRepository : IBlockRuleRepository
{
    private readonly FocusFlowDbContext _context;

    public BlockRuleRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<BlockRule>> GetAllAsync()
    {
        return await _context.BlockRulesCore
            .OrderByDescending(b => b.Priority)
            .ThenBy(b => b.CreatedAt)
            .ToListAsync();
    }

    public async Task<BlockRule?> GetByIdAsync(Guid id)
    {
        return await _context.BlockRulesCore.FindAsync(id);
    }

    public async Task<BlockRule> AddAsync(BlockRule entity)
    {
        _context.BlockRulesCore.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task<BlockRule> UpdateAsync(BlockRule entity)
    {
        entity.UpdatedAt = DateTime.UtcNow;
        _context.BlockRulesCore.Update(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await _context.BlockRulesCore.FindAsync(id);
        if (entity != null)
        {
            _context.BlockRulesCore.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<BlockRule>> GetEnabledAsync()
    {
        return await _context.BlockRulesCore
            .Where(b => b.IsEnabled)
            .OrderByDescending(b => b.Priority)
            .ThenBy(b => b.CreatedAt)
            .ToListAsync();
    }
}

public class BlockedAppRepository : IBlockedAppRepository
{
    private readonly FocusFlowDbContext _context;

    public BlockedAppRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<BlockedApp>> GetAllAsync()
    {
        return await _context.BlockedAppsCore
            .OrderByDescending(b => b.AddedAt)
            .ToListAsync();
    }

    public async Task<BlockedApp?> GetByIdAsync(Guid id)
    {
        return await _context.BlockedAppsCore.FindAsync(id);
    }

    public async Task<BlockedApp> AddAsync(BlockedApp entity)
    {
        _context.BlockedAppsCore.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task<BlockedApp> UpdateAsync(BlockedApp entity)
    {
        _context.BlockedAppsCore.Update(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await _context.BlockedAppsCore.FindAsync(id);
        if (entity != null)
        {
            _context.BlockedAppsCore.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<BlockedApp>> GetEnabledAsync()
    {
        return await _context.BlockedAppsCore
            .Where(b => b.IsEnabled)
            .OrderByDescending(b => b.AddedAt)
            .ToListAsync();
    }
}

public class BlockedWebsiteRepository : IBlockedWebsiteRepository
{
    private readonly FocusFlowDbContext _context;

    public BlockedWebsiteRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<BlockedWebsite>> GetAllAsync()
    {
        return await _context.BlockedWebsitesCore
            .OrderByDescending(b => b.AddedAt)
            .ToListAsync();
    }

    public async Task<BlockedWebsite?> GetByIdAsync(Guid id)
    {
        return await _context.BlockedWebsitesCore.FindAsync(id);
    }

    public async Task<BlockedWebsite> AddAsync(BlockedWebsite entity)
    {
        _context.BlockedWebsitesCore.Add(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task<BlockedWebsite> UpdateAsync(BlockedWebsite entity)
    {
        _context.BlockedWebsitesCore.Update(entity);
        await _context.SaveChangesAsync();
        return entity;
    }

    public async Task DeleteAsync(Guid id)
    {
        var entity = await _context.BlockedWebsitesCore.FindAsync(id);
        if (entity != null)
        {
            _context.BlockedWebsitesCore.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<BlockedWebsite>> GetEnabledAsync()
    {
        return await _context.BlockedWebsitesCore
            .Where(b => b.IsEnabled)
            .OrderByDescending(b => b.AddedAt)
            .ToListAsync();
    }
}

public class BackupRepository : IBackupRepository
{
    private readonly FocusFlowDbContext _context;

    public BackupRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<BackupInfo> SaveBackupInfoAsync(BackupInfo backupInfo)
    {
        var entity = new BackupRecordEntity
        {
            Id = backupInfo.Id.ToString(),
            FilePath = backupInfo.FilePath,
            CreatedAt = backupInfo.CreatedAt.Ticks,
            SizeBytes = backupInfo.SizeBytes,
            Checksum = backupInfo.Type,
            Type = Enum.TryParse<BackupType>(backupInfo.Type, out var bt) ? bt : BackupType.Full
        };

        _context.BackupRecords.Add(entity);
        await _context.SaveChangesAsync();
        return backupInfo;
    }

    public async Task<IReadOnlyList<BackupInfo>> GetBackupsAsync()
    {
        var entities = await _context.BackupRecords
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync();

        return entities.Select(e => new BackupInfo
        {
            Id = Guid.Parse(e.Id),
            FilePath = e.FilePath,
            CreatedAt = new DateTime(e.CreatedAt),
            SizeBytes = e.SizeBytes,
            Type = e.Type.ToString(),
            Name = System.IO.Path.GetFileName(e.FilePath),
            IsValid = true,
            IsEncrypted = false,
            IsCloudBackup = false
        }).ToList();
    }

    public async Task<BackupInfo?> GetBackupAsync(Guid id)
    {
        var entity = await _context.BackupRecords.FindAsync(id.ToString());
        if (entity == null) return null;

        return new BackupInfo
        {
            Id = Guid.Parse(entity.Id),
            FilePath = entity.FilePath,
            CreatedAt = new DateTime(entity.CreatedAt),
            SizeBytes = entity.SizeBytes,
            Type = entity.Type.ToString(),
            Name = System.IO.Path.GetFileName(entity.FilePath),
            IsValid = true,
            IsEncrypted = false,
            IsCloudBackup = false
        };
    }

    public async Task DeleteBackupAsync(Guid id)
    {
        var entity = await _context.BackupRecords.FindAsync(id.ToString());
        if (entity != null)
        {
            _context.BackupRecords.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task SaveAutoBackupSettingsAsync(int intervalHours, int maxBackups)
    {
        var settings = new Dictionary<string, object>
        {
            ["AutoBackupIntervalHours"] = intervalHours,
            ["AutoBackupMaxBackups"] = maxBackups
        };

        foreach (var kvp in settings)
        {
            var json = System.Text.Json.JsonSerializer.Serialize(kvp.Value);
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
}