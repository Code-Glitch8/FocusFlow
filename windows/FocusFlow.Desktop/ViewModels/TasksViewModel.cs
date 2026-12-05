namespace FocusFlow.Desktop.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using Microsoft.Extensions.Logging;
using Svc = FocusFlow.Desktop.Services;
using System.Collections.ObjectModel;
using TaskPriority = FocusFlow.Core.Domain.Models.TaskPriority;
using TaskStatus = FocusFlow.Core.Domain.Models.TaskStatus;

public partial class TasksViewModel : BaseViewModel
{
    private readonly INavigationService _navigationService;
    private readonly Svc.ITaskRepository _taskRepository;
    private readonly Svc.ISubjectRepository _subjectRepository;
    private readonly Svc.IDialogService _dialogService;
    private readonly ILogger<TasksViewModel> _logger;

    [ObservableProperty]
    private ObservableCollection<TaskGroupViewModel> _taskGroups = new();

    [ObservableProperty]
    private ObservableCollection<SubjectItemViewModel> _subjects = new();

    [ObservableProperty]
    private SubjectItemViewModel? _selectedSubjectFilter;

    [ObservableProperty]
    private TaskFilter _currentFilter = TaskFilter.All;

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private int _totalTasks;

    [ObservableProperty]
    private int _completedTasks;

    [ObservableProperty]
    private int _pendingTasks;

    public TasksViewModel(
        INavigationService navigationService,
        Svc.ITaskRepository taskRepository,
        Svc.ISubjectRepository subjectRepository,
        Svc.IDialogService dialogService,
        ILogger<TasksViewModel> logger) : base(logger)
    {
        _navigationService = navigationService;
        _taskRepository = taskRepository;
        _subjectRepository = subjectRepository;
        _dialogService = dialogService;
        _logger = logger;

        _ = LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        await ExecuteAsync(async () =>
        {
            // Load subjects for filter
            var subjects = await _subjectRepository.GetAllAsync();
            Subjects.Clear();
            Subjects.Add(new SubjectItemViewModel { Id = "", Name = "All Subjects", Color = "#757575" });
            foreach (var s in subjects)
            {
                Subjects.Add(new SubjectItemViewModel
                {
                    Id = s.Id.ToString(),
                    Name = s.Name,
                    Color = s.Color,
                    Icon = s.Icon
                });
            }
            SelectedSubjectFilter = Subjects.FirstOrDefault();

            await RefreshTasksAsync();
        }, "Loading tasks...");
    }

    [RelayCommand]
    private async Task RefreshTasks()
    {
        await RefreshTasksAsync();
    }

    private async Task RefreshTasksAsync()
    {
        await ExecuteAsync(async () =>
        {
            var tasks = await _taskRepository.GetAllAsync();

            // Apply filters
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                tasks = tasks.Where(t => t.Title.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                                         (t.Description?.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
            }

            if (SelectedSubjectFilter != null && !string.IsNullOrEmpty(SelectedSubjectFilter.Id))
            {
                tasks = tasks.Where(t => t.SubjectId.HasValue && t.SubjectId.Value.ToString() == SelectedSubjectFilter.Id).ToList();
            }

            tasks = CurrentFilter switch
            {
                TaskFilter.Active => tasks.Where(t => !t.IsCompleted).ToList(),
                TaskFilter.Completed => tasks.Where(t => t.IsCompleted).ToList(),
                TaskFilter.Overdue => tasks.Where(t => t.DueDate.HasValue && UnixTimeToDateTime(t.DueDate.Value) < DateTime.Now && !t.IsCompleted).ToList(),
                TaskFilter.Today => tasks.Where(t => t.DueDate.HasValue && UnixTimeToDateTime(t.DueDate.Value).Date == DateTime.Today).ToList(),
                TaskFilter.ThisWeek => tasks.Where(t => t.DueDate.HasValue && UnixTimeToDateTime(t.DueDate.Value).Date >= DateTime.Today && UnixTimeToDateTime(t.DueDate.Value).Date <= DateTime.Today.AddDays(7)).ToList(),
                _ => tasks
            };

            // Group tasks
            var groups = tasks
                .GroupBy(t => GetGroupKey(t))
                .OrderBy(g => GetGroupOrder(g.Key))
                .Select(g => new TaskGroupViewModel
                {
                    GroupName = g.Key,
                    Tasks = new ObservableCollection<TaskViewModel>(g.Select(t => new TaskViewModel
                    {
                        Id = t.Id,
                        Title = t.Title,
                        Description = t.Description ?? "",
                        IsCompleted = t.IsCompleted,
                        DueDate = t.DueDate.HasValue ? UnixTimeToDateTime(t.DueDate.Value) : null,
                        Priority = t.Priority,
                        EstimatedMinutes = t.EstimatedMinutes,
                        ActualMinutes = t.ActualMinutes,
                        SubjectName = t.Subject?.Name,
                        SubjectColor = t.Subject?.Color,
                        Tags = t.Tags?.Select(tag => tag.Name).ToList() ?? new(),
                        CreatedAt = UnixTimeToDateTime(t.CreatedAt),
                        CompletedAt = t.CompletedAt.HasValue ? UnixTimeToDateTime(t.CompletedAt.Value) : null
                    }))
                });

            TaskGroups.Clear();
            foreach (var group in groups)
            {
                TaskGroups.Add(group);
            }

            UpdateStats(tasks);
        });
    }

    private string GetGroupKey(StudyTaskEntity task)
    {
        if (task.IsCompleted) return "Completed";
        if (!task.DueDate.HasValue) return "No Due Date";
        var dueDate = UnixTimeToDateTime(task.DueDate.Value);
        if (dueDate.Date < DateTime.Today) return "Overdue";
        if (dueDate.Date == DateTime.Today) return "Today";
        if (dueDate.Date <= DateTime.Today.AddDays(7)) return "This Week";
        return "Later";
    }

    private int GetGroupOrder(string key)
    {
        return key switch
        {
            "Overdue" => 0,
            "Today" => 1,
            "This Week" => 2,
            "Later" => 3,
            "No Due Date" => 4,
            "Completed" => 5,
            _ => 6
        };
    }

    private void UpdateStats(IReadOnlyList<StudyTaskEntity> tasks)
    {
        TotalTasks = tasks.Count;
        CompletedTasks = tasks.Count(t => t.IsCompleted);
        PendingTasks = tasks.Count(t => !t.IsCompleted);
    }

    [RelayCommand]
    private async Task AddTask()
    {
        var result = await _dialogService.ShowInputAsync("New Task", "Enter task title:", "Task title");
        if (!string.IsNullOrWhiteSpace(result))
        {
            var subjectId = SelectedSubjectFilter?.Id;
            if (string.IsNullOrEmpty(subjectId)) subjectId = null;

            await _taskRepository.AddAsync(new StudyTaskEntity
            {
                Title = result,
                SubjectId = subjectId != null ? long.Parse(subjectId) : null,
                Priority = TaskPriority.Medium,
                EstimatedMinutes = 25,
                CreatedAt = DateTimeToUnixTimeMs(DateTime.UtcNow),
                UpdatedAt = DateTimeToUnixTimeMs(DateTime.UtcNow)
            });

            await RefreshTasksAsync();
        }
    }

    [RelayCommand]
    private async Task EditTask(TaskViewModel task)
    {
        var result = await _dialogService.ShowInputAsync("Edit Task", "Task title:", "Task title", task.Title);
        if (!string.IsNullOrWhiteSpace(result) && result != task.Title)
        {
            task.Title = result;
            await _taskRepository.UpdateAsync(new StudyTaskEntity
            {
                Id = task.Id,
                Title = task.Title,
                Description = task.Description,
                Status = task.IsCompleted ? TaskStatus.Completed : TaskStatus.Pending,
                DueDate = DateTimeToUnixTimeMs(task.DueDate),
                Priority = task.Priority,
                EstimatedMinutes = task.EstimatedMinutes,
                ActualMinutes = task.ActualMinutes,
                SubjectId = task.SubjectId != null ? long.Parse(task.SubjectId) : null,
                UpdatedAt = DateTimeToUnixTimeMs(DateTime.UtcNow)
            });
            await RefreshTasksAsync();
        }
    }

    [RelayCommand]
    private async Task ToggleComplete(TaskViewModel task)
    {
        task.IsCompleted = !task.IsCompleted;
        var completedAt = task.IsCompleted ? DateTime.UtcNow : (DateTime?)null;
        task.CompletedAt = completedAt;

        await _taskRepository.UpdateAsync(new StudyTaskEntity
        {
            Id = task.Id,
            Title = task.Title,
            Description = task.Description,
            Status = task.IsCompleted ? TaskStatus.Completed : TaskStatus.Pending,
            DueDate = DateTimeToUnixTimeMs(task.DueDate),
            Priority = task.Priority,
            EstimatedMinutes = task.EstimatedMinutes,
            ActualMinutes = task.ActualMinutes,
            SubjectId = task.SubjectId != null ? long.Parse(task.SubjectId) : null,
            CompletedAt = DateTimeToUnixTimeMs(completedAt),
            UpdatedAt = DateTimeToUnixTimeMs(DateTime.UtcNow)
        });

        await RefreshTasksAsync();
    }

    [RelayCommand]
    private async Task DeleteTask(TaskViewModel task)
    {
        var confirmed = await _dialogService.ShowConfirmationAsync("Delete Task", $"Delete '{task.Title}'?");
        if (confirmed)
        {
            await _taskRepository.DeleteAsync(task.Id);
            await RefreshTasksAsync();
        }
    }

    [RelayCommand]
    private async Task SetDueDate(TaskViewModel task)
    {
        var result = await _dialogService.ShowInputAsync("Set Due Date", "Enter date (yyyy-MM-dd) or 'today', 'tomorrow', 'next week':", "yyyy-MM-dd");
        if (!string.IsNullOrWhiteSpace(result))
        {
            DateTime? dueDate = ParseRelativeDate(result);
            if (dueDate.HasValue)
            {
                task.DueDate = dueDate;
                await _taskRepository.UpdateAsync(new StudyTaskEntity
                {
                    Id = task.Id,
                    Title = task.Title,
                    Description = task.Description,
                    Status = task.IsCompleted ? TaskStatus.Completed : TaskStatus.Pending,
                    DueDate = DateTimeToUnixTimeMs(task.DueDate),
                    Priority = task.Priority,
                    EstimatedMinutes = task.EstimatedMinutes,
                    ActualMinutes = task.ActualMinutes,
                    SubjectId = task.SubjectId != null ? long.Parse(task.SubjectId) : null,
                    UpdatedAt = DateTimeToUnixTimeMs(DateTime.UtcNow)
                });
                await RefreshTasksAsync();
            }
        }
    }

    public async Task SetPriorityAsync(TaskViewModel task, TaskPriority priority)
    {
        task.Priority = priority;
        await _taskRepository.UpdateAsync(new StudyTaskEntity
        {
            Id = task.Id,
            Title = task.Title,
            Description = task.Description,
            Status = task.IsCompleted ? TaskStatus.Completed : TaskStatus.Pending,
            DueDate = DateTimeToUnixTimeMs(task.DueDate),
            Priority = task.Priority,
            EstimatedMinutes = task.EstimatedMinutes,
            ActualMinutes = task.ActualMinutes,
            SubjectId = task.SubjectId != null ? long.Parse(task.SubjectId) : null,
            UpdatedAt = DateTimeToUnixTimeMs(DateTime.UtcNow)
        });
        await RefreshTasksAsync();
    }

    [RelayCommand]
    private void ClearCompleted()
    {
        // Would show confirmation and delete all completed tasks
    }

    [RelayCommand]
    private void FilterChanged()
    {
        _ = RefreshTasksAsync();
    }

    [RelayCommand]
    private void SearchChanged()
    {
        _ = RefreshTasksAsync();
    }

    private DateTime? ParseRelativeDate(string input)
    {
        var lower = input.ToLower().Trim();
        return lower switch
        {
            "today" => DateTime.Today,
            "tomorrow" => DateTime.Today.AddDays(1),
            "next week" => DateTime.Today.AddDays(7),
            _ => DateTime.TryParse(input, out var dt) ? dt : null
        };
    }

    private static DateTime UnixTimeToDateTime(long unixMs)
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(unixMs).LocalDateTime;
    }

    private static long DateTimeToUnixTimeMs(DateTime dt)
    {
        return new DateTimeOffset(dt).ToUnixTimeMilliseconds();
    }

    private static long? DateTimeToUnixTimeMs(DateTime? dt)
    {
        return dt.HasValue ? DateTimeToUnixTimeMs(dt.Value) : null;
    }
}

public partial class TaskGroupViewModel : ObservableObject
{
    public string GroupName { get; set; } = "";
    public ObservableCollection<TaskViewModel> Tasks { get; set; } = new();
    public int Count => Tasks.Count;
    public bool HasTasks => Tasks.Count > 0;
}

public partial class TaskViewModel : ObservableObject
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsCompleted { get; set; }
    public DateTime? DueDate { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public int EstimatedMinutes { get; set; }
    public int ActualMinutes { get; set; }
    public string? SubjectName { get; set; }
    public string? SubjectColor { get; set; }
    public List<string> Tags { get; set; } = new();
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? SubjectId { get; set; }

    public string PriorityText => Priority.ToString();
    public string PriorityColor => Priority switch
    {
        TaskPriority.High => "#F44336",
        TaskPriority.Medium => "#FF9800",
        TaskPriority.Low => "#4CAF50",
        _ => "#757575"
    };
    public bool IsOverdue => DueDate.HasValue && DueDate.Value < DateTime.Now && !IsCompleted;
    public string DueDateText => DueDate.HasValue ? DueDate.Value.ToString("MMM dd") : "No due date";
}

public enum TaskFilter
{
    All,
    Active,
    Completed,
    Overdue,
    Today,
    ThisWeek
}