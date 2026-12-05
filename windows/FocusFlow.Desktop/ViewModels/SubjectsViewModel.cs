namespace FocusFlow.Desktop.ViewModels;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FocusFlow.Core.Domain.Models;
using FocusFlow.Desktop.Services;
using Svc = FocusFlow.Desktop.Services;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using CoreModels = FocusFlow.Core.Domain.Models;

public partial class SubjectsViewModel : BaseViewModel
{
    private readonly Svc.ISubjectRepository _subjectRepository;
    private readonly Svc.IChapterRepository _chapterRepository;
    private readonly Svc.ITaskRepository _taskRepository;
    private readonly Svc.ISessionRepository _sessionRepository;
    private readonly Svc.IStatisticsRepository _statisticsRepository;
    private readonly Svc.IDialogService _dialogService;
    private readonly ILogger<SubjectsViewModel> _logger;

    [ObservableProperty]
    private ObservableCollection<SubjectViewModel> _subjects = new();

    [ObservableProperty]
    private SubjectViewModel? _selectedSubject;

    [ObservableProperty]
    private ObservableCollection<ChapterViewModel> _chapters = new();

    [ObservableProperty]
    private ObservableCollection<SubjectStatViewModel> _subjectStats = new();

    [ObservableProperty]
    private bool _showChapters;

    [ObservableProperty]
    private string _newSubjectName = "";

    [ObservableProperty]
    private string _newSubjectColor = "#3F51B5";

    [ObservableProperty]
    private string _newSubjectIcon = "📚";

    [ObservableProperty]
    private string _newChapterName = "";

    [ObservableProperty]
    private int _newChapterNumber;

    [ObservableProperty]
    private int _newChapterTotalQuestions;

    public SubjectsViewModel(
        Svc.ISubjectRepository subjectRepository,
        Svc.IChapterRepository chapterRepository,
        Svc.ITaskRepository taskRepository,
        Svc.ISessionRepository sessionRepository,
        Svc.IStatisticsRepository statisticsRepository,
        Svc.IDialogService dialogService,
        ILogger<SubjectsViewModel> logger) : base(logger)
    {
        _subjectRepository = subjectRepository;
        _chapterRepository = chapterRepository;
        _taskRepository = taskRepository;
        _sessionRepository = sessionRepository;
        _statisticsRepository = statisticsRepository;
        _dialogService = dialogService;
        _logger = logger;

        _ = LoadSubjectsAsync();
    }

    private async Task LoadSubjectsAsync()
    {
        await ExecuteAsync(async () =>
        {
            var subjects = await _subjectRepository.GetAllAsync();
            Subjects.Clear();
            foreach (var s in subjects)
            {
                Subjects.Add(new SubjectViewModel
                {
                    Id = s.Id.ToString(),
                    Name = s.Name,
                    Color = s.Color,
                    Icon = s.Icon,
                    Description = s.Description,
                    TotalChapters = s.Chapters?.Count ?? 0,
                    CompletedChapters = s.Chapters?.Count(c => c.IsCompleted) ?? 0,
                    TotalFocusMinutes = s.TotalFocusMinutes,
                    TotalSessions = s.TotalSessions
                });
            }

            if (Subjects.Count > 0)
            {
                SelectedSubject = Subjects.First();
                await LoadSubjectDetailsAsync(SelectedSubject);
            }

            await LoadSubjectStatsAsync();
        }, "Loading subjects...");
    }

    private async Task LoadSubjectDetailsAsync(SubjectViewModel subject)
    {
        await ExecuteAsync(async () =>
        {
            var chapters = await _chapterRepository.GetBySubjectAsync(long.Parse(subject.Id));
            Chapters.Clear();
            foreach (var c in chapters)
            {
                Chapters.Add(new ChapterViewModel
                {
                    Id = c.Id.ToString(),
                    SubjectId = c.SubjectId.ToString(),
                    Name = c.Name,
                    Number = c.Order,
                    TotalQuestions = c.TotalQuestions,
                    CompletedQuestions = c.CompletedQuestions,
                    IsCompleted = c.IsCompleted,
                    EstimatedHours = c.EstimatedHours,
                    ActualHours = c.ActualHours,
                    Difficulty = (ChapterDifficulty)c.Difficulty,
                    Tags = c.Tags?.Select(t => t.Name).ToList() ?? new()
                });
            }

            ShowChapters = true;
        });
    }

    private async Task LoadSubjectStatsAsync()
    {
        await ExecuteAsync(async () =>
        {
            var startDate = DateTime.Today.AddDays(-30);
            var endDate = DateTime.Today;
            var stats = await _statisticsRepository.GetAllSubjectStatisticsAsync(startDate, endDate);
            SubjectStats.Clear();
            foreach (var s in stats)
            {
                SubjectStats.Add(new SubjectStatViewModel
                {
                    SubjectName = s.SubjectName,
                    Color = s.Color,
                    FocusMinutes = s.TotalFocusMinutes,
                    Sessions = s.Sessions,
                    AverageSessionLength = s.AverageSessionLength,
                    Progress = s.ProgressPercent
                });
            }
        });
    }

    [RelayCommand]
    private async Task SelectSubject(SubjectViewModel subject)
    {
        if (subject == null) return;
        SelectedSubject = subject;
        await LoadSubjectDetailsAsync(subject);
    }

    [RelayCommand]
    private async Task AddSubject()
    {
        if (string.IsNullOrWhiteSpace(NewSubjectName)) return;

        await ExecuteAsync(async () =>
        {
            var subject = await _subjectRepository.CreateAsync(new CoreModels.Subject
            {
                Name = NewSubjectName,
                Color = NewSubjectColor,
                Icon = NewSubjectIcon,
                Description = ""
            });

            Subjects.Add(new SubjectViewModel
            {
                Id = subject.Id.ToString(),
                Name = subject.Name,
                Color = subject.Color,
                Icon = subject.Icon,
                Description = subject.Description
            });

            SelectedSubject = Subjects.Last();
            NewSubjectName = "";
            NewSubjectColor = "#3F51B5";
            NewSubjectIcon = "📚";

            _logger.LogInformation("Added subject: {SubjectName}", subject.Name);
        }, "Adding subject...");
    }

    [RelayCommand]
    private async Task EditSubject(SubjectViewModel subject)
    {
        var result = await _dialogService.ShowInputAsync("Edit Subject", "Subject name:", "Subject name", subject.Name);
        if (!string.IsNullOrWhiteSpace(result) && result != subject.Name)
        {
            await ExecuteAsync(async () =>
            {
                subject.Name = result;
                await _subjectRepository.UpdateAsync(new CoreModels.Subject
                {
                    Id = long.Parse(subject.Id),
                    Name = subject.Name,
                    Color = subject.Color,
                    Icon = subject.Icon,
                    Description = subject.Description
                });
            });
        }
    }

    [RelayCommand]
    private async Task DeleteSubject(SubjectViewModel subject)
    {
        var confirmed = await _dialogService.ShowConfirmationAsync("Delete Subject", $"Delete '{subject.Name}' and all its chapters?");
        if (confirmed)
        {
            await ExecuteAsync(async () =>
            {
                await _subjectRepository.DeleteAsync(long.Parse(subject.Id));
                Subjects.Remove(subject);
                if (SelectedSubject == subject)
                {
                    SelectedSubject = Subjects.FirstOrDefault();
                    if (SelectedSubject != null)
                    {
                        await LoadSubjectDetailsAsync(SelectedSubject);
                    }
                    else
                    {
                        ShowChapters = false;
                    }
                }
            });
        }
    }

    [RelayCommand]
    private async Task AddChapter()
    {
        if (SelectedSubject == null || string.IsNullOrWhiteSpace(NewChapterName)) return;

        await ExecuteAsync(async () =>
        {
            var chapter = await _chapterRepository.CreateAsync(new CoreModels.Chapter
            {
                SubjectId = long.Parse(SelectedSubject.Id),
                Name = NewChapterName,
                Order = NewChapterNumber > 0 ? NewChapterNumber : Chapters.Count + 1,
                TotalQuestions = NewChapterTotalQuestions > 0 ? NewChapterTotalQuestions : 0,
                CompletedQuestions = 0,
                IsCompleted = false,
                EstimatedHours = 2,
                ActualHours = 0,
                Difficulty = (CoreModels.ChapterDifficulty)ChapterDifficulty.Medium
            });

            Chapters.Add(new ChapterViewModel
            {
                Id = chapter.Id.ToString(),
                SubjectId = chapter.SubjectId.ToString(),
                Name = chapter.Name,
                Number = chapter.Order,
                TotalQuestions = chapter.TotalQuestions,
                CompletedQuestions = chapter.CompletedQuestions,
                IsCompleted = chapter.IsCompleted,
                EstimatedHours = chapter.EstimatedHours,
                ActualHours = chapter.ActualHours,
                Difficulty = (ChapterDifficulty)chapter.Difficulty
            });

            // Update subject chapter count
            SelectedSubject.TotalChapters = Chapters.Count;

            NewChapterName = "";
            NewChapterNumber = 0;
            NewChapterTotalQuestions = 0;
        }, "Adding chapter...");
    }

    [RelayCommand]
    private async Task ToggleChapterComplete(ChapterViewModel chapter)
    {
        chapter.IsCompleted = !chapter.IsCompleted;

        await ExecuteAsync(async () =>
        {
            await _chapterRepository.UpdateAsync(new CoreModels.Chapter
            {
                Id = long.Parse(chapter.Id),
                SubjectId = long.Parse(chapter.SubjectId),
                Name = chapter.Name,
                Order = chapter.Number,
                TotalQuestions = chapter.TotalQuestions,
                CompletedQuestions = chapter.IsCompleted ? chapter.TotalQuestions : chapter.CompletedQuestions,
                IsCompleted = chapter.IsCompleted,
                EstimatedHours = chapter.EstimatedHours,
                ActualHours = chapter.ActualHours,
                Difficulty = (CoreModels.ChapterDifficulty)chapter.Difficulty
            });

            SelectedSubject!.CompletedChapters = Chapters.Count(c => c.IsCompleted);
        });
    }

    [RelayCommand]
    private async Task DeleteChapter(ChapterViewModel chapter)
    {
        var confirmed = await _dialogService.ShowConfirmationAsync("Delete Chapter", $"Delete '{chapter.Name}'?");
        if (confirmed)
        {
            await ExecuteAsync(async () =>
            {
                await _chapterRepository.DeleteAsync(long.Parse(chapter.Id));
                Chapters.Remove(chapter);
                SelectedSubject!.TotalChapters = Chapters.Count;
                SelectedSubject.CompletedChapters = Chapters.Count(c => c.IsCompleted);
            });
        }
    }

    [RelayCommand]
    private async Task LoadNCERTClass11()
    {
        await ExecuteAsync(async () =>
        {
            // Load predefined NCERT Class 11 subjects
            var ncertSubjects = GetNCERTClass11Subjects();
            foreach (var subj in ncertSubjects)
            {
                var existing = Subjects.FirstOrDefault(s => s.Name == subj.Name);
                if (existing == null)
                {
                    var subject = await _subjectRepository.CreateAsync(new CoreModels.Subject
                    {
                        Name = subj.Name,
                        Color = subj.Color,
                        Icon = subj.Icon,
                        Description = subj.Description
                    });

                    Subjects.Add(new SubjectViewModel
                    {
                        Id = subject.Id.ToString(),
                        Name = subject.Name,
                        Color = subject.Color,
                        Icon = subject.Icon,
                        Description = subject.Description
                    });

                    // Add chapters
                    foreach (var chap in subj.Chapters)
                    {
                        await _chapterRepository.CreateAsync(new CoreModels.Chapter
                        {
                            SubjectId = subject.Id,
                            Name = chap.Name,
                            Order = chap.Number,
                            TotalQuestions = chap.TotalQuestions,
                            CompletedQuestions = 0,
                            IsCompleted = false,
                            EstimatedHours = chap.EstimatedHours,
                            ActualHours = 0,
                            Difficulty = (CoreModels.ChapterDifficulty)chap.Difficulty
                        });
                    }
                }
            }

            if (Subjects.Count > 0 && SelectedSubject == null)
            {
                SelectedSubject = Subjects.First();
                await LoadSubjectDetailsAsync(SelectedSubject);
            }
        }, "Loading NCERT Class 11 syllabus...");
    }

    private List<NCERTSubject> GetNCERTClass11Subjects()
    {
        return new List<NCERTSubject>
        {
            new NCERTSubject
            {
                Name = "Physics",
                Color = "#E91E63",
                Icon = "⚛️",
                Description = "NCERT Class 11 Physics",
                Chapters = new List<NCERTChapter>
                {
                    new NCERTChapter { Name = "Physical World", Number = 1, TotalQuestions = 15, EstimatedHours = 3, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Units and Measurements", Number = 2, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Motion in a Straight Line", Number = 3, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Motion in a Plane", Number = 4, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Laws of Motion", Number = 5, TotalQuestions = 30, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Work, Energy and Power", Number = 6, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "System of Particles and Rotational Motion", Number = 7, TotalQuestions = 28, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Gravitation", Number = 8, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Mechanical Properties of Solids", Number = 9, TotalQuestions = 15, EstimatedHours = 3, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Mechanical Properties of Fluids", Number = 10, TotalQuestions = 18, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Thermal Properties of Matter", Number = 11, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Thermodynamics", Number = 12, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Kinetic Theory", Number = 13, TotalQuestions = 15, EstimatedHours = 3, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Oscillations", Number = 14, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Waves", Number = 15, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium }
                }
            },
            new NCERTSubject
            {
                Name = "Chemistry",
                Color = "#009688",
                Icon = "🧪",
                Description = "NCERT Class 11 Chemistry",
                Chapters = new List<NCERTChapter>
                {
                    new NCERTChapter { Name = "Some Basic Concepts of Chemistry", Number = 1, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Structure of Atom", Number = 2, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Classification of Elements and Periodicity", Number = 3, TotalQuestions = 18, EstimatedHours = 4, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Chemical Bonding and Molecular Structure", Number = 4, TotalQuestions = 30, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "States of Matter", Number = 5, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Thermodynamics", Number = 6, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Equilibrium", Number = 7, TotalQuestions = 28, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Redox Reactions", Number = 8, TotalQuestions = 18, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Hydrogen", Number = 9, TotalQuestions = 15, EstimatedHours = 3, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "The s-Block Elements", Number = 10, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "The p-Block Elements", Number = 11, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Organic Chemistry - Some Basic Principles", Number = 12, TotalQuestions = 30, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Hydrocarbons", Number = 13, TotalQuestions = 28, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Environmental Chemistry", Number = 14, TotalQuestions = 15, EstimatedHours = 3, Difficulty = ChapterDifficulty.Easy }
                }
            },
            new NCERTSubject
            {
                Name = "Mathematics",
                Color = "#3F51B5",
                Icon = "📐",
                Description = "NCERT Class 11 Mathematics",
                Chapters = new List<NCERTChapter>
                {
                    new NCERTChapter { Name = "Sets", Number = 1, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Relations and Functions", Number = 2, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Trigonometric Functions", Number = 3, TotalQuestions = 30, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Complex Numbers and Quadratic Equations", Number = 4, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Linear Inequalities", Number = 5, TotalQuestions = 18, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Permutations and Combinations", Number = 6, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Binomial Theorem", Number = 7, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Sequences and Series", Number = 8, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Straight Lines", Number = 9, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Conic Sections", Number = 10, TotalQuestions = 28, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Introduction to Three Dimensional Geometry", Number = 11, TotalQuestions = 15, EstimatedHours = 3, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Limits and Derivatives", Number = 12, TotalQuestions = 30, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Mathematical Reasoning", Number = 13, TotalQuestions = 15, EstimatedHours = 3, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Statistics", Number = 14, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Probability", Number = 15, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium }
                }
            },
            new NCERTSubject
            {
                Name = "Biology",
                Color = "#4CAF50",
                Icon = "🧬",
                Description = "NCERT Class 11 Biology",
                Chapters = new List<NCERTChapter>
                {
                    new NCERTChapter { Name = "The Living World", Number = 1, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Biological Classification", Number = 2, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Plant Kingdom", Number = 3, TotalQuestions = 28, EstimatedHours = 6, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Animal Kingdom", Number = 4, TotalQuestions = 30, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Morphology of Flowering Plants", Number = 5, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Anatomy of Flowering Plants", Number = 6, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Structural Organisation in Animals", Number = 7, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Cell: The Unit of Life", Number = 8, TotalQuestions = 28, EstimatedHours = 6, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Biomolecules", Number = 9, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Cell Cycle and Cell Division", Number = 10, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Transport in Plants", Number = 11, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Mineral Nutrition", Number = 12, TotalQuestions = 18, EstimatedHours = 4, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Photosynthesis in Higher Plants", Number = 13, TotalQuestions = 25, EstimatedHours = 5, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Respiration in Plants", Number = 14, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Plant Growth and Development", Number = 15, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Digestion and Absorption", Number = 16, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Breathing and Exchange of Gases", Number = 17, TotalQuestions = 18, EstimatedHours = 4, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Body Fluids and Circulation", Number = 18, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Excretory Products and their Elimination", Number = 19, TotalQuestions = 15, EstimatedHours = 3, Difficulty = ChapterDifficulty.Easy },
                    new NCERTChapter { Name = "Locomotion and Movement", Number = 20, TotalQuestions = 18, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium },
                    new NCERTChapter { Name = "Neural Control and Coordination", Number = 21, TotalQuestions = 22, EstimatedHours = 5, Difficulty = ChapterDifficulty.Hard },
                    new NCERTChapter { Name = "Chemical Coordination and Integration", Number = 22, TotalQuestions = 20, EstimatedHours = 4, Difficulty = ChapterDifficulty.Medium }
                }
            }
        };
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

public class NCERTSubject
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Description { get; set; } = "";
    public List<NCERTChapter> Chapters { get; set; } = new();
}

public class NCERTChapter
{
    public string Name { get; set; } = "";
    public int Number { get; set; }
    public int TotalQuestions { get; set; }
    public int EstimatedHours { get; set; }
    public ChapterDifficulty Difficulty { get; set; }
}

public partial class SubjectViewModel : ObservableObject
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#3F51B5";
    public string Icon { get; set; } = "📚";
    public string Description { get; set; } = "";
    public int TotalChapters { get; set; }
    public int CompletedChapters { get; set; }
    public int TotalFocusMinutes { get; set; }
    public int TotalSessions { get; set; }

    public double ProgressPercentage => TotalChapters > 0 ? (double)CompletedChapters / TotalChapters * 100 : 0;
    public string ProgressText => $"{CompletedChapters}/{TotalChapters} chapters";
}

public partial class ChapterViewModel : ObservableObject
{
    public string Id { get; set; } = "";
    public string SubjectId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Number { get; set; }
    public int TotalQuestions { get; set; }
    public int CompletedQuestions { get; set; }
    public bool IsCompleted { get; set; }
    public double EstimatedHours { get; set; }
    public double ActualHours { get; set; }
    public ChapterDifficulty Difficulty { get; set; }
    public List<string> Tags { get; set; } = new();

    public string DifficultyText => Difficulty.ToString();
    public string DifficultyColor => Difficulty switch
    {
        ChapterDifficulty.Easy => "#4CAF50",
        ChapterDifficulty.Medium => "#FF9800",
        ChapterDifficulty.Hard => "#F44336",
        _ => "#757575"
    };
    public double ProgressPercentage => TotalQuestions > 0 ? (double)CompletedQuestions / TotalQuestions * 100 : 0;
}

public enum ChapterDifficulty
{
    Easy,
    Medium,
    Hard
}