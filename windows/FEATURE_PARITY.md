# FocusFlow Windows - Feature Parity Audit

This document tracks feature parity between the Android FocusFlow app and the Windows desktop recreation. Every feature from the Android codebase must be implemented.

---

## 1. Core Domain Logic

### 1.1 Session Clock & Timing
- [ ] **SessionClock.computeSnapshot** - Calculate focus elapsed, break elapsed, remaining time
- [ ] **SessionClock.computeExactEndedAt** - Compute exact end time with overshoot handling
- [ ] **SessionClock.formatClock** - Format milliseconds to HH:MM:SS or MM:SS
- [ ] **SessionClock.formatMinutesCompact** - Format minutes to compact string (e.g., "1h 30m")

### 1.2 Earned Break Calculator
- [ ] **EarnedBreakCalculator** - Break calculation logic:
  - 1 completed task → 5 min short break
  - 3 completed tasks → 15 min long break
  - Long break takes priority when both eligible
  - Break eligibility resets after break taken
  - Configurable thresholds via BreakConfig

### 1.3 Study Plan Parser (NLP)
- [ ] **StudyPlanParser.parseLocal** - Parse study plans into tasks with subject/chapter matching
- [ ] **StudyPlanParser.parseDailyTodos** - Parse daily to-dos with optional time estimates
- [ ] **StudyPlanParser.estimateMinutes** - Estimate minutes from natural language (hours, mins, questions, pages)
- [ ] **StudyPlanParser.matchSubject** - Match clause to subject via keywords
- [ ] **StudyPlanParser.matchChapter** - Fuzzy match clause to chapter
- [ ] **StudyPlanParser.buildSubtasksIfLong** - Auto-generate subtasks for tasks ≥45 min
- [ ] Keyword maps for: Mathematics, Physics, Chemistry, Biology, Computer Science, English, History

### 1.4 Study Calendar Engine
- [ ] **StudyCalendarEngine.generateSchedule** - Generate daily schedule with:
  - School hours: 07:00-15:00 Mon-Fri
  - PW hours: 16:00-20:30 Mon-Sat
  - Buffers: 15 min between blocks, 30 min lunch
- [ ] **StudyCalendarEngine.getIndianHolidays** - National (3) + Gazetted (14) holidays for current year
- [ ] **StudyCalendarEngine.planWithAI** - AI-assisted daily planning
- [ ] **StudyCalendarEngine.getUpcomingEvents** - Fetch upcoming calendar events
- [ ] Timezone: Asia/Kolkata
- [ ] RecurringClass support (School, PW, Custom)

### 1.5 Study Stats Calculator
- [ ] **StudyStatsCalculator.compute** - Comprehensive stats:
  - Total focus minutes, today, last 7 days
  - Completed/open tasks (session + standalone)
  - Streak days (≥60 min/day)
  - Daily/weekly/monthly charts
  - Subject breakdown
  - Chapter progress (week/total minutes, done/open tasks)
  - Top 4 chapters this week

### 1.6 Block Policy (App/Website Shield)
- [ ] **BlockPolicy** - App blocking logic:
  - Block modes: ALL, SELECTED, EXCEPT_WHITELIST
  - YouTube handling: allow specific channels/playlists
  - Essential packages whitelist (system apps)
  - Browser extension integration via native messaging
  - Blocked apps list with package names
  - Allowed apps list (exceptions)

---

## 2. Data Layer (Entities)

### 2.1 Core Entities (from Entities.kt)
- [ ] **SubjectEntity** - id, name, color, icon, order, isBuiltIn, createdAt
- [ ] **ChapterEntity** - id, subjectId, name, order, targetMinutes, isBuiltIn
- [ ] **StudyTaskEntity** - id, title, subjectId, chapterId, estimatedMinutes, status, createdAt, completedAt, order, origin, parentTaskId, isSubtask
- [ ] **SubtaskEntity** - id, taskId, title, completed, order
- [ ] **FocusSessionEntity** - id, startedAt, endedAt, plannedDurationMinutes, status, breakMsCompleted, breakStartedAt, breakEndsAt, totalBreakMinutes, breakConfigJson, sessionType, isOpenEnded
- [ ] **SessionChapterEntity** - id, sessionId, subjectId, chapterId
- [ ] **SessionTaskEntity** - id, sessionId, taskId, chapterId, completed, completedAt
- [ ] **PresetEntity** - id, name, durationMinutes, isOpenEnded, subjectIdsJson, blockedAppsJson, breakConfigJson, isDefault, createdAt
- [ ] **BlockedAppEntity** - id, packageName, label, isSystemApp
- [ ] **AllowedAppEntity** - id, packageName, label
- [ ] **BreakConfigEntity** - id, shortBreakMinutes, longBreakMinutes, tasksForShortBreak, tasksForLongBreak, enableLongBreak
- [ ] **SessionSummaryEntity** - id, sessionId, summaryText, providerUsed, createdAt
- [ ] **DashboardWidgetEntity** - id, type, configJson, isEnabled, order
- [ ] **StudyGoalEntity** - id, subjectId, chapterId, targetMinutes, period, startDate, endDate, isActive
- [ ] **CalendarEventEntity** - id, title, startAt, endAt, type, subjectId, chapterId, recurrenceRule, isAllDay
- [ ] **RecurringClassEntity** - id, name, type, daysOfWeek, startTime, endTime, subjectId, color

### 2.2 Seed Data (from SeedData.kt)
- [ ] **Built-in Subjects** (7): Mathematics, Physics, Chemistry, Biology, Computer Science, English, History
- [ ] **Class 11 Chapters**:
  - Mathematics (14 chapters)
  - Physics (14 chapters)
  - Chemistry (9 chapters)
- [ ] **Default Widgets** (6): Focus Timer, Today's Progress, Streak, Upcoming Sessions, Subject Breakdown, Quick Actions
- [ ] **App Catalog** (30 apps with package names for blocking)
- [ ] **Study Quotes** (12 motivational quotes)

---

## 3. AI Provider System

### 3.1 Provider Types
- [ ] **FIREBASE_AI** - Built-in Gemini (no API key needed)
- [ ] **FREE_LLM_API** - Local FreeLLMAPI at http://localhost:3001/v1
  - Routing modes: auto, auto:fast, auto:smart, auto:reliable
  - Model resolution via x-freellmapi-model header
- [ ] **OPENAI** - OpenAI API
- [ ] **GEMINI** - Google Gemini API
- [ ] **OPENROUTER** - OpenRouter API
- [ ] **OPENAI_COMPATIBLE** - Custom OpenAI-compatible endpoints

### 3.2 AI Service Features
- [ ] **StudyAiService.extractTasks** - Extract study tasks from plan with grounding
- [ ] **StudyAiService.extractDailyTodos** - Extract daily to-dos from voice/text
- [ ] **StudyAiService.generateSessionSummary** - AI session summaries
- [ ] **StudyAiService.testProviderConnection** - Test provider connectivity
- [ ] **StudyAiService.fetchAvailableModels** - Fetch model lists per provider
- [ ] **OpenAiCompatHelper** - Base URL resolution, model resolution, JSON extraction
- [ ] **FreeLlmApiDefaults** - Default URL, routing models
- [ ] Response format handling (JSON schema for structured, text for summaries)
- [ ] Fallback models for Firebase AI (gemini-4-hydrogen → gemini-3.5-flash-lite)
- [ ] Timeout handling (60s for extraction, 25/35s for daily todos)

### 3.3 AI Grounding
- [ ] **AiGrounding.keepGrounded** - Filter AI tasks to only match student's plan/subjects
- [ ] **AiGrounding.numbersMatchFacts** - Verify summary numbers match facts

---

## 4. WPF UI Screens

### 4.1 Main Navigation
- [ ] **Home/Dashboard** - Overview with widgets, quick actions, today's focus
- [ ] **Calendar** - Monthly/weekly view with Indian holidays, School/PW schedules
- [ ] **Tasks** - Task management with subjects, chapters, subtasks
- [ ] **Focus** - Session preparation, active session, floating timer
- [ ] **Statistics** - Charts, streaks, subject breakdown, chapter progress
- [ ] **Settings** - All configuration sections
- [ ] **Subjects** - Subject/chapter management
- [ ] **Widgets** - Dashboard widget configuration
- [ ] **SessionPrep** - Pre-session configuration
- [ ] **SessionSummary** - Post-session review with AI summary
- [ ] **History** - Session history with filters
- [ ] **Blocking** - App/website shield configuration
- [ ] **AI/Voice** - AI provider setup, voice input
- [ ] **Backup** - Backup/restore, cloud sync, LAN sync

### 4.2 Session Preparation & Presets
- [ ] Preset selection (timed vs open-ended)
- [ ] Duration picker (5-480 minutes)
- [ ] Subject/chapter selection for session
- [ ] Blocked apps configuration per session
- [ ] Break configuration (short/long break thresholds)
- [ ] Default preset support

### 4.3 Active Focus Session
- [ ] Full-screen focus mode with always-on-top
- [ ] Large timer display (HH:MM:SS)
- [ ] Circular progress ring
- [ ] Pause/resume/end controls
- [ ] Break overlay with countdown
- [ ] Task list with completion toggles
- [ ] Earned break notification
- [ ] Strict shield enforcement

### 4.4 Floating Timer
- [ ] Always-on-top compact timer window
- [ ] Draggable position (persisted)
- [ ] Click-through option
- [ ] Shows focus time / break time
- [ ] Mini controls (pause/resume)

### 4.5 Widgets System
- [ ] Focus Timer widget
- [ ] Today's Progress widget
- [ ] Streak widget
- [ ] Upcoming Sessions widget
- [ ] Subject Breakdown widget
- [ ] Quick Actions widget
- [ ] Widget enable/disable, reorder
- [ ] Persistent layout

### 4.6 Theming & Animations
- [ ] Dark / Light / System theme
- [ ] Plus Jakarta Sans font (UI)
- [ ] JetBrains Mono font (monospace/timer)
- [ ] Smooth transitions (200-300ms)
- [ ] Accent color customization
- [ ] High contrast support

---

## 5. Background Services

### 5.1 System Tray
- [ ] Tray icon with context menu
- [ ] Show/hide main window
- [ ] Quick start session
- [ ] Pause/resume current session
- [ ] Show floating timer
- [ ] Exit application

### 5.2 Process Monitoring (App Shield)
- [ ] Monitor running processes
- [ ] Detect blocked apps (by package/executable name)
- [ ] Enforce block policy (close/minimize/hide)
- [ ] YouTube allowlist enforcement (URL pattern matching)
- [ ] Essential apps whitelist (never blocked)
- [ ] Low CPU polling (1-2 second intervals)

### 5.3 Native Messaging Host
- [ ] Chrome/Edge extension communication
- [ ] Standard input/output JSON messaging
- [ ] Register via registry (HKCU\Software\Google\Chrome\NativeMessagingHosts)
- [ ] Handle tab URL checking for YouTube allowlist
- [ ] Block/allow navigation responses

### 5.4 Notifications
- [ ] Windows toast notifications
- [ ] Session complete notification
- [ ] Break reminder notification
- [ ] Earned break notification
- [ ] Daily goal notification
- [ ] Action buttons on toasts

---

## 6. Sync & Backup

### 6.1 Firebase Cloud Sync
- [ ] Firebase Authentication (email/password, Google)
- [ ] Firestore database sync
- [ ] Conflict resolution (last-write-wins with timestamp)
- [ ] Offline-first with local SQLite
- [ ] Sync status indicator
- [ ] Selective sync (settings, sessions, tasks, subjects)

### 6.2 LAN Sync
- [ ] Local network discovery (mDNS/bonjour)
- [ ] Peer-to-peer sync via WebSocket/TCP
- [ ] Conflict resolution
- [ ] Encryption (AES-256)
- [ ] Pairing via QR code or code

### 6.3 Backup/Restore
- [ ] Export to encrypted .focusflow file (AES-256)
- [ ] Import from .focusflow file
- [ ] Auto-backup schedule (daily/weekly)
- [ ] Backup to cloud (OneDrive/Google Drive optional)
- [ ] Version migration support

---

## 7. Browser Extension (Manifest V3)

### 7.1 Extension Features
- [ ] declarativeNetRequest for URL blocking
- [ ] Content scripts for YouTube allowlist
- [ ] Native messaging host connection
- [ ] Popup UI for quick toggle
- [ ] Options page for configuration
- [ ] Sync blocked/allowed lists with desktop app

### 7.2 Native Messaging Protocol
- [ ] `checkUrl` - Verify if URL should be blocked
- [ ] `getPolicy` - Fetch current block policy
- [ ] `reportActivity` - Report browsing activity
- [ ] Message format: {type, payload, requestId}

---

## 8. Voice Input

### 8.1 Speech Recognition
- [ ] Windows Speech Recognition API
- [ ] Continuous dictation mode
- [ ] Voice commands: "start session", "pause", "resume", "end session"
- [ ] Voice-to-task parsing (integrate with StudyPlanParser.parseDailyTodos)
- [ ] Microphone permission handling

---

## 9. Installer & Distribution

### 9.1 Self-Contained Executable
- [ ] **FocusFlow.exe** - Single-file, self-contained, trimmed
- [ ] Target: win-x64, .NET 10
- [ ] Output: `artifacts/windows/FocusFlow.exe`
- [ ] No .NET runtime dependency

### 9.2 Installer (Inno Setup / MSIX)
- [ ] Install to Program Files
- [ ] Start Menu shortcut
- [ ] Desktop shortcut (optional)
- [ ] Register native messaging host
- [ ] Register firewall exception
- [ ] Auto-start with Windows (optional)
- [ ] Uninstaller

---

## 10. Testing

### 10.1 Unit Tests
- [ ] SessionClock tests
- [ ] EarnedBreakCalculator tests
- [ ] StudyPlanParser tests
- [ ] StudyCalendarEngine tests
- [ ] StudyStatsCalculator tests
- [ ] BlockPolicy tests
- [ ] AI Provider tests (mocked)

### 10.2 Integration Tests
- [ ] SQLite/EF Core persistence
- [ ] Firebase sync
- [ ] Native messaging host
- [ ] Process monitoring
- [ ] Backup/restore

---

## Implementation Priority Order

1. **Project Setup** - Solution, projects, NuGet packages
2. **Core Domain** - Port all Kotlin domain logic to C#
3. **Data Layer** - EF Core entities, DbContext, seed data, migrations
4. **AI Provider System** - FreeLLMAPI, Firebase AI, OpenAI-compatible
5. **WPF UI** - MVVM, navigation, all screens
6. **Background Services** - Tray, process monitor, native messaging
7. **Browser Extension** - Manifest V3, native messaging
8. **Sync/Backup** - Firebase, LAN, backup/restore
9. **Installer** - Self-contained exe + Inno Setup
10. **Tests** - Unit + integration
11. **Polish** - Animations, theming, accessibility

---

## Notes

- All timestamps in Android are epoch milliseconds (Long) → C# `long` / `DateTimeOffset`
- Android Room → EF Core with SQLite
- Android Flow/LiveData → C# `IAsyncEnumerable` / `INotifyPropertyChanged` / ReactiveUI
- Kotlin Coroutines → C# `async/await` / `Task`
- Android Context → WPF `Application.Current` / `Dispatcher`
- Timezone: Always use `TimeZoneInfo.FindSystemTimeZoneById("India Standard Time")`
- Fonts: Embed Plus Jakarta Sans and JetBrains Mono as application resources