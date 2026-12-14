# FocusFlow ESP8266 Focus Clock

A Wi-Fi desk clock for FocusFlow, built around a NodeMCU ESP8266, a 16x2 I2C LCD, and one ordinary push button.

## What it does

- Keeps the date and 24-hour clock on LCD row 1.
- Shows `RELAX TIME` when there is no active session.
- Shows an open-ended stopwatch when a session is started from the ESP8266 button.
- Mirrors a FocusFlow phone session on the LCD:
  - `OPEN_ENDED`: counts up like a stopwatch.
  - `TIMED`: counts down from the planned duration.
- The same physical button stops either type of active session.
- A button-started session is written to the user's normal FocusFlow `focusSessions` collection, so it appears in Android History and Statistics through the app's existing Firestore listener.
- The ESP8266 persists its active/pending session and Firebase device identity in LittleFS.
- A completed session is only displayed as `SESSION SAVED` after Firestore accepts its write. Failed writes remain pending; the first retry is after 10 minutes and later retries are every 20 minutes.
- Phone START/STOP commands are read from a paired Firestore command document. The ESP8266 writes its last command acknowledgement and online status back to its paired device document.

## Hardware and wiring

### Parts

- NodeMCU ESP8266 development board (ESP-12E/ESP-12F)
- 16x2 LCD with a 4-pin I2C backpack
- One normally-open momentary push button
- Jumper wires
- USB power supply

### Wiring

| LCD / button | NodeMCU ESP8266 |
|---|---|
| LCD GND | GND |
| LCD VCC | 3V3 only if the LCD/backpack is specified to work at 3.3V |
| LCD SDA | D2 (GPIO4) |
| LCD SCL | D1 (GPIO5) |
| Button terminal 1 | D5 (GPIO14) |
| Button terminal 2 | GND |

The sketch enables the ESP8266's internal pull-up on D5, so no external button resistor is required.

**I2C voltage warning:** many I2C backpacks pull SDA/SCL up to their VCC rail. If the LCD needs 5V, do not connect its 5V-pulled SDA/SCL directly to the ESP8266. Use a bidirectional I2C logic-level shifter, or provide verified 3.3V pull-ups and confirm that the LCD/backpack itself operates at that voltage. ESP8266 GPIO pins are not 5V tolerant.

The I2C address is set to `0x27`. If your backpack uses `0x3F`, change `LCD_I2C_ADDRESS` near the top of `FocusClock.ino`.

## Arduino IDE setup

1. Install the ESP8266 board package in Arduino IDE and select **NodeMCU 1.0 (ESP-12E Module)**.
2. Install these libraries using Library Manager:
   - `LiquidCrystal_I2C`
   - `ArduinoJson` version 6.x
3. Open `FocusClock.ino`.
4. Edit the Wi-Fi and Firebase settings at the top of the sketch:
   - `WIFI_SSID`
   - `WIFI_PASSWORD`
   - `FIREBASE_API_KEY`
   - `FIREBASE_PROJECT_ID`
   - `FIRESTORE_DATABASE_ID`
5. Upload the sketch and open Serial Monitor at **115200 baud**.

Use the `current_key` from your private `google-services.json` as `FIREBASE_API_KEY`. The project ID and database ID are already filled in for this FocusFlow repository. Do not commit your filled-in sketch or any generated device token/refresh token to a public repository.

## Firebase setup and pairing

The ESP8266 uses Firebase **Anonymous Authentication**. This is a separate device identity; it does not use or store your Google account password.

1. Open Firebase Console for the FocusFlow project.
2. Go to **Authentication → Sign-in method** and enable **Anonymous**.
3. Make sure the Firestore database selected by the app is the database ID configured in this sketch.
4. Deploy the repository's updated `firestore.rules` to that same Firestore database. The rules restrict device access to the UID that the signed-in FocusFlow owner paired.
5. Flash the sketch. On its first successful online boot, the ESP8266 creates an anonymous Firebase identity and prints its UID in Serial Monitor.
6. In the Android app, open **Settings → ESP8266 Focus Clock**, paste that full UID, and tap **Pair clock**.
7. Keep the ESP8266 connected to Wi-Fi. It discovers the owner mapping from Firestore and starts polling phone commands.

The phone and clock do not need to be on the same local Wi-Fi network at the same moment; both need internet access to reach the paired Firebase project. The ESP8266 must be configured with a Wi-Fi network that has internet access.

If the ESP's flash is erased, its saved anonymous refresh token and UID are lost. It will create a new UID; unpair the old device in FocusFlow and pair the new UID.

## How the sync works

### Phone → clock

When the user starts a FocusFlow session, Android first syncs its regular focus-session document and tags it with the paired `sourceDeviceId`. It then writes a `START` command with the session ID, mode, label, start time, and planned minutes (only for timed sessions).

The ESP polls the paired `commands/current` document. Timed sessions count down; open-ended sessions count up. When the user stops a session in FocusFlow, Android updates the session and publishes a `STOP` command.

### Clock → phone

When the physical button is pressed while idle, the ESP creates an `OPEN_ENDED` focus-session document with a stable local ID and its device UID as `sourceDeviceId`. Pressing the button again completes that same document. Android's existing real-time `focusSessions` listener imports it into Room, History, and Statistics.

When the button stops a phone-started session, the ESP is allowed to complete only the session whose document contains its paired `sourceDeviceId`. It cannot modify unrelated focus sessions.

### Retry and acknowledgement

- The ESP writes the session to Firestore immediately when possible.
- If the request fails, it keeps the session in LittleFS.
- It retries after 10 minutes, then every 20 minutes until acknowledged.
- HTTP success is treated as the server acknowledgement; the ESP updates its paired device document with `lastAckCommandId` and `lastSeenAt`.
- A phone `STOP` command is already committed by FocusFlow before it is published, so the ESP can show `SESSION SAVED` after receiving and acknowledging that command.

The firmware stores one current session/pending save, matching FocusFlow's single-active-session model.

## Security notes

- Anonymous Authentication must be enabled for this feature.
- The Firestore rules are essential. Do not replace them with public read/write rules.
- The Firebase web API key identifies the project; it is not a substitute for authentication. The ESP uses an anonymous UID and an expiring ID token.
- This starter sketch currently calls `setInsecure()` on the ESP8266 TLS client. HTTPS traffic is encrypted, but the server certificate is not validated. This is a prototype limitation: before using it on an untrusted network or for long-term deployment, replace `setInsecure()` with a maintained Google Trust Services CA trust anchor via BearSSL.
- Keep your Wi-Fi password and device refresh token out of Git. The refresh token is stored only in the ESP8266's LittleFS filesystem.

## Display states

| State | LCD row 2 |
|---|---|
| Idle | `RELAX TIME` |
| Open focus | `FOCUS HH:MM:SS` |
| Timed focus | `LEFT HH:MM:SS` |
| Upload waiting | `SAVE PENDING` |
| Server acknowledged | `SESSION SAVED` |

Row 1 always shows the local date and 24-hour time.
