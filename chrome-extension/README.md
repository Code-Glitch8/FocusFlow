# FocusFlow Chrome Extension

A Manifest V3 Chrome side-panel companion built from the **Android** implementation in `Code-Glitch8/FocusFlow`. The Windows application is intentionally out of scope.

## What is included

- **Today dashboard:** daily tasks, completion counts, streak, subject time, chapter progress, quick-start planning and dashboard shortcuts.
- **Focus sessions:** Focus 25, open-ended and custom sessions; task checklist; pause/resume; strict early-finish confirmation; earned short/long breaks; notifications and session reflections.
- **Tasks:** create, edit, complete, carry forward, dismiss carry-over reminders, attach subjects/chapters, estimate duration and manage subtasks.
- **Calendar:** month view, editable events, goals, holiday markers, IST handling and the repository's school/PW timetable template.
- **Stats and history:** focused-time totals, daily history, streak, recent chart, session history and reflections.
- **Website shield:** block/allow domain lists, block-all-except-allowed mode, break overrides, YouTube Shorts controls, optional YouTube Home-feed redirection and full-site blocking.
- **Subjects, chapters, widgets and presets:** local subject catalogue, Class 11 chapter seeds, reusable session shortcuts, dashboard cards and backup/restore.
- **AI providers:** local FocusFlow parser, FreeLLMAPI-compatible gateway, OpenAI, OpenAI-compatible APIs, Gemini and OpenRouter. Provider keys remain in this browser's local extension storage.
- **Google sign-in (optional):** users can continue locally or connect the same Google account used by Android. The Google OAuth token is exchanged for a Firebase Auth session so Firestore sees the same Firebase UID as the Android app.

## Load in Chrome

1. Extract this folder somewhere permanent on your computer.
2. Open `chrome://extensions` and turn on **Developer mode**.
3. Select **Load unpacked** and choose this `chrome-extension` folder.
4. Open the FocusFlow toolbar icon to show the side panel. Chrome 114 or newer is required.
5. The first run offers **Continue without signing in** or **Continue with Google**.

The extension can be used locally before any Google/Firebase setup. Google sign-in and Android cloud sync become available after the three project values below are configured and Google sign-in is enabled in the existing Firebase project.

## Configure Google sign-in and Android cloud sync

The Android source currently authenticates with Google through Credential Manager and Firebase Authentication. The Firestore rules authorise each user's documents by `request.auth.uid`. A Google access token by itself is not accepted by those existing rules, so this extension exchanges the Google credential at Firebase Auth's `accounts:signInWithIdp` endpoint and uses the returned Firebase ID token for Firestore. The sign-in button remains **Continue with Google**; Firebase is the compatibility bridge for the existing Android data.

### 1. Configure Firebase

1. Open the Firebase project used by the Android app.
2. Copy the project's **Web API Key** and **Project ID** from Project settings.
3. In `lib/config.js`, replace `YOUR_FIREBASE_WEB_API_KEY` and `YOUR_FIREBASE_PROJECT_ID`.
4. Keep the database ID already present in that file. It is the custom Firestore database ID currently referenced by this repository.
5. In Firebase Authentication, enable the Google provider. Ensure `localhost` is an authorised domain if the project requires it for the Identity Toolkit exchange.

No Firebase project ID or Web API key was committed in the repository inspected for this extension, so these values must come from the project owner/Firebase console. Do not guess them.

### 2. Configure the Chrome OAuth client

1. Load the unpacked extension first.
2. On `chrome://extensions`, copy the extension ID shown on its card.
3. In the Google Cloud project associated with the Firebase project, create an OAuth 2.0 client for a **Chrome Extension** and enter that extension ID as the application ID.
4. Copy the resulting client ID into `manifest.json`, replacing `YOUR_CHROME_EXTENSION_OAUTH_CLIENT_ID.apps.googleusercontent.com`.
5. Reload the extension on `chrome://extensions`.
6. Sign in to the Chrome browser profile with the same Google account used in FocusFlow Android, then select **Continue with Google** in the extension.

`chrome.identity.getAuthToken()` uses the Google identity available to the signed-in Chrome profile and the OAuth scopes declared in the manifest. If the intended Google account is not the Chrome profile's signed-in account, switch the Chrome profile/account before authenticating.

### 3. Verify sync

After sign-in, the extension pulls and pushes the Android-compatible Firestore collections. Use **Settings → Google account & Android sync → Sync now** to run another sync. The supported collection contract is documented in `FEATURE_PARITY.md`.

## AI provider setup

Open **Settings → Manage AI providers**. Configure one of the supported providers, test the connection, and select it as the active planner. The FreeLLMAPI default points to `http://localhost:3001/v1`; the local gateway must be running and allow requests from the extension origin (CORS). OpenAI, Gemini and OpenRouter require the appropriate API key. These keys are stored in `chrome.storage.local` on this Chrome profile and are not included in exports to Firestore.

## Website shielding permissions

The extension requests broad optional `http://*/*` and `https://*/*` host access because a website blocker must observe top-level navigation across the sites the user chooses to shield. Chrome presents a permission prompt. Without granting it, FocusFlow's planner and timer still work, but general website blocking cannot intercept navigation. YouTube page controls also require access to YouTube.

The shield only controls websites opened in this Chrome profile. It cannot use Android's AccessibilityService to block native Android apps, nor can it block Windows desktop applications.

## Tests

Run from this directory:

```bash
npm run check
npm test
```

The check validates the Manifest V3 JSON and parses all JavaScript files. The unit tests cover IST calendar helpers, month grids, selected Indian holidays, the school/PW timetable, goal scheduling, task parsing, earned breaks, elapsed-time calculations, site-rule decisions and focus streak calculations.

## Important platform differences

This is a browser companion, not a repackaged Android APK. Chrome side-panel shortcuts replace Android launcher widgets; the speech API is browser-provided and is not guaranteed to work offline; website shielding does not block other apps. Android and Chrome use the same Google/Firebase account for the existing shared Firestore collections. The detailed feature mapping is in `FEATURE_PARITY.md`.
