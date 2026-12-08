# Android → Chrome Feature Parity & Sync Contract

All core FocusFlow features share a unified cloud workspace under `users/{uid}` using Firebase Auth (Google Sign-In only) and Cloud Firestore database `ai-studio-android-appbuild-572a192f-eca2-411b-8655-433437a539d7`.

## Feature Parity Matrix

| Android Feature | Chrome Companion Status | Synced via Firestore |
|---|---|---|
| Google Sign-In across phones & browser | **Implemented** (`chrome.identity` → Firebase Auth) | Yes (`users/{uid}`) |
| Today Dashboard, Quick Start & Quotes | **Implemented** (Side-panel dashboard) | Yes |
| Today's To-Do Dictate & Red Carryover Alerts | **Implemented** (`You left this out` + 1-tap Focus) | Yes (`studyTasks`) |
| Task Subtasks, Subject/Chapter & Optional Time | **Implemented** | Yes (`subtasks[]`, `estimatedMinutes`) |
| Focus 25, Open-ended, Custom, Presets & Duration Edit | **Implemented** (`chrome.alarms` background timer) | Yes (`focusSessions`, `presets`) |
| Session Checklist, Earned Breaks & AI Reflection | **Implemented** | Yes (`sessionTasks`, `summaryText`) |
| Full/Half Toggle Calendar, Holidays & +1d Reschedule | **Implemented** (Tap selected date twice to expand) | Yes (`calendarEvents`) |
| PW 45m Rest Buffer (21:15+) & School 1h Buffer Planner | **Implemented** (`calendar.js`) | Yes (`studyGoals`, `calendarEvents`) |
| Stats (7D / 4W / 30D Charts, Subject Time, Streak) | **Implemented** | Derived from synced sessions & tasks |
| Subjects, Class 11 Chapters & 1–5 Confidence Stars | **Implemented** | Yes (`subjects`, `chapters`) |
| Dashboard Shortcuts / Widgets Customization & Order | **Implemented** | Yes (`dashboardWidgets` + `presetTasks`) |
| FreeLLMAPI (`auto`, `:fast`, `:smart`, `:reliable`), Gemini, OpenAI | **Implemented** | Keys kept strictly local per device |
| Shield Rules (YouTube Shorts/Home/Full, Block/Allow) | **Implemented for Browser URLs** | `shieldRules` (`platform = "CHROME"`) + `preferences/workspace` |
| Native Android App Blocking / Launcher Home Widgets | **Platform-Adapted** (Browser navigation shield & Side panel widgets) | Shield preferences & widget definitions synced |

## Synchronized Firestore Collections

- `users/{uid}`
- `users/{uid}/studyTasks/task_{localId}`
- `users/{uid}/focusSessions/session_{localId}`
- `users/{uid}/calendarEvents/event_{localId}`
- `users/{uid}/studyGoals/goal_{localId}`
- `users/{uid}/dashboardWidgets/widget_{localId}`
- `users/{uid}/subjects/subj_{localId}`
- `users/{uid}/chapters/chap_{localId}`
- `users/{uid}/presets/preset_{localId}`
- `users/{uid}/shieldRules/{chrome_b_*|chrome_a_*|android_b_*|android_a_*}`
- `users/{uid}/preferences/workspace`
