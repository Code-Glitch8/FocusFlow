# FocusFlow Firebase Authentication and Cloud Sync Setup

This repository contains a native Android app and a Chrome extension. It does not currently contain an iOS project.

## Firebase project used by both clients

- Firebase project: `gen-lang-client-0450354945`
- Firestore database: `ai-studio-android-appbuild-572a192f-eca2-411b-8655-433437a539d7`
- Android application ID: `com.aistudio.focusflow.k7m2xp`

Both clients store data under `users/{Firebase Auth UID}`. Android and Chrome must sign in to Firebase with the same Google account so that both clients receive the same Firebase UID.

## Android: required configuration

The repository intentionally does not store `app/google-services.json`. The Android Google sign-in code reads the generated `default_web_client_id` resource, and Firebase Auth needs the Android app configuration at runtime. A successful Gradle build without this file only proves that the source compiles; it does not prove that Google sign-in works.

1. Open the Firebase project above in Firebase Console.
2. In Project settings, add or verify an Android app with package name `com.aistudio.focusflow.k7m2xp`.
3. Add the SHA-1 and SHA-256 fingerprints for the debug signing key used for local testing and for the release signing key used for distribution. A mismatch between the installed APK's signing certificate and the registered fingerprints can break Google sign-in.
4. In Firebase Authentication, enable the **Google** provider.
5. Download the Android `google-services.json` for this exact package name and place it at `app/google-services.json` (not in the repository).
6. Confirm that the file contains a Web application OAuth client. The Google Services Gradle plugin should generate the `default_web_client_id` string from it.
7. Rebuild, install, and test Google sign-in on a real Android device.

If the sign-in button is disabled and the app displays a Firebase/OAuth setup message, the generated Android configuration or Web OAuth client is still missing.

## GitHub Actions configuration

The APK workflow can compile without Firebase credentials, but those APKs are not configured for Google sign-in. To build an APK with Firebase Android configuration in GitHub Actions:

1. Convert the valid `google-services.json` file to a single-line Base64 value locally.
2. In the GitHub repository, add an Actions secret named `GOOGLE_SERVICES_JSON_BASE64` with that value.
3. The workflow must decode the secret to `app/google-services.json` before Gradle runs. Do not commit the JSON file or its Base64 contents.

Never put service-account private keys, private OAuth client secrets, signing keys, or passwords in the source repository.

## Chrome extension: required OAuth client

The extension uses `chrome.identity.getAuthToken()`. Its `manifest.json` therefore needs a Google OAuth client of application type **Chrome Extension**, registered against the exact Chrome extension ID.

1. Load the `chrome-extension/` directory using `chrome://extensions` with Developer mode enabled.
2. Copy the extension ID displayed by Chrome.
3. In the same Google Cloud project, create an OAuth client with application type **Chrome Extension** and register that exact extension ID.
4. Replace the `YOUR_CHROME_EXTENSION_OAUTH_CLIENT_ID.apps.googleusercontent.com` placeholder in `chrome-extension/manifest.json` with the generated client ID.
5. Reload the extension and test its **Continue with Google** action.

The extension ID can change when the unpacked extension is loaded from a different location. Register the ID for the location/profile that will actually be used.

## What should sync

The Android and extension clients share the same user-scoped Firestore documents for tasks, focus sessions, calendar events, study goals, dashboard widgets, subjects, chapters, presets, shield rules, and workspace preferences. Firestore rules restrict reads and writes to the authenticated user's own UID.

## Verification checklist

- Sign in on Android device A and note the Google account being used.
- Sign in on Android device B with the same Google account.
- Create a test task on A and verify it appears on B; edit it on B and verify the change returns to A.
- Repeat with a calendar event and a dashboard widget.
- Sign in to Chrome with the same Google account and verify the same task and workspace are visible.
- Sign out and verify that the next account cannot see the previous account's workspace.

The repository's automated tests validate local behavior and the Firestore rules test suite; they do not replace this real-device, real-account integration check.
