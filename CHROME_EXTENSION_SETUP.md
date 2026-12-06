# FocusFlow Chrome Extension — Google Account Setup

The Android app and Chrome extension must authenticate against the **same Firebase project**. Google is the only sign-in provider exposed by FocusFlow; Firebase Authentication exchanges the Google OAuth credential for a Firebase user session. The Firebase UID is the identity used by the existing Firestore rules and data paths.

## 1. Values required from the existing Firebase project

The current repository does not include `google-services.json`, the Firebase Web API key, or a Chrome OAuth client ID. Do not invent these values.

From Firebase Console → Project settings → General, copy:
- **Web API Key** — used by Firebase Authentication's Identity Toolkit and Secure Token REST endpoints.
- **Project ID** — used to address the Firebase project.

From Firebase Console → Authentication → Sign-in method, ensure **Google** is enabled.

## 2. Create a Chrome OAuth client

In Google Cloud Console for the same project, configure the OAuth consent screen if it is not already configured. Create an OAuth client of type **Chrome Extension**, register the extension ID that Chrome assigns to the installed extension, and copy the resulting client ID.

The extension ID must stay the same between development and installed builds. For unpacked development, load the same extracted extension folder in `chrome://extensions` and use the ID shown there. Do not change or remove the manifest `key` after distributing the extension if a fixed key is configured.

## 3. Configure the extension

In the Chrome extension source:
- Set `oauth2.client_id` in `manifest.json` to the Chrome Extension OAuth client ID.
- Set `firebaseApiKey` and `firebaseProjectId` in `lib/config.js`.
- Keep `firestoreDatabaseId` aligned with the Android database ID:
  `ai-studio-android-appbuild-572a192f-eca2-411b-8655-433437a539d7`.

Reload the unpacked extension after editing the manifest. Then open the FocusFlow side panel and select **Continue with Google**. The Google account selected in the Chrome browser profile must be the same account used in the Android app. A Gmail website session alone does not necessarily mean Chrome's browser profile is signed in.

## 4. Shared account and supported cloud data

The extension exchanges the Google OAuth access token with Firebase Authentication using provider `google.com`, then uses the returned Firebase ID token for Firestore. This is designed to produce the same Firebase UID as Android when both use the same Firebase project and Google account.

The existing Android Firestore schema currently syncs:
- study tasks,
- focus sessions,
- calendar events,
- study goals,
- user profile and selected workspace preferences.

The existing Android schema does not currently upload every local item (for example, all subject/chapter catalog data, presets, widget layouts, subtasks, and shield lists). Those should not be presented as cross-device synced unless the Firestore schema and both clients are expanded together.

## 5. Android sync

The Android Backup & Data page now exposes **Google account cloud sync** and a manual **Sync now** action. The same signed-in Google account is used automatically during cloud sync. Local Wi-Fi peer discovery, pairing codes, and TCP snapshot transfers have been removed.

## 6. Security notes

- Never commit a service-account JSON file or private key.
- Firebase Web API keys and OAuth client IDs are project identifiers intended for client apps, but should still be restricted/configured appropriately in Google Cloud.
- Firestore authorization must continue to rely on authenticated Firebase UID checks. Do not replace the rules with public read/write access.
- If Google sign-in fails, first verify that Google is enabled in Firebase Authentication, the Chrome OAuth client is registered against the actual extension ID, the Firebase Web API key belongs to the same project, and the Chrome profile is signed in to the intended account.
