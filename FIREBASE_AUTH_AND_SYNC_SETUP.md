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
3. Create one stable debug keystore for the APKs produced by GitHub Actions (instructions below), and register its SHA-1 and SHA-256 fingerprints on this Firebase Android app. Also register the release signing certificate fingerprints if you distribute a separately signed release APK.
4. In Firebase Authentication, enable the **Google** provider.
5. Download the Android `google-services.json` for this exact package name and place it at `app/google-services.json` locally (not in the repository).
6. Confirm that the file contains a Web application OAuth client. The Google Services Gradle plugin should generate the `default_web_client_id` string from it.
7. Rebuild, install, and test Google sign-in on a real Android device.

If the sign-in button is disabled and the app displays a Firebase/OAuth setup message, the generated Android configuration or Web OAuth client is still missing.

## GitHub Actions configuration

The APK workflow can compile without Firebase credentials, but those APKs are not configured for Google sign-in. To build an APK with Firebase Android configuration in GitHub Actions:

1. Convert the valid `google-services.json` file to a single-line Base64 value locally and add it as the Actions secret `GOOGLE_SERVICES_JSON_BASE64`.
2. Generate a stable debug keystore using the commands below, convert it to Base64, and add it as the Actions secret `FOCUSFLOW_DEBUG_KEYSTORE_BASE64`.
3. The workflow decodes both secrets before Gradle runs, checks the Android package in the Firebase JSON, verifies the keystore alias/password, and prints the signing certificate SHA-1/SHA-256 fingerprints in the workflow log.
4. Register those exact SHA fingerprints in Firebase Project settings for the Android app, then download a fresh `google-services.json` so its Android OAuth configuration is up to date.

### Create the stable CI debug keystore on Windows

Run these commands in PowerShell from a private local folder (not inside the Git repository):

```powershell
keytool -genkeypair -v -keystore .\focusflow-debug.keystore -storepass android -alias androiddebugkey -keypass android -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=FocusFlow Debug,O=FocusFlow,C=IN"

keytool -list -v -keystore .\focusflow-debug.keystore -storepass android -alias androiddebugkey | Select-String -Pattern "SHA1:|SHA256:"

$bytes = [System.IO.File]::ReadAllBytes(".\focusflow-debug.keystore")
[Convert]::ToBase64String($bytes) | Set-Clipboard
```

Paste the clipboard value into the GitHub Actions secret `FOCUSFLOW_DEBUG_KEYSTORE_BASE64`. Keep the keystore file and Base64 value private. The CI workflow expects the alias `androiddebugkey` and password `android`; do not change those without updating the Gradle signing configuration and workflow.

When `FOCUSFLOW_DEBUG_KEYSTORE_BASE64` is absent, CI can still build an APK, but it uses a temporary key and Google Sign-In fingerprints will not remain stable between builds.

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

## ESP8266 Focus Clock pairing

The repository now includes a NodeMCU ESP8266 Focus Clock in `hardware/focus-clock-esp8266/`. It uses the same Firestore project/database as the Android app.

### Enable device authentication

1. In Firebase Console, open **Authentication → Sign-in method**.
2. Enable **Anonymous** sign-in. Google sign-in remains enabled for normal Android users.
3. Do not disable Firestore security rules. Deploy the updated root `firestore.rules` to the configured Firestore database:
   ```powershell
   firebase deploy --only firestore:rules
   ```
   Run this from the repository root after selecting the FocusFlow Firebase project in Firebase CLI.

### Configure and pair the ESP8266

1. Open `hardware/focus-clock-esp8266/FocusClock.ino` in Arduino IDE.
2. Install `LiquidCrystal_I2C` and ArduinoJson 6.x; select **NodeMCU 1.0 (ESP-12E Module)**.
3. Fill in the Wi-Fi name/password and copy `current_key` from your private `app/google-services.json` into `FIREBASE_API_KEY`. Do not commit your filled-in sketch or device token.
4. Upload the sketch. Open Serial Monitor at 115200 baud and copy the anonymous Firebase UID it prints.
5. In Android FocusFlow, open **Settings → ESP8266 Focus Clock**, paste the UID, and tap **Pair clock**.

The device's anonymous UID is persisted in LittleFS. If you erase the ESP flash, it will create a new UID and must be paired again.

### Sync behavior

- Android publishes START commands with session ID, mode, start time, and planned duration. Open-ended sessions count up on the LCD; timed sessions count down.
- Android publishes STOP after it has saved the completed session.
- The ESP8266 physical button starts an open-ended session while idle and stops the current phone- or clock-started session while active.
- Clock-started sessions are stored under the existing `users/{uid}/focusSessions` path, so the Android app's real-time focus-session listener imports them into local history and statistics.
- The ESP acknowledges commands and records device presence on its paired device document.
- Failed clock uploads remain in LittleFS; the device retries after 10 minutes and then every 20 minutes until Firestore accepts the session.

For pin wiring, LCD I2C voltage precautions, firmware configuration, and the REST protocol, see `hardware/focus-clock-esp8266/README.md`.

**Hardware security note:** the current starter firmware encrypts HTTPS traffic but uses ESP8266 `setInsecure()`, so it does not validate the server certificate. Replace it with a maintained Google Trust Services CA trust anchor before routine use on an untrusted network.
