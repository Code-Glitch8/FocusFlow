namespace FocusFlow.Infrastructure.Repositories;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using System.Collections.Generic;
using System.Threading.Tasks;

public interface ITaskRepository
{
    Task<IReadOnlyList<StudyTaskEntity>> GetAllAsync();
    Task<StudyTaskEntity?> GetByIdAsync(string id);
    Task<IReadOnlyList<StudyTaskEntity>> GetBySessionIdAsync(string sessionId);
    Task<IReadOnlyList<StudyTaskEntity>> GetBySubjectIdAsync(long subjectId);
    Task<IReadOnlyList<StudyTaskEntity>> GetPendingTasksAsync();
    Task<int> GetCompletedCountAsync();
    Task<int> GetPendingCountAsync();
    Task<StudyTaskEntity> AddAsync(StudyTaskEntity task);
    Task UpdateAsync(StudyTaskEntity task);
    Task DeleteAsync(string id);
}