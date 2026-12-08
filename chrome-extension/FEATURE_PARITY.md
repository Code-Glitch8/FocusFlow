# Android → Chrome feature parity

**Scope:** Android code under `app/src/main/java/com/example/`. The Windows version is not used as a specification and is not modified by this extension.

Legend: **Implemented** = available in the Chrome extension; **Adapted** = a browser-native alternative or reduced implementation; **Not portable** = depends on Android OS/device capabilities and cannot run in a Chrome extension.

| Android feature area | Chrome implementation | Status / notes |
|---|---|---|
| Home dashboard | Today dashboard with daily counts, quick study start, focus shortcuts, subject time and chapter completion | Adapted to side panel |
| Google account sign-in | Continue with Google through `chrome.identity`; Google access token is exchanged for Firebase Auth ID/refresh tokens | Implemented after Firebase + OAuth configuration |
| Cloud workspace | Mirrors Android task, focus-session, calendar-event, study-goal and supported preference documents | Adapted; same Firebase UID and Firestore rules |
| Task management | Create/edit/complete/delete, carry-forward, carry-over reminder dismissal, subject/chapter, estimated time and subtasks | Implemented locally; Firestore schema does not include subtasks |
| Voice/AI task entry | Browser speech dictation plus local parser and configurable AI task extraction | Adapted; browser speech is not guaranteed offline |
| Focus modes | Focus 25, custom timed and open-ended sessions | Implemented |
| Session checklist | Session tasks, task completion, pause/resume and completion state | Implemented locally |
| Earned breaks | Configurable short/long milestones, long-break priority, timer and manual early-end | Implemented |
| Strict mode | Requires typing `STOP` to confirm ending; strict website rules apply inside Chrome | Adapted; cannot prevent Android system controls or desktop task switching |
| Background timer | `chrome.alarms` plus service-worker restoration and notifications | Adapted; Chrome/device sleep may delay alarms, so timer state is recalculated from timestamps |
| Study calendar | Month view, add/edit/delete events, holiday markers, date-specific events and IST date/time conversion | Implemented with a smaller static holiday catalogue |
| School/PW timetable | School Mon–Fri 07:00–15:00 and PW Mon–Sat 16:00–20:30 template | Adapted as recurring display template; not an Android timetable-service port |
| AI calendar planner | Deterministic workload/day-off phrase parser and goal distribution | Partial; not the full Android AI scheduling engine |
| Study goals | Create workload goals, distribute daily targets and update completed amount | Adapted; schedule slots are generated after the PW rest buffer |
| Statistics | Total/today focus, completed tasks, streak and recent daily chart | Partial; does not reproduce every Android weekly/monthly analytics view |
| Session history | Completed/abandoned sessions, elapsed time and optional AI reflection | Implemented |
| Subjects and chapters | Editable subject list and chapter catalogue seeded with Class 11 Math/Physics/Chemistry | Implemented locally |
| Android home-screen widgets | Dashboard shortcuts and configurable cards inside the side panel | Adapted; Chrome cannot create Android launcher widgets |
| Website/app blocking | URL/domain blocklist, allowlist, block-all-except-allowed, YouTube site blocking, Shorts and Home-feed controls | Adapted to websites in Chrome only |
| Android AccessibilityService blocking | No native app blocking | Not portable to Chrome extension |
| Offline voice engine | Chrome speech-recognition API where available | Not equivalent; offline recognition is not guaranteed |
| AI provider configuration | FreeLLMAPI-compatible, OpenAI, OpenAI-compatible, Gemini and OpenRouter endpoints | Adapted; Android Firebase AI Logic/App Check is not reused directly |
| Backup/restore | Import/export complete local extension workspace as JSON | Implemented |
| Wi-Fi/LAN pairing | Removed from Android; devices use the same Google account and Firebase Cloud Firestore workspace | Google-account cloud sync; no local pairing codes or peer discovery |
| Floating assistant bubble | No OS-level floating overlay | Not portable to a Chrome side panel |

## Firestore compatibility contract

The extension uses the same signed-in Firebase UID and the same custom database ID already referenced in the Android repository. The following paths are mapped to the current Android document field names:

- `users/{uid}/studyTasks/task_{localId}`
- `users/{uid}/focusSessions/session_{localId}`
- `users/{uid}/calendarEvents/event_{localId}`
- `users/{uid}/studyGoals/goal_{localId}`
- `users/{uid}/preferences/workspace`

User profile metadata is stored at `users/{uid}`. The existing Android-compatible collections sync tasks, focus sessions, calendar events, study goals and supported preferences. Subjects, chapter catalogues, task subtasks, presets, widgets and detailed shield configuration remain local because the existing Android Firestore schema does not currently define shared collections for them.

The extension creates its own high-range numeric local IDs for its records to reduce collisions with ordinary Android Room auto-increment IDs. This is a collision-avoidance measure, not a guarantee against every possible pre-existing ID range.

## Deliberate exclusions

- No files or code in `windows/` are used or changed.
- The Android native blocking service is not simulated or falsely represented as system-wide blocking.
- No Firebase or Google project identifiers were invented. Authentication is disabled until project-specific values are configured.
