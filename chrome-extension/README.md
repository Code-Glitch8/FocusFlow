# FocusFlow Chrome Extension

A Manifest V3 Chrome side-panel companion with full feature parity and real-time Google-account sync alongside FocusFlow Android phones.

## Features

- **Google-Account Cloud Sync:** One-tap **Continue with Google** connects the Chrome extension to the exact same Firestore workspace (`users/{uid}/...`) used across your Android phones. All tasks, subtasks, sessions, reflections, calendar events, goals, widgets, subjects, chapters, confidence stars, presets, break rules, and preferences stay in sync.
- **Today Dashboard & Quick Study Start:** Daily greeting, stats summary, quick dictate/text planner with AI extraction, red **"You left this out"** carryover alerts, synced shortcut widgets, and recent session reflections.
- **Today's To-Do & Carryover System:** Dictate daily tasks (`optional` duration unless stated), launch 1-tap **▶ Focus** on any task, manage subtasks, and carry forward or dismiss unfinished previous-day tasks highlighted in red.
- **Focus Mode & Earned Breaks:** Focus 25, Open-ended, Custom sessions, Saved Presets, editable active duration, pause/resume, strict exit confirmation (`STOP`), background alarm notifications, and task-earned short/long breaks.
- **Interactive Study Calendar:** Full-size month view that splits on tap to show day details and expands back to full size when the selected date is tapped again. Includes Indian holidays, School (Mon–Fri 07:00–15:00) & PW Live (Mon–Sat 16:00–20:30) templates, 1h school buffer & 45m post-PW buffer (21:15+ scheduling), "+1d" rescheduling, Off Day toggle, and natural-language goal distribution.
- **Stats, Subjects & Widgets:** Daily (7D), Weekly (4W), and Monthly (30D) focus charts, subject time bars, custom subject/chapter management with 1–5 star confidence ratings, and full dashboard widget customization.
- **Website Shield & AI Providers:** Domain blocklist/allowlist (`platform: "CHROME"`), block-all-except-allowed, YouTube Shorts & Home Feed guard, break-time shielding, plus FreeLLMAPI routing presets (`auto`, `auto:fast`, `auto:smart`, `auto:reliable`), OpenAI, Gemini, and OpenRouter.

## Setup in Chrome

1. Open `chrome://extensions`, turn on **Developer mode**, and click **Load unpacked** on this `chrome-extension/` folder.
2. Firebase keys are already pre-filled in `lib/config.js` from `google-services.json` (`gen-lang-client-0450354945`).
3. Create a **Chrome Extension** OAuth 2.0 client ID in Google Cloud Console for your extension ID and put it into `manifest.json` → `oauth2.client_id`.
4. Reload the extension and sign in with the same Google account as your Android phones.

## Verification

```bash
npm run check
npm test
```
