# FocusFlow Chrome Extension — Google Account & Cross-Device Sync Setup

FocusFlow Android phones and the FocusFlow Chrome extension both authenticate with **Google** against the same Firebase project (`gen-lang-client-0450354945`), sharing the exact same Firestore database ID:

`ai-studio-android-appbuild-572a192f-eca2-411b-8655-433437a539d7`

Local Wi-Fi / LAN pairing and TCP snapshot transfers have been completely removed from Android. Signing in with the same Google/Gmail account on two Android phones and in Chrome keeps your entire workspace synchronized automatically.

## 1. Pre-configured Firebase values

`chrome-extension/lib/config.js` contains the client-side Firebase web configuration for this project:
- `firebaseProjectId`: `gen-lang-client-0450354945`
- `firebaseApiKey`: configured in `chrome-extension/lib/config.js`
- `firestoreDatabaseId`: `ai-studio-android-appbuild-572a192f-eca2-411b-8655-433437a539d7`

Android uses a separate `app/google-services.json` file. That file is not present in this repository; see [FIREBASE_AUTH_AND_SYNC_SETUP.md](FIREBASE_AUTH_AND_SYNC_SETUP.md) for the Android and GitHub Actions setup.

Ensure **Google** is enabled under Firebase Console → Authentication → Sign-in method.

## 2. Configure the Chrome Extension OAuth Client (One Step Required)

Because Chrome Extension OAuth client IDs are bound by Google Cloud Console to your local unpacked extension ID:

1. Open `chrome://extensions`, enable **Developer mode**, and click **Load unpacked** → select the `chrome-extension/` folder.
2. Copy the **Extension ID** shown on the loaded FocusFlow card.
3. In Google Cloud Console for project `gen-lang-client-0450354945`, go to **APIs & Services → Credentials → Create Credentials → OAuth client ID** → Application type: **Chrome Extension**, and paste your extension ID.
4. Copy the generated Client ID and paste it into `chrome-extension/manifest.json` replacing `YOUR_CHROME_EXTENSION_OAUTH_CLIENT_ID.apps.googleusercontent.com`.
5. Reload the extension in `chrome://extensions`, open the side panel, and click **Continue with Google**.

## 3. Synced data across Android phones & Chrome

All 10 isolated per-user Firestore subcollections sync bi-directionally (including creates, updates, and deletes):
- `studyTasks` (including daily to-dos, carryover dismissal, subtasks, and completion timestamps)
- `focusSessions` (including `sessionTasks` and AI reflection summaries/providers)
- `calendarEvents` & `studyGoals`
- `dashboardWidgets` (icons, accents, sizes, modes, durations, preset tasks, sort order, enabled state)
- `subjects` & `chapters` (including Class 11 catalogue, custom subjects/chapters, and 1–5 confidence ratings)
- `presets` (reusable session templates)
- `shieldRules` (scoped by `platform`: Android app packages & Chrome domains coexist without overwriting each other)
- `preferences/workspace` (theme, strict default, YouTube Shorts / Home Feed / full blocking toggles, earned break milestones)
