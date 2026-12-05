namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TaskStatus = FocusFlow.Core.Domain.Models.TaskStatus;

public class TaskRepository : ITaskRepository
{
    private readonly FocusFlowDbContext _context;

    public TaskRepository(FocusFlowDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<StudyTaskEntity>> GetAllAsync()
    {
        return await _context.StudyTasks
            .Include(t => t.Subject)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();
    }

    public async Task<StudyTaskEntity?> GetByIdAsync(string id)
    {
        return await _context.StudyTasks
            .Include(t => t.Subject)
            .FirstOrDefaultAsync(t => t.Id == id);
    }

    public async Task<IReadOnlyList<StudyTaskEntity>> GetBySessionIdAsync(string sessionId)
    {
        return await _context.StudyTasks
            .Where(t => t.ParentTaskId == sessionId || t.Id == sessionId)
            .OrderBy(t => t.Order)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<StudyTaskEntity>> GetBySubjectIdAsync(long subjectId)
    {
        return await _context.StudyTasks
            .Include(t => t.Subject)
            .Where(t => t.SubjectId == subjectId)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();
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
        var entity = await _context.StudyTasks.FindAsync(id);
        if (entity != null)
        {
            _context.StudyTasks.Remove(entity);
            await _context.SaveChangesAsync();
        }
    }

    public async Task<IReadOnlyList<StudyTaskEntity>> GetPendingTasksAsync()
    {
        return await _context.StudyTasks
            .Where(t => t.Status == TaskStatus.Pending)
            .OrderBy(t => t.Order)
            .ToListAsync();
    }

    public async Task<int> GetCompletedCountAsync()
    {
        return await _context.StudyTasks
            .CountAsync(t => t.Status == TaskStatus.Done);
    }

    public async Task<int> GetPendingCountAsync()
    {
        return await _context.StudyTasks
            .CountAsync(t => t.Status == TaskStatus.Pending);
    }
}