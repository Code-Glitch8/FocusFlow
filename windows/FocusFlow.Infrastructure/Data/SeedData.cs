namespace FocusFlow.Infrastructure.Data;

using FocusFlow.Core.Domain.Models;
using FocusFlow.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

public static class SeedData
{
    public static void Seed(ModelBuilder modelBuilder)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        // Seed built-in subjects with Class 11 chapters
        SeedSubjects(modelBuilder, now);
        SeedDefaultWidgets(modelBuilder);
        SeedAppCatalog(modelBuilder);
        SeedWebsiteCatalog(modelBuilder);
        SeedStudyQuotes(modelBuilder);
        SeedDefaultSettings(modelBuilder);
    }

    public static async Task EnsureSeedDataAsync(FocusFlowDbContext context)
    {
        // Check if data already exists
        if (await context.Subjects.AnyAsync())
            return;

        // Build a temporary model to get the seed data
        var modelBuilder = new ModelBuilder(new Microsoft.EntityFrameworkCore.Metadata.Conventions.ConventionSet());
        Seed(modelBuilder);

        // We'll just ensure the database has data by checking if subjects exist
        // If not, we'll add them
        var subjects = await context.Subjects.ToListAsync();
        if (!subjects.Any())
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            var subjectEntities = new List<SubjectEntity>
            {
                new SubjectEntity { Id = 1, Name = "Physics", Color = "#2196F3", Icon = "🔬", Order = 1, IsBuiltIn = true, CreatedAt = now },
                new SubjectEntity { Id = 2, Name = "Chemistry", Color = "#4CAF50", Icon = "⚗️", Order = 2, IsBuiltIn = true, CreatedAt = now },
                new SubjectEntity { Id = 3, Name = "Mathematics", Color = "#FF9800", Icon = "📐", Order = 3, IsBuiltIn = true, CreatedAt = now },
                new SubjectEntity { Id = 4, Name = "Biology", Color = "#E91E63", Icon = "🧬", Order = 4, IsBuiltIn = true, CreatedAt = now },
                new SubjectEntity { Id = 5, Name = "English", Color = "#9C27B0", Icon = "📚", Order = 5, IsBuiltIn = true, CreatedAt = now },
                new SubjectEntity { Id = 6, Name = "Computer Science", Color = "#607D8B", Icon = "💻", Order = 6, IsBuiltIn = true, CreatedAt = now },
                new SubjectEntity { Id = 7, Name = "Physical Education", Color = "#FF5722", Icon = "🏃", Order = 7, IsBuiltIn = true, CreatedAt = now },
                new SubjectEntity { Id = 8, Name = "General Study", Color = "#795548", Icon = "📝", Order = 8, IsBuiltIn = true, CreatedAt = now }
            };

            context.Subjects.AddRange(subjectEntities);
            await context.SaveChangesAsync();
        }
    }

    private static void SeedSubjects(ModelBuilder modelBuilder, long now)
    {
        var subjects = new List<SubjectEntity>
        {
            new SubjectEntity { Id = 1, Name = "Physics", Color = "#2196F3", Icon = "🔬", Order = 1, IsBuiltIn = true, CreatedAt = now },
            new SubjectEntity { Id = 2, Name = "Chemistry", Color = "#4CAF50", Icon = "⚗️", Order = 2, IsBuiltIn = true, CreatedAt = now },
            new SubjectEntity { Id = 3, Name = "Mathematics", Color = "#FF9800", Icon = "📐", Order = 3, IsBuiltIn = true, CreatedAt = now },
            new SubjectEntity { Id = 4, Name = "Biology", Color = "#E91E63", Icon = "🧬", Order = 4, IsBuiltIn = true, CreatedAt = now },
            new SubjectEntity { Id = 5, Name = "English", Color = "#9C27B0", Icon = "📚", Order = 5, IsBuiltIn = true, CreatedAt = now },
            new SubjectEntity { Id = 6, Name = "Computer Science", Color = "#607D8B", Icon = "💻", Order = 6, IsBuiltIn = true, CreatedAt = now },
            new SubjectEntity { Id = 7, Name = "Physical Education", Color = "#FF5722", Icon = "🏃", Order = 7, IsBuiltIn = true, CreatedAt = now },
            new SubjectEntity { Id = 8, Name = "General Study", Color = "#795548", Icon = "📝", Order = 8, IsBuiltIn = true, CreatedAt = now }
        };

        modelBuilder.Entity<SubjectEntity>().HasData(subjects);

        var chapters = new List<ChapterEntity>();

        // Physics - Class 11 NCERT chapters
        chapters.AddRange(new[]
        {
            new ChapterEntity { Id = 101, SubjectId = 1, Name = "Physical World", Order = 1, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 102, SubjectId = 1, Name = "Units and Measurements", Order = 2, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 103, SubjectId = 1, Name = "Motion in a Straight Line", Order = 3, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 104, SubjectId = 1, Name = "Motion in a Plane", Order = 4, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 105, SubjectId = 1, Name = "Laws of Motion", Order = 5, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 106, SubjectId = 1, Name = "Work, Energy and Power", Order = 6, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 107, SubjectId = 1, Name = "System of Particles and Rotational Motion", Order = 7, TargetMinutes = 360, IsBuiltIn = true },
            new ChapterEntity { Id = 108, SubjectId = 1, Name = "Gravitation", Order = 8, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 109, SubjectId = 1, Name = "Mechanical Properties of Solids", Order = 9, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 110, SubjectId = 1, Name = "Mechanical Properties of Fluids", Order = 10, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 111, SubjectId = 1, Name = "Thermal Properties of Matter", Order = 11, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 112, SubjectId = 1, Name = "Thermodynamics", Order = 12, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 113, SubjectId = 1, Name = "Kinetic Theory", Order = 13, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 114, SubjectId = 1, Name = "Oscillations", Order = 14, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 115, SubjectId = 1, Name = "Waves", Order = 15, TargetMinutes = 240, IsBuiltIn = true }
        });

        // Chemistry - Class 11 NCERT chapters
        chapters.AddRange(new[]
        {
            new ChapterEntity { Id = 201, SubjectId = 2, Name = "Some Basic Concepts of Chemistry", Order = 1, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 202, SubjectId = 2, Name = "Structure of Atom", Order = 2, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 203, SubjectId = 2, Name = "Classification of Elements and Periodicity in Properties", Order = 3, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 204, SubjectId = 2, Name = "Chemical Bonding and Molecular Structure", Order = 4, TargetMinutes = 360, IsBuiltIn = true },
            new ChapterEntity { Id = 205, SubjectId = 2, Name = "States of Matter", Order = 5, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 206, SubjectId = 2, Name = "Thermodynamics", Order = 6, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 207, SubjectId = 2, Name = "Equilibrium", Order = 7, TargetMinutes = 360, IsBuiltIn = true },
            new ChapterEntity { Id = 208, SubjectId = 2, Name = "Redox Reactions", Order = 8, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 209, SubjectId = 2, Name = "Hydrogen", Order = 9, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 210, SubjectId = 2, Name = "The s-Block Elements", Order = 10, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 211, SubjectId = 2, Name = "The p-Block Elements", Order = 11, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 212, SubjectId = 2, Name = "Organic Chemistry: Some Basic Principles and Techniques", Order = 12, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 213, SubjectId = 2, Name = "Hydrocarbons", Order = 13, TargetMinutes = 360, IsBuiltIn = true },
            new ChapterEntity { Id = 214, SubjectId = 2, Name = "Environmental Chemistry", Order = 14, TargetMinutes = 120, IsBuiltIn = true }
        });

        // Mathematics - Class 11 NCERT chapters
        chapters.AddRange(new[]
        {
            new ChapterEntity { Id = 301, SubjectId = 3, Name = "Sets", Order = 1, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 302, SubjectId = 3, Name = "Relations and Functions", Order = 2, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 303, SubjectId = 3, Name = "Trigonometric Functions", Order = 3, TargetMinutes = 360, IsBuiltIn = true },
            new ChapterEntity { Id = 304, SubjectId = 3, Name = "Complex Numbers and Quadratic Equations", Order = 4, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 305, SubjectId = 3, Name = "Linear Inequalities", Order = 5, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 306, SubjectId = 3, Name = "Permutations and Combinations", Order = 6, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 307, SubjectId = 3, Name = "Binomial Theorem", Order = 7, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 308, SubjectId = 3, Name = "Sequences and Series", Order = 8, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 309, SubjectId = 3, Name = "Straight Lines", Order = 9, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 310, SubjectId = 3, Name = "Conic Sections", Order = 10, TargetMinutes = 360, IsBuiltIn = true },
            new ChapterEntity { Id = 311, SubjectId = 3, Name = "Introduction to Three Dimensional Geometry", Order = 11, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 312, SubjectId = 3, Name = "Limits and Derivatives", Order = 12, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 313, SubjectId = 3, Name = "Mathematical Reasoning", Order = 13, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 314, SubjectId = 3, Name = "Statistics", Order = 14, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 315, SubjectId = 3, Name = "Probability", Order = 15, TargetMinutes = 300, IsBuiltIn = true }
        });

        // Biology - Class 11 NCERT chapters
        chapters.AddRange(new[]
        {
            new ChapterEntity { Id = 401, SubjectId = 4, Name = "The Living World", Order = 1, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 402, SubjectId = 4, Name = "Biological Classification", Order = 2, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 403, SubjectId = 4, Name = "Plant Kingdom", Order = 3, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 404, SubjectId = 4, Name = "Animal Kingdom", Order = 4, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 405, SubjectId = 4, Name = "Morphology of Flowering Plants", Order = 5, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 406, SubjectId = 4, Name = "Anatomy of Flowering Plants", Order = 6, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 407, SubjectId = 4, Name = "Structural Organisation in Animals", Order = 7, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 408, SubjectId = 4, Name = "Cell: The Unit of Life", Order = 8, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 409, SubjectId = 4, Name = "Biomolecules", Order = 9, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 410, SubjectId = 4, Name = "Cell Cycle and Cell Division", Order = 10, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 411, SubjectId = 4, Name = "Transport in Plants", Order = 11, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 412, SubjectId = 4, Name = "Mineral Nutrition", Order = 12, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 413, SubjectId = 4, Name = "Photosynthesis in Higher Plants", Order = 13, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 414, SubjectId = 4, Name = "Respiration in Plants", Order = 14, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 415, SubjectId = 4, Name = "Plant Growth and Development", Order = 15, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 416, SubjectId = 4, Name = "Digestion and Absorption", Order = 16, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 417, SubjectId = 4, Name = "Breathing and Exchange of Gases", Order = 17, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 418, SubjectId = 4, Name = "Body Fluids and Circulation", Order = 18, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 419, SubjectId = 4, Name = "Excretory Products and their Elimination", Order = 19, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 420, SubjectId = 4, Name = "Locomotion and Movement", Order = 20, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 421, SubjectId = 4, Name = "Neural Control and Coordination", Order = 21, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 422, SubjectId = 4, Name = "Chemical Coordination and Integration", Order = 22, TargetMinutes = 240, IsBuiltIn = true }
        });

        // English - Class 11 chapters (Hornbill + Snapshots)
        chapters.AddRange(new[]
        {
            new ChapterEntity { Id = 501, SubjectId = 5, Name = "The Portrait of a Lady (Hornbill)", Order = 1, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 502, SubjectId = 5, Name = "A Photograph (Hornbill)", Order = 2, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 503, SubjectId = 5, Name = "We're Not Afraid to Die... (Hornbill)", Order = 3, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 504, SubjectId = 5, Name = "Discovering Tut: The Saga Continues (Hornbill)", Order = 4, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 505, SubjectId = 5, Name = "The Ailing Planet: The Green Movement's Role (Hornbill)", Order = 5, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 506, SubjectId = 5, Name = "The Browning Version (Hornbill)", Order = 6, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 507, SubjectId = 5, Name = "The Adventure (Hornbill)", Order = 7, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 508, SubjectId = 5, Name = "Silk Road (Hornbill)", Order = 8, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 509, SubjectId = 5, Name = "The Summer of the Beautiful White Horse (Snapshots)", Order = 9, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 510, SubjectId = 5, Name = "The Address (Snapshots)", Order = 10, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 511, SubjectId = 5, Name = "Ranga's Marriage (Snapshots)", Order = 11, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 512, SubjectId = 5, Name = "Albert Einstein at School (Snapshots)", Order = 12, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 513, SubjectId = 5, Name = "Mother's Day (Snapshots)", Order = 13, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 514, SubjectId = 5, Name = "The Ghat of the Only World (Snapshots)", Order = 14, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 515, SubjectId = 5, Name = "Birth (Snapshots)", Order = 15, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 516, SubjectId = 5, Name = "The Tale of Melon City (Snapshots)", Order = 16, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 517, SubjectId = 5, Name = "Grammar & Writing Skills", Order = 17, TargetMinutes = 480, IsBuiltIn = true }
        });

        // Computer Science - Class 11 chapters
        chapters.AddRange(new[]
        {
            new ChapterEntity { Id = 601, SubjectId = 6, Name = "Computer Systems and Organisation", Order = 1, TargetMinutes = 300, IsBuiltIn = true },
            new ChapterEntity { Id = 602, SubjectId = 6, Name = "Computational Thinking and Programming - 1", Order = 2, TargetMinutes = 600, IsBuiltIn = true },
            new ChapterEntity { Id = 603, SubjectId = 6, Name = "Society, Law and Ethics", Order = 3, TargetMinutes = 180, IsBuiltIn = true }
        });

        // Physical Education - Class 11 chapters
        chapters.AddRange(new[]
        {
            new ChapterEntity { Id = 701, SubjectId = 7, Name = "Changing Trends and Career in Physical Education", Order = 1, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 702, SubjectId = 7, Name = "Olympic Value Education", Order = 2, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 703, SubjectId = 7, Name = "Physical Fitness, Wellness and Lifestyle", Order = 3, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 704, SubjectId = 7, Name = "Physical Education and Sports for CWSN", Order = 4, TargetMinutes = 120, IsBuiltIn = true },
            new ChapterEntity { Id = 705, SubjectId = 7, Name = "Yoga", Order = 5, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 706, SubjectId = 7, Name = "Physical Activity and Leadership Training", Order = 6, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 707, SubjectId = 7, Name = "Test, Measurement and Evaluation", Order = 7, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 708, SubjectId = 7, Name = "Fundamentals of Anatomy and Physiology", Order = 8, TargetMinutes = 240, IsBuiltIn = true },
            new ChapterEntity { Id = 709, SubjectId = 7, Name = "Kinesiology, Biomechanics and Sports", Order = 9, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 710, SubjectId = 7, Name = "Psychology and Sports", Order = 10, TargetMinutes = 180, IsBuiltIn = true },
            new ChapterEntity { Id = 711, SubjectId = 7, Name = "Training and Doping in Sports", Order = 11, TargetMinutes = 180, IsBuiltIn = true }
        });

        modelBuilder.Entity<ChapterEntity>().HasData(chapters);
    }

    private static void SeedDefaultWidgets(ModelBuilder modelBuilder)
    {
        var widgets = new List<DashboardWidgetEntity>
        {
            new DashboardWidgetEntity
            {
                Id = "widget-focus-timer",
                Type = WidgetType.FOCUS_TIMER,
                ConfigJson = "{}",
                IsEnabled = true,
                Order = 0
            },
            new DashboardWidgetEntity
            {
                Id = "widget-todays-progress",
                Type = WidgetType.TODAYS_PROGRESS,
                ConfigJson = "{}",
                IsEnabled = true,
                Order = 1
            },
            new DashboardWidgetEntity
            {
                Id = "widget-streak",
                Type = WidgetType.STREAK,
                ConfigJson = "{}",
                IsEnabled = true,
                Order = 2
            },
            new DashboardWidgetEntity
            {
                Id = "widget-upcoming-sessions",
                Type = WidgetType.UPCOMING_SESSIONS,
                ConfigJson = "{}",
                IsEnabled = true,
                Order = 3
            },
            new DashboardWidgetEntity
            {
                Id = "widget-subject-breakdown",
                Type = WidgetType.SUBJECT_BREAKDOWN,
                ConfigJson = "{}",
                IsEnabled = true,
                Order = 4
            },
            new DashboardWidgetEntity
            {
                Id = "widget-quick-actions",
                Type = WidgetType.QUICK_ACTIONS,
                ConfigJson = "{}",
                IsEnabled = true,
                Order = 5
            }
        };

        modelBuilder.Entity<DashboardWidgetEntity>().HasData(widgets);
    }

    private static void SeedAppCatalog(ModelBuilder modelBuilder)
    {
        var apps = new List<AppCatalogEntity>
        {
            // Social Media
            new AppCatalogEntity { Id = "instagram", PackageName = "com.instagram.android", Label = "Instagram", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "facebook", PackageName = "com.facebook.katana", Label = "Facebook", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "facebook-messenger", PackageName = "com.facebook.orca", Label = "Messenger", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "whatsapp", PackageName = "com.whatsapp", Label = "WhatsApp", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "twitter", PackageName = "com.twitter.android", Label = "X (Twitter)", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "snapchat", PackageName = "com.snapchat.android", Label = "Snapchat", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "tiktok", PackageName = "com.zhiliaoapp.musically", Label = "TikTok", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "linkedin", PackageName = "com.linkedin.android", Label = "LinkedIn", Category = "Social", IsDistracting = false },
            new AppCatalogEntity { Id = "pinterest", PackageName = "com.pinterest", Label = "Pinterest", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "reddit", PackageName = "com.reddit.frontpage", Label = "Reddit", Category = "Social", IsDistracting = true },
            new AppCatalogEntity { Id = "discord", PackageName = "com.discord", Label = "Discord", Category = "Social", IsDistracting = true },

            // Entertainment
            new AppCatalogEntity { Id = "youtube", PackageName = "com.google.android.youtube", Label = "YouTube", Category = "Entertainment", IsDistracting = true },
            new AppCatalogEntity { Id = "netflix", PackageName = "com.netflix.mediaclient", Label = "Netflix", Category = "Entertainment", IsDistracting = true },
            new AppCatalogEntity { Id = "spotify", PackageName = "com.spotify.music", Label = "Spotify", Category = "Entertainment", IsDistracting = false },
            new AppCatalogEntity { Id = "amazon-prime", PackageName = "com.amazon.avod.thirdpartyclient", Label = "Amazon Prime Video", Category = "Entertainment", IsDistracting = true },

            // Shopping
            new AppCatalogEntity { Id = "amazon", PackageName = "com.amazon.mShop.android.shopping", Label = "Amazon Shopping", Category = "Shopping", IsDistracting = true },
            new AppCatalogEntity { Id = "flipkart", PackageName = "com.flipkart.android", Label = "Flipkart", Category = "Shopping", IsDistracting = true },

            // Games
            new AppCatalogEntity { Id = "pubg", PackageName = "com.pubg.imobile", Label = "PUBG Mobile", Category = "Games", IsDistracting = true },
            new AppCatalogEntity { Id = "codm", PackageName = "com.activision.callofduty.shooter", Label = "Call of Duty Mobile", Category = "Games", IsDistracting = true },
            new AppCatalogEntity { Id = "freefire", PackageName = "com.dts.freefireth", Label = "Free Fire", Category = "Games", IsDistracting = true },

            // Productivity (not distracting by default)
            new AppCatalogEntity { Id = "chrome", PackageName = "com.android.chrome", Label = "Chrome", Category = "Productivity", IsDistracting = false },
            new AppCatalogEntity { Id = "edge", PackageName = "com.microsoft.edge", Label = "Edge", Category = "Productivity", IsDistracting = false },
            new AppCatalogEntity { Id = "firefox", PackageName = "org.mozilla.firefox", Label = "Firefox", Category = "Productivity", IsDistracting = false },
            new AppCatalogEntity { Id = "vscode", PackageName = "com.microsoft.vscode", Label = "VS Code", Category = "Productivity", IsDistracting = false },
            new AppCatalogEntity { Id = "notion", PackageName = "notion.id", Label = "Notion", Category = "Productivity", IsDistracting = false },
            new AppCatalogEntity { Id = "obsidian", PackageName = "md.obsidian", Label = "Obsidian", Category = "Productivity", IsDistracting = false },
            new AppCatalogEntity { Id = "onenote", PackageName = "com.microsoft.office.onenote", Label = "OneNote", Category = "Productivity", IsDistracting = false },
            new AppCatalogEntity { Id = "google-drive", PackageName = "com.google.android.apps.docs", Label = "Google Drive", Category = "Productivity", IsDistracting = false },
            new AppCatalogEntity { Id = "google-docs", PackageName = "com.google.android.apps.docs.editors.docs", Label = "Google Docs", Category = "Productivity", IsDistracting = false },

            // Utilities
            new AppCatalogEntity { Id = "calculator", PackageName = "com.android.calculator2", Label = "Calculator", Category = "Utilities", IsDistracting = false },
            new AppCatalogEntity { Id = "calendar", PackageName = "com.android.calendar", Label = "Calendar", Category = "Utilities", IsDistracting = false },
            new AppCatalogEntity { Id = "clock", PackageName = "com.android.deskclock", Label = "Clock", Category = "Utilities", IsDistracting = false },
            new AppCatalogEntity { Id = "files", PackageName = "com.google.android.apps.nbu.files", Label = "Files by Google", Category = "Utilities", IsDistracting = false }
        };

        modelBuilder.Entity<AppCatalogEntity>().HasData(apps);
    }

    private static void SeedWebsiteCatalog(ModelBuilder modelBuilder)
    {
        var websites = new List<WebsiteCatalogEntity>
        {
            // Social Media
            new WebsiteCatalogEntity { Id = "instagram-web", Domain = "instagram.com", Label = "Instagram", Category = "Social", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "facebook-web", Domain = "facebook.com", Label = "Facebook", Category = "Social", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "twitter-web", Domain = "x.com", Label = "X (Twitter)", Category = "Social", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "twitter-old", Domain = "twitter.com", Label = "Twitter (legacy)", Category = "Social", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "linkedin-web", Domain = "linkedin.com", Label = "LinkedIn", Category = "Social", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "reddit-web", Domain = "reddit.com", Label = "Reddit", Category = "Social", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "pinterest-web", Domain = "pinterest.com", Label = "Pinterest", Category = "Social", IsDistracting = true },

            // Entertainment
            new WebsiteCatalogEntity { Id = "youtube-web", Domain = "youtube.com", Label = "YouTube", Category = "Entertainment", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "youtu-be", Domain = "youtu.be", Label = "YouTube Short Links", Category = "Entertainment", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "netflix-web", Domain = "netflix.com", Label = "Netflix", Category = "Entertainment", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "twitch-web", Domain = "twitch.tv", Label = "Twitch", Category = "Entertainment", IsDistracting = true },

            // Shopping
            new WebsiteCatalogEntity { Id = "amazon-web", Domain = "amazon.in", Label = "Amazon India", Category = "Shopping", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "amazon-com", Domain = "amazon.com", Label = "Amazon.com", Category = "Shopping", IsDistracting = true },
            new WebsiteCatalogEntity { Id = "flipkart-web", Domain = "flipkart.com", Label = "Flipkart", Category = "Shopping", IsDistracting = true },

            // Educational (not distracting)
            new WebsiteCatalogEntity { Id = "ncert", Domain = "ncert.nic.in", Label = "NCERT", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "khan-academy", Domain = "khanacademy.org", Label = "Khan Academy", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "coursera", Domain = "coursera.org", Label = "Coursera", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "edx", Domain = "edx.org", Label = "edX", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "mit-ocw", Domain = "ocw.mit.edu", Label = "MIT OpenCourseWare", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "physics-stack", Domain = "physics.stackexchange.com", Label = "Physics Stack Exchange", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "math-stack", Domain = "math.stackexchange.com", Label = "Mathematics Stack Exchange", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "chemistry-stack", Domain = "chemistry.stackexchange.com", Label = "Chemistry Stack Exchange", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "biology-stack", Domain = "biology.stackexchange.com", Label = "Biology Stack Exchange", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "stackoverflow", Domain = "stackoverflow.com", Label = "Stack Overflow", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "github", Domain = "github.com", Label = "GitHub", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "wikipedia", Domain = "wikipedia.org", Label = "Wikipedia", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "wolfram-alpha", Domain = "wolframalpha.com", Label = "Wolfram Alpha", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "desmos", Domain = "desmos.com", Label = "Desmos", Category = "Education", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "geogebra", Domain = "geogebra.org", Label = "GeoGebra", Category = "Education", IsDistracting = false },

            // Productivity
            new WebsiteCatalogEntity { Id = "notion-web", Domain = "notion.so", Label = "Notion", Category = "Productivity", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "obsidian-web", Domain = "obsidian.md", Label = "Obsidian", Category = "Productivity", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "google-drive-web", Domain = "drive.google.com", Label = "Google Drive", Category = "Productivity", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "google-docs-web", Domain = "docs.google.com", Label = "Google Docs", Category = "Productivity", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "google-sheets-web", Domain = "sheets.google.com", Label = "Google Sheets", Category = "Productivity", IsDistracting = false },
            new WebsiteCatalogEntity { Id = "microsoft-online", Domain = "office.com", Label = "Microsoft 365", Category = "Productivity", IsDistracting = false }
        };

        modelBuilder.Entity<WebsiteCatalogEntity>().HasData(websites);
    }

    private static void SeedStudyQuotes(ModelBuilder modelBuilder)
    {
        var quotes = new List<StudyQuoteEntity>
        {
            new StudyQuoteEntity { Id = "q1", Text = "The expert in anything was once a beginner.", Author = "Helen Hayes", Category = "Motivation" },
            new StudyQuoteEntity { Id = "q2", Text = "Success is the sum of small efforts, repeated day in and day out.", Author = "Robert Collier", Category = "Consistency" },
            new StudyQuoteEntity { Id = "q3", Text = "Don't watch the clock; do what it does. Keep going.", Author = "Sam Levenson", Category = "Focus" },
            new StudyQuoteEntity { Id = "q4", Text = "The future belongs to those who prepare for it today.", Author = "Malcolm X", Category = "Future" },
            new StudyQuoteEntity { Id = "q5", Text = "Study while others are sleeping; work while others are loafing; prepare while others are playing; and dream while others are wishing.", Author = "William Arthur Ward", Category = "Discipline" },
            new StudyQuoteEntity { Id = "q6", Text = "The only way to learn mathematics is to do mathematics.", Author = "Paul Halmos", Category = "Mathematics" },
            new StudyQuoteEntity { Id = "q7", Text = "Physics is the science of how things work. Understanding it changes how you see the world.", Category = "Physics" },
            new StudyQuoteEntity { Id = "q8", Text = "Chemistry is the study of matter, but I prefer to think of it as the study of change.", Category = "Chemistry" },
            new StudyQuoteEntity { Id = "q9", Text = "Biology is the study of life. Every cell tells a story.", Category = "Biology" },
            new StudyQuoteEntity { Id = "q10", Text = "The beautiful thing about learning is that no one can take it away from you.", Author = "B.B. King", Category = "Learning" },
            new StudyQuoteEntity { Id = "q11", Text = "Discipline is the bridge between goals and accomplishment.", Author = "Jim Rohn", Category = "Discipline" },
            new StudyQuoteEntity { Id = "q12", Text = "Your focus determines your reality.", Author = "Qui-Gon Jinn", Category = "Focus" },
            new StudyQuoteEntity { Id = "q13", Text = "Little by little, a little becomes a lot.", Author = "Tanzanian Proverb", Category = "Progress" },
            new StudyQuoteEntity { Id = "q14", Text = "The capacity to learn is a gift; the ability to learn is a skill; the willingness to learn is a choice.", Author = "Brian Herbert", Category = "Learning" },
            new StudyQuoteEntity { Id = "q15", Text = "Strive for progress, not perfection.", Category = "Progress" },
            new StudyQuoteEntity { Id = "q16", Text = "You don't have to be great to start, but you have to start to be great.", Author = "Zig Ziglar", Category = "Starting" },
            new StudyQuoteEntity { Id = "q17", Text = "The secret of getting ahead is getting started.", Author = "Mark Twain", Category = "Starting" },
            new StudyQuoteEntity { Id = "q18", Text = "It always seems impossible until it's done.", Author = "Nelson Mandela", Category = "Perseverance" },
            new StudyQuoteEntity { Id = "q19", Text = "Believe you can and you're halfway there.", Author = "Theodore Roosevelt", Category = "Belief" },
            new StudyQuoteEntity { Id = "q20", Text = "The harder you work for something, the greater you'll feel when you achieve it.", Category = "Reward" }
        };

        modelBuilder.Entity<StudyQuoteEntity>().HasData(quotes);
    }

    private static void SeedDefaultSettings(ModelBuilder modelBuilder)
    {
        var settings = new List<SettingsEntity>
        {
            new SettingsEntity { Key = "theme", ValueJson = "\"system\"" },
            new SettingsEntity { Key = "break_config", ValueJson = JsonSerializer.Serialize(new BreakConfig()) },
            new SettingsEntity { Key = "block_policy", ValueJson = JsonSerializer.Serialize(FocusFlow.Core.Domain.Services.BlockPolicy.GetDefaultConfig()) },
            new SettingsEntity { Key = "focus_sound_enabled", ValueJson = "true" },
            new SettingsEntity { Key = "break_sound_enabled", ValueJson = "true" },
            new SettingsEntity { Key = "keep_screen_on", ValueJson = "true" },
            new SettingsEntity { Key = "auto_start_breaks", ValueJson = "false" },
            new SettingsEntity { Key = "show_floating_timer", ValueJson = "true" },
            new SettingsEntity { Key = "floating_timer_position", ValueJson = "{\"x\":100,\"y\":100}" },
            new SettingsEntity { Key = "enable_system_tray", ValueJson = "true" },
            new SettingsEntity { Key = "minimize_to_tray", ValueJson = "true" },
            new SettingsEntity { Key = "close_to_tray", ValueJson = "true" },
            new SettingsEntity { Key = "ai_provider_active", ValueJson = "null" },
            new SettingsEntity { Key = "enable_cloud_sync", ValueJson = "false" },
            new SettingsEntity { Key = "enable_lan_sync", ValueJson = "false" },
            new SettingsEntity { Key = "backup_auto", ValueJson = "false" },
            new SettingsEntity { Key = "backup_frequency_days", ValueJson = "7" },
            new SettingsEntity { Key = "default_session_duration", ValueJson = "50" },
            new SettingsEntity { Key = "default_break_short", ValueJson = "5" },
            new SettingsEntity { Key = "default_break_long", ValueJson = "15" },
            new SettingsEntity { Key = "tasks_per_short_break", ValueJson = "1" },
            new SettingsEntity { Key = "tasks_per_long_break", ValueJson = "3" },
            new SettingsEntity { Key = "enable_long_break", ValueJson = "true" },
            new SettingsEntity { Key = "session_prep_enabled", ValueJson = "true" },
            new SettingsEntity { Key = "session_summary_enabled", ValueJson = "true" },
            new SettingsEntity { Key = "strict_shield_enabled", ValueJson = "false" },
            new SettingsEntity { Key = "strict_shield_password_hash", ValueJson = "null" },
            new SettingsEntity { Key = "blocked_apps", ValueJson = "[]" },
            new SettingsEntity { Key = "allowed_apps", ValueJson = "[]" },
            new SettingsEntity { Key = "youtube_allowlist", ValueJson = "[]" },
            new SettingsEntity { Key = "enable_browser_extension", ValueJson = "true" },
            new SettingsEntity { Key = "timezone", ValueJson = "\"Asia/Kolkata\"" },
            new SettingsEntity { Key = "language", ValueJson = "\"en-IN\"" },
            new SettingsEntity { Key = "date_format", ValueJson = "\"dd/MM/yyyy\"" },
            new SettingsEntity { Key = "time_format_24h", ValueJson = "true" }
        };

        modelBuilder.Entity<SettingsEntity>().HasData(settings);
    }
}