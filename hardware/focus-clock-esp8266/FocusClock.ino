/*
 * FocusFlow ESP8266 Desk Clock
 * Board: NodeMCU ESP8266 (ESP-12E / ESP-12F)
 * LCD: 16x2 I2C backpack, address 0x27 by default
 * Button: one normally-open push button between D5 and GND
 *
 * Libraries (Arduino Library Manager):
 *   - LiquidCrystal_I2C
 *   - ArduinoJson (6.x)
 *
 * Uses Firebase Anonymous Authentication + Firestore REST API.
 * Do not publish your API key/device data in a public repository.
 */

#include <ESP8266WiFi.h>
#include <ESP8266HTTPClient.h>
#include <WiFiClientSecure.h>
#include <Wire.h>
#include <LiquidCrystal_I2C.h>
#include <LittleFS.h>
#include <ArduinoJson.h>
#include <time.h>

// ------------------------- USER CONFIG -------------------------

const char* WIFI_SSID = "YOUR_WIFI_NAME";
const char* WIFI_PASSWORD = "YOUR_WIFI_PASSWORD";

// Copy projectId and current_key from your private app/google-services.json.
// Firebase Console > Authentication > Sign-in method: enable Anonymous.
const char* FIREBASE_API_KEY = "YOUR_FIREBASE_WEB_API_KEY";
const char* FIREBASE_PROJECT_ID = "gen-lang-client-0450354945";
const char* FIRESTORE_DATABASE_ID =
  "ai-studio-android-appbuild-572a192f-eca2-411b-8655-433437a539d7";

// India Standard Time. Change the offset if you are in another timezone.
const long GMT_OFFSET_SECONDS = 19800;
const int DAYLIGHT_OFFSET_SECONDS = 0;

// NodeMCU pins. I2C uses GPIO numbers; button uses NodeMCU D labels.
const uint8_t LCD_SDA_PIN = D2;   // GPIO4
const uint8_t LCD_SCL_PIN = D1;   // GPIO5
const uint8_t BUTTON_PIN = D5;    // GPIO14, button to GND
const uint8_t LCD_I2C_ADDRESS = 0x27;

// ----------------------------------------------------------------

LiquidCrystal_I2C lcd(LCD_I2C_ADDRESS, 16, 2);

const char* STATE_FILE = "/focus_state.json";
const unsigned long BUTTON_DEBOUNCE_MS = 45;
const unsigned long DISPLAY_REFRESH_MS = 250;
const unsigned long WIFI_RETRY_MS = 10000;
const unsigned long COMMAND_POLL_MS = 2500;
const unsigned long REGISTRY_POLL_MS = 7000;
const unsigned long PRESENCE_UPDATE_MS = 30000;
const unsigned long SUCCESS_MESSAGE_MS = 3000;
const unsigned long FIRST_RETRY_MS = 10UL * 60UL * 1000UL;
const unsigned long NEXT_RETRY_MS = 20UL * 60UL * 1000UL;

String deviceUid;
String ownerUid;
String idToken;
String refreshToken;
String lastCommandId;
unsigned long tokenRefreshAtMs = 0;

bool focusActive = false;
bool timedFocus = false;
bool remoteDocumentCreated = false;
bool deviceCreatedSession = false;
bool pendingCloudSave = false;
bool awaitingPhoneAck = false;
bool showSavedMessage = false;

String sessionDocumentId;
String sessionLabel = "Desk focus";
uint64_t sessionLocalId = 0;
uint64_t sessionStartedAtMs = 0;
uint64_t sessionEndedAtMs = 0;
uint32_t plannedDurationMinutes = 0;
uint32_t failedSaveAttempts = 0;
unsigned long lastSaveAttemptMs = 0;
unsigned long savedMessageStartedMs = 0;

unsigned long lastDisplayMs = 0;
unsigned long lastWifiAttemptMs = 0;
unsigned long lastCommandPollMs = 0;
unsigned long lastRegistryPollMs = 0;
unsigned long lastPresenceUpdateMs = 0;
unsigned long lastPhoneAckPollMs = 0;

bool lastRawButton = HIGH;
bool stableButton = HIGH;
unsigned long buttonChangedAtMs = 0;

// ------------------------- SMALL HELPERS -------------------------

String firestoreBaseUrl() {
  return String("https://firestore.googleapis.com/v1/projects/") +
    FIREBASE_PROJECT_ID + "/databases/" + FIRESTORE_DATABASE_ID + "/documents";
}

bool clockIsValid() {
  return time(nullptr) > 1700000000;
}

uint64_t epochMillis() {
  if (!clockIsValid()) return 0;
  return (uint64_t)time(nullptr) * 1000ULL;
}

String urlEncode(const String& input) {
  String out;
  const char* hex = "0123456789ABCDEF";
  for (size_t i = 0; i < input.length(); i++) {
    uint8_t c = (uint8_t)input[i];
    if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
        (c >= '0' && c <= '9') || c == '-' || c == '_' ||
        c == '.' || c == '~') {
      out += (char)c;
    } else {
      out += '%';
      out += hex[(c >> 4) & 0x0F];
      out += hex[c & 0x0F];
    }
  }
  return out;
}

String timestampFromMillis(uint64_t valueMs) {
  time_t seconds = (time_t)(valueMs / 1000ULL);
  struct tm tmUtc;
  if (!gmtime_r(&seconds, &tmUtc)) return "2020-01-01T00:00:00Z";

  char value[32];
  snprintf(
    value, sizeof(value),
    "%04d-%02d-%02dT%02d:%02d:%02d.%03luZ",
    tmUtc.tm_year + 1900, tmUtc.tm_mon + 1, tmUtc.tm_mday,
    tmUtc.tm_hour, tmUtc.tm_min, tmUtc.tm_sec,
    (unsigned long)(valueMs % 1000ULL)
  );
  return String(value);
}

void writePaddedLine(uint8_t row, const String& text) {
  lcd.setCursor(0, row);
  String clipped = text.substring(0, 16);
  lcd.print(clipped);
  for (int i = clipped.length(); i < 16; i++) lcd.print(' ');
}

String durationText(uint64_t seconds) {
  uint64_t h = seconds / 3600ULL;
  uint64_t m = (seconds % 3600ULL) / 60ULL;
  uint64_t s = seconds % 60ULL;
  char text[20];
  snprintf(
    text, sizeof(text), "%02llu:%02llu:%02llu",
    (unsigned long long)h,
    (unsigned long long)m,
    (unsigned long long)s
  );
  return String(text);
}

void renderDisplay() {
  char firstLine[20];

  if (clockIsValid()) {
    time_t now = time(nullptr);
    struct tm localTime;
    localtime_r(&now, &localTime);
    // Exactly 16 characters on a standard English locale: "Sun 13 Dec 20:58"
    strftime(firstLine, sizeof(firstLine), "%a %d %b %H:%M", &localTime);
  } else {
    strcpy(firstLine, "WiFi clock sync");
  }

  writePaddedLine(0, String(firstLine));

  if (showSavedMessage) {
    writePaddedLine(1, "  SESSION SAVED");
    return;
  }

  // Keep the timer visible while an active session waits for its initial upload.
  if (focusActive) {
    uint64_t elapsedSeconds = 0;
    uint64_t nowMs = epochMillis();
    if (nowMs >= sessionStartedAtMs) {
      elapsedSeconds = (nowMs - sessionStartedAtMs) / 1000ULL;
    }

    if (timedFocus) {
      uint64_t totalSeconds = (uint64_t)plannedDurationMinutes * 60ULL;
      uint64_t remaining = elapsedSeconds >= totalSeconds ? 0 : totalSeconds - elapsedSeconds;
      writePaddedLine(1, "LEFT " + durationText(remaining));
    } else {
      writePaddedLine(1, "FOCUS " + durationText(elapsedSeconds));
    }
    return;
  }

  if (pendingCloudSave || awaitingPhoneAck) {
    writePaddedLine(1, "  SAVE PENDING");
    return;
  }

  writePaddedLine(1, ownerUid.length() ? "   RELAX TIME" : "   PAIR IN APP");
}

// ------------------------- STATE STORAGE -------------------------

void savePersistentState() {
  DynamicJsonDocument doc(1536);
  doc["deviceUid"] = deviceUid;
  doc["refreshToken"] = refreshToken;
  doc["ownerUid"] = ownerUid;
  doc["lastCommandId"] = lastCommandId;
  doc["focusActive"] = focusActive;
  doc["timedFocus"] = timedFocus;
  doc["remoteDocumentCreated"] = remoteDocumentCreated;
  doc["deviceCreatedSession"] = deviceCreatedSession;
  doc["pendingCloudSave"] = pendingCloudSave;
  doc["awaitingPhoneAck"] = awaitingPhoneAck;
  doc["sessionDocumentId"] = sessionDocumentId;
  doc["sessionLabel"] = sessionLabel;
  doc["sessionLocalId"] = String((unsigned long long)sessionLocalId);
  doc["sessionStartedAtMs"] = String((unsigned long long)sessionStartedAtMs);
  doc["sessionEndedAtMs"] = String((unsigned long long)sessionEndedAtMs);
  doc["plannedDurationMinutes"] = plannedDurationMinutes;
  doc["failedSaveAttempts"] = failedSaveAttempts;

  File file = LittleFS.open(STATE_FILE, "w");
  if (!file) {
    Serial.println("Could not save state to LittleFS.");
    return;
  }
  serializeJson(doc, file);
  file.close();
}

void loadPersistentState() {
  if (!LittleFS.exists(STATE_FILE)) return;

  File file = LittleFS.open(STATE_FILE, "r");
  if (!file) return;

  DynamicJsonDocument doc(1536);
  DeserializationError error = deserializeJson(doc, file);
  file.close();
  if (error) {
    Serial.println("Saved state file is invalid; starting idle.");
    return;
  }

  deviceUid = doc["deviceUid"] | "";
  refreshToken = doc["refreshToken"] | "";
  ownerUid = doc["ownerUid"] | "";
  lastCommandId = doc["lastCommandId"] | "";
  focusActive = doc["focusActive"] | false;
  timedFocus = doc["timedFocus"] | false;
  remoteDocumentCreated = doc["remoteDocumentCreated"] | false;
  deviceCreatedSession = doc["deviceCreatedSession"] | false;
  pendingCloudSave = doc["pendingCloudSave"] | false;
  awaitingPhoneAck = doc["awaitingPhoneAck"] | false;
  sessionDocumentId = doc["sessionDocumentId"] | "";
  sessionLabel = doc["sessionLabel"] | "Desk focus";
  sessionLocalId = strtoull(
    String((const char*)(doc["sessionLocalId"] | "0")).c_str(), nullptr, 10
  );
  sessionStartedAtMs = strtoull(
    String((const char*)(doc["sessionStartedAtMs"] | "0")).c_str(), nullptr, 10
  );
  sessionEndedAtMs = strtoull(
    String((const char*)(doc["sessionEndedAtMs"] | "0")).c_str(), nullptr, 10
  );
  plannedDurationMinutes = doc["plannedDurationMinutes"] | 0;
  failedSaveAttempts = doc["failedSaveAttempts"] | 0;
}

// ------------------------- HTTPS / FIREBASE -------------------------

/*
 * Prototype transport uses TLS but skips server-certificate verification.
 * Before regular use, replace setInsecure() with a maintained Google Trust
 * Services CA certificate using BearSSL::X509List and client.setTrustAnchors().
 */
int httpsRequest(
  const String& method,
  const String& url,
  const String& body,
  String& response,
  bool useAuth = true
) {
  if (WiFi.status() != WL_CONNECTED) return -1;

  WiFiClientSecure client;
  client.setInsecure();

  HTTPClient http;
  http.setTimeout(12000);

  if (!http.begin(client, url)) return -2;

  http.addHeader("Content-Type", "application/json");
  if (useAuth && idToken.length()) {
    http.addHeader("Authorization", "Bearer " + idToken);
  }

  int code = -3;
  if (method == "GET") code = http.GET();
  else if (method == "POST") code = http.POST(body);
  else if (method == "PATCH") code = http.sendRequest("PATCH", body);
  else if (method == "DELETE") code = http.sendRequest("DELETE");

  response = http.getString();
  http.end();
  return code;
}

bool parseAuthResponse(const String& response) {
  DynamicJsonDocument doc(2048);
  if (deserializeJson(doc, response)) return false;

  idToken = doc["idToken"] | "";
  refreshToken = doc["refreshToken"] | "";
  String localId = doc["localId"] | "";
  long expiresIn = doc["expiresIn"] | 3600;

  if (!idToken.length() || !refreshToken.length() || !localId.length()) return false;

  if (!deviceUid.length()) {
    deviceUid = localId;
    Serial.println();
    Serial.println("FocusFlow ESP8266 device UID:");
    Serial.println(deviceUid);
    Serial.println("Enter this UID in FocusFlow > Settings > ESP8266 Focus Clock.");
  }

  tokenRefreshAtMs = millis() + (unsigned long)max(60L, expiresIn - 90L) * 1000UL;
  savePersistentState();
  return true;
}

bool signInAnonymously() {
  if (WiFi.status() != WL_CONNECTED || !strlen(FIREBASE_API_KEY) ||
      String(FIREBASE_API_KEY).startsWith("YOUR_")) return false;

  String response;
  String body = "{\"returnSecureToken\":true}";
  String url = String("https://identitytoolkit.googleapis.com/v1/accounts:signUp?key=")
    + FIREBASE_API_KEY;

  int code = httpsRequest("POST", url, body, response, false);
  if (code < 200 || code >= 300) {
    Serial.printf("Anonymous sign-in failed: HTTP %d\n", code);
    Serial.println(response);
    return false;
  }
  return parseAuthResponse(response);
}

String formEncode(const String& input) {
  return urlEncode(input);
}

bool refreshAuthToken() {
  if (!refreshToken.length() || WiFi.status() != WL_CONNECTED) return false;

  WiFiClientSecure client;
  client.setInsecure();
  HTTPClient http;
  http.setTimeout(12000);

  String url = String("https://securetoken.googleapis.com/v1/token?key=")
    + FIREBASE_API_KEY;
  if (!http.begin(client, url)) return false;

  http.addHeader("Content-Type", "application/x-www-form-urlencoded");
  String body = "grant_type=refresh_token&refresh_token=" + formEncode(refreshToken);
  int code = http.POST(body);
  String response = http.getString();
  http.end();

  if (code < 200 || code >= 300) {
    Serial.printf("Token refresh failed: HTTP %d\n", code);
    return false;
  }

  DynamicJsonDocument doc(2048);
  if (deserializeJson(doc, response)) return false;

  idToken = doc["id_token"] | "";
  refreshToken = doc["refresh_token"] | refreshToken;
  long expiresIn = String((const char*)(doc["expires_in"] | "3600")).toInt();
  tokenRefreshAtMs = millis() + (unsigned long)max(60L, expiresIn - 90L) * 1000UL;
  return idToken.length() > 0;
}

bool ensureAuthenticated() {
  if (idToken.length() && (long)(millis() - tokenRefreshAtMs) < 0) return true;
  if (refreshToken.length() && refreshAuthToken()) return true;

  // Never silently create a new anonymous UID for an already-paired clock.
  // That would orphan the pairing and could accidentally leave an old device authorized.
  if (deviceUid.length()) return false;

  idToken = "";
  refreshToken = "";
  return signInAnonymously();
}

// ------------------------- FIRESTORE VALUE HELPERS -------------------------

void addFsString(JsonObject fields, const char* name, const String& value) {
  fields.createNestedObject(name)["stringValue"] = value;
}

void addFsInteger(JsonObject fields, const char* name, uint64_t value) {
  fields.createNestedObject(name)["integerValue"] =
    String((unsigned long long)value);
}

void addFsBoolean(JsonObject fields, const char* name, bool value) {
  fields.createNestedObject(name)["booleanValue"] = value;
}

void addFsTimestamp(JsonObject fields, const char* name, uint64_t valueMs) {
  fields.createNestedObject(name)["timestampValue"] = timestampFromMillis(valueMs);
}

uint64_t readFsInteger(JsonVariantConst value) {
  if (value.is<JsonObjectConst>()) {
    String raw = value["integerValue"].as<String>();
    return strtoull(raw.c_str(), nullptr, 10);
  }
  return 0;
}

String readFsString(JsonVariantConst value) {
  if (value.is<JsonObjectConst>()) return value["stringValue"] | "";
  return "";
}

String registryUrl() {
  return firestoreBaseUrl() + "/deviceRegistry/" + deviceUid;
}

String deviceDocumentUrl() {
  return firestoreBaseUrl() + "/users/" + ownerUid +
    "/focusDevices/" + deviceUid;
}

String commandUrl() {
  return deviceDocumentUrl() + "/commands/current";
}

String focusSessionUrl() {
  return firestoreBaseUrl() + "/users/" + ownerUid +
    "/focusSessions/" + sessionDocumentId;
}

// ------------------------- DEVICE PAIRING -------------------------

bool refreshOwnerFromRegistry() {
  if (!deviceUid.length() || !ensureAuthenticated()) return false;

  String response;
  int code = httpsRequest("GET", registryUrl(), "", response);
  if (code == 404) {
    ownerUid = "";
    savePersistentState();
    return false;
  }
  if (code < 200 || code >= 300) return false;

  DynamicJsonDocument doc(2048);
  if (deserializeJson(doc, response)) return false;

  JsonObjectConst fields = doc["fields"].as<JsonObjectConst>();
  String claimedDevice = readFsString(fields["deviceId"]);
  String claimedOwner = readFsString(fields["ownerUid"]);
  bool enabled = fields["enabled"]["booleanValue"] | false;

  if (claimedDevice != deviceUid || !claimedOwner.length() || !enabled) {
    ownerUid = "";
    savePersistentState();
    return false;
  }

  ownerUid = claimedOwner;
  savePersistentState();
  return true;
}

void updateDevicePresence(bool online) {
  if (!ownerUid.length() || !clockIsValid() || !ensureAuthenticated()) return;

  DynamicJsonDocument body(1024);
  JsonObject fields = body.createNestedObject("fields");
  addFsString(fields, "deviceId", deviceUid);
  addFsBoolean(fields, "enabled", true);
  addFsBoolean(fields, "online", online);
  addFsString(fields, "lastAckCommandId", lastCommandId);
  addFsTimestamp(fields, "lastSeenAt", epochMillis());
  addFsTimestamp(fields, "updatedAt", epochMillis());

  String payload;
  serializeJson(body, payload);

  String url = deviceDocumentUrl() +
    "?updateMask.fieldPaths=online&updateMask.fieldPaths=lastAckCommandId"
    "&updateMask.fieldPaths=lastSeenAt&updateMask.fieldPaths=updatedAt";

  String response;
  httpsRequest("PATCH", url, payload, response);
}

// ------------------------- SESSION CLOUD SYNC -------------------------

String buildSessionDocumentBody() {
  DynamicJsonDocument body(2048);
  JsonObject fields = body.createNestedObject("fields");

  addFsInteger(fields, "localId", sessionLocalId);
  addFsString(fields, "label", sessionLabel);
  addFsString(fields, "mode", timedFocus ? "TIMED" : "OPEN_ENDED");
  addFsString(fields, "status", focusActive ? "ACTIVE" : "COMPLETED");
  if (timedFocus) addFsInteger(fields, "plannedDurationMinutes", plannedDurationMinutes);
  addFsInteger(fields, "startedAtMs", sessionStartedAtMs);
  if (!focusActive && sessionEndedAtMs) {
    addFsInteger(fields, "endedAtMs", sessionEndedAtMs);
  }
  addFsInteger(fields, "breakMsCompleted", 0);
  addFsBoolean(fields, "strictMode", true);
  addFsString(fields, "sourceDeviceId", deviceUid);
  addFsTimestamp(fields, "createdAt", sessionStartedAtMs);
  addFsTimestamp(fields, "updatedAt", epochMillis());
  if (!focusActive) addFsInteger(fields, "deviceRetryAtMs", epochMillis());

  String payload;
  serializeJson(body, payload);
  return payload;
}

bool existingSessionBelongsToThisDevice() {
  String response;
  int code = httpsRequest("GET", focusSessionUrl(), "", response);
  if (code < 200 || code >= 300) return false;

  DynamicJsonDocument doc(2048);
  if (deserializeJson(doc, response)) return false;
  JsonObjectConst fields = doc["fields"].as<JsonObjectConst>();

  return readFsString(fields["sourceDeviceId"]) == deviceUid &&
    readFsInteger(fields["localId"]) == sessionLocalId;
}

bool syncSessionDocument() {
  if (!ownerUid.length() || !sessionDocumentId.length() ||
      !ensureAuthenticated() || !clockIsValid()) return false;

  String payload = buildSessionDocumentBody();
  String response;

  if (!remoteDocumentCreated) {
    String url = firestoreBaseUrl() +
      "/users/" + ownerUid + "/focusSessions?documentId=" +
      urlEncode(sessionDocumentId);

    int code = httpsRequest("POST", url, payload, response);

    if (code >= 200 && code < 300) {
      remoteDocumentCreated = true;
      savePersistentState();
      return true;
    }

    // An earlier POST may have reached Firestore even if its response was lost.
    if (code == 409 && existingSessionBelongsToThisDevice()) {
      remoteDocumentCreated = true;
      savePersistentState();
      return true;
    }

    Serial.printf("Session create failed: HTTP %d\n", code);
    Serial.println(response);
    return false;
  }

  // The Android app created this document already, or the ESP created it earlier.
  String url = focusSessionUrl() +
    "?updateMask.fieldPaths=status&updateMask.fieldPaths=endedAtMs"
    "&updateMask.fieldPaths=updatedAt&updateMask.fieldPaths=deviceRetryAtMs";

  int code = httpsRequest("PATCH", url, payload, response);
  if (code >= 200 && code < 300) return true;

  Serial.printf("Session update failed: HTTP %d\n", code);
  Serial.println(response);
  return false;
}

bool checkPhoneSessionAcknowledgement() {
  if (!awaitingPhoneAck || !ownerUid.length() || !sessionDocumentId.length() ||
      !ensureAuthenticated()) return false;

  String response;
  int code = httpsRequest("GET", deviceDocumentUrl(), "", response);
  if (code < 200 || code >= 300) return false;

  DynamicJsonDocument doc(2048);
  if (deserializeJson(doc, response)) return false;
  JsonObjectConst fields = doc["fields"].as<JsonObjectConst>();
  String acknowledgedSession = readFsString(fields["lastSessionAckId"]);

  if (acknowledgedSession != sessionDocumentId) return false;

  awaitingPhoneAck = false;
  pendingCloudSave = false;
  failedSaveAttempts = 0;
  lastSaveAttemptMs = 0;
  savePersistentState();

  if (!focusActive) {
    showSavedMessage = true;
    savedMessageStartedMs = millis();
  }

  Serial.println("FocusFlow Android acknowledged the completed session.");
  return true;
}

bool nudgePhoneAppToRetryAcknowledgement() {
  if (!ownerUid.length() || !sessionDocumentId.length() ||
      !ensureAuthenticated() || !clockIsValid()) return false;

  DynamicJsonDocument body(512);
  JsonObject fields = body.createNestedObject("fields");
  addFsInteger(fields, "deviceRetryAtMs", epochMillis());
  addFsTimestamp(fields, "updatedAt", epochMillis());

  String payload;
  serializeJson(body, payload);

  String url = focusSessionUrl() +
    "?updateMask.fieldPaths=deviceRetryAtMs&updateMask.fieldPaths=updatedAt";
  String response;
  int code = httpsRequest("PATCH", url, payload, response);

  if (code >= 200 && code < 300) return true;
  Serial.printf("Phone acknowledgement retry nudge failed: HTTP %d\n", code);
  return false;
}

void attemptPendingSave(bool forceNow = false) {
  if ((!pendingCloudSave && !awaitingPhoneAck) || !ownerUid.length()) return;

  unsigned long now = millis();
  unsigned long retryDelay = failedSaveAttempts <= 1
    ? FIRST_RETRY_MS
    : NEXT_RETRY_MS;

  if (!forceNow && failedSaveAttempts > 0 &&
      (unsigned long)(now - lastSaveAttemptMs) < retryDelay) return;

  lastSaveAttemptMs = now;

  if (awaitingPhoneAck && !pendingCloudSave) {
    bool nudged = nudgePhoneAppToRetryAcknowledgement();
    failedSaveAttempts++;
    savePersistentState();

    if (nudged) checkPhoneSessionAcknowledgement();

    Serial.printf("Waiting for Android acknowledgement; retry count %lu\n",
      (unsigned long)failedSaveAttempts);
    return;
  }

  if (pendingCloudSave && syncSessionDocument()) {
    remoteDocumentCreated = true;
    pendingCloudSave = false;

    if (!focusActive) {
      // Firestore has the completed record. Keep it queued until the Android
      // app acknowledges that its real-time listener processed this session.
      awaitingPhoneAck = true;
      failedSaveAttempts = 1;
      lastSaveAttemptMs = millis();
      savePersistentState();
      checkPhoneSessionAcknowledgement();
      Serial.println("Cloud stored session; waiting for Android phone acknowledgement.");
    } else {
      awaitingPhoneAck = false;
      failedSaveAttempts = 0;
      lastSaveAttemptMs = 0;
      savePersistentState();
      Serial.println("Active focus session synced to Firestore.");
    }
    updateDevicePresence(true);
  } else if (pendingCloudSave) {
    failedSaveAttempts++;
    pendingCloudSave = true;
    savePersistentState();
    Serial.printf("Cloud save pending; retry count %lu\n",
      (unsigned long)failedSaveAttempts);
  }
}

// ------------------------- FOCUS SESSION CONTROL -------------------------

void beginPhoneSession(
  const String& documentId,
  uint64_t localId,
  const String& mode,
  const String& label,
  uint64_t startedAt,
  uint32_t minutes
) {
  sessionDocumentId = documentId;
  sessionLocalId = localId;
  sessionLabel = label.length() ? label.substring(0, 120) : "Focus session";
  sessionStartedAtMs = startedAt;
  sessionEndedAtMs = 0;
  timedFocus = (mode == "TIMED" && minutes > 0);
  plannedDurationMinutes = timedFocus ? minutes : 0;
  focusActive = true;
  remoteDocumentCreated = true;  // FocusFlow created this session before sending START.
  deviceCreatedSession = false;
  pendingCloudSave = false;
  awaitingPhoneAck = false;
  failedSaveAttempts = 0;
  showSavedMessage = false;
  savePersistentState();

  Serial.printf("Phone started %s focus: %s\n",
    timedFocus ? "timed" : "open-ended", sessionDocumentId.c_str());
}

void beginDeviceSession() {
  if (!clockIsValid()) {
    writePaddedLine(1, "WAIT FOR TIME");
    return;
  }
  if (!ownerUid.length()) {
    writePaddedLine(1, "PAIR IN FOCUSFLOW");
    return;
  }
  if (pendingCloudSave || awaitingPhoneAck) {
    writePaddedLine(1, "SAVE PENDING");
    return;
  }

  uint64_t now = epochMillis();
  sessionLocalId = now;
  sessionDocumentId = "session_" + String((unsigned long long)sessionLocalId);
  sessionLabel = "Desk focus";
  sessionStartedAtMs = now;
  sessionEndedAtMs = 0;
  timedFocus = false;
  plannedDurationMinutes = 0;
  focusActive = true;
  remoteDocumentCreated = false;
  deviceCreatedSession = true;
  pendingCloudSave = true;
  awaitingPhoneAck = false;
  failedSaveAttempts = 0;
  lastSaveAttemptMs = 0;
  showSavedMessage = false;

  savePersistentState();
  attemptPendingSave(true);
}

void finishFocusSession(uint64_t endedAtMs) {
  if (!focusActive) return;

  sessionEndedAtMs = max(endedAtMs, sessionStartedAtMs);
  focusActive = false;
  pendingCloudSave = true;
  awaitingPhoneAck = false;
  failedSaveAttempts = 0;
  lastSaveAttemptMs = 0;
  showSavedMessage = false;

  savePersistentState();
  attemptPendingSave(true);
}

void processButton() {
  bool raw = digitalRead(BUTTON_PIN);

  if (raw != lastRawButton) {
    lastRawButton = raw;
    buttonChangedAtMs = millis();
  }

  if ((unsigned long)(millis() - buttonChangedAtMs) < BUTTON_DEBOUNCE_MS) return;

  if (raw != stableButton) {
    stableButton = raw;
    if (stableButton == LOW) {
      if (focusActive) {
        finishFocusSession(epochMillis());
      } else {
        beginDeviceSession();
      }
    }
  }
}

// ------------------------- PHONE COMMAND POLLING -------------------------

void acknowledgeCommand(const String& commandId, const String& statusText) {
  lastCommandId = commandId;
  savePersistentState();
  updateDevicePresence(true);
  Serial.printf("Command acknowledged: %s (%s)\n",
    commandId.c_str(), statusText.c_str());
}

void processCloudCommand(const String& response) {
  DynamicJsonDocument doc(3072);
  if (deserializeJson(doc, response)) return;

  JsonObjectConst fields = doc["fields"].as<JsonObjectConst>();
  String commandId = readFsString(fields["commandId"]);
  String action = readFsString(fields["action"]);

  if (!commandId.length() || commandId == lastCommandId) return;

  if (action == "START") {
    String docId = readFsString(fields["sessionDocumentId"]);
    uint64_t localId = readFsInteger(fields["sessionLocalId"]);
    String mode = readFsString(fields["mode"]);
    String label = readFsString(fields["label"]);
    uint64_t startedAt = readFsInteger(fields["startedAtMs"]);
    uint32_t minutes = (uint32_t)readFsInteger(fields["plannedDurationMinutes"]);

    if (!docId.length() || !localId || !startedAt) return;

    beginPhoneSession(docId, localId, mode, label, startedAt, minutes);
    acknowledgeCommand(commandId, "START");
  } else if (action == "STOP") {
    String docId = readFsString(fields["sessionDocumentId"]);
    if (focusActive && docId != sessionDocumentId) {
      acknowledgeCommand(commandId, "STOP_IGNORED");
      return;
    }

    // The phone has saved the terminal session. Wait for its receipt callback
    // (lastSessionAckId) before showing SESSION SAVED on the LCD.
    sessionDocumentId = docId;
    sessionLocalId = readFsInteger(fields["sessionLocalId"]);
    sessionEndedAtMs = readFsInteger(fields["endedAtMs"]);
    focusActive = false;
    remoteDocumentCreated = true;
    pendingCloudSave = false;
    awaitingPhoneAck = true;
    failedSaveAttempts = 1;
    lastSaveAttemptMs = millis();
    showSavedMessage = false;
    savePersistentState();
    checkPhoneSessionAcknowledgement();
    acknowledgeCommand(commandId, "STOP");

  }
}

void pollPhoneCommand() {
  if (!ownerUid.length() || !ensureAuthenticated()) return;

  String response;
  int code = httpsRequest("GET", commandUrl(), "", response);

  if (code >= 200 && code < 300) {
    processCloudCommand(response);
  } else if (code == 401) {
    idToken = "";
    tokenRefreshAtMs = 0;
  }
}

void checkTimedFocusExpiry() {
  if (!focusActive || !timedFocus || !clockIsValid()) return;

  uint64_t totalMs = (uint64_t)plannedDurationMinutes * 60000ULL;
  uint64_t now = epochMillis();

  if (now >= sessionStartedAtMs + totalMs) {
    finishFocusSession(sessionStartedAtMs + totalMs);
  }
}

// ------------------------- SETUP / LOOP -------------------------

void connectWiFiIfNeeded() {
  if (WiFi.status() == WL_CONNECTED) return;
  if ((unsigned long)(millis() - lastWifiAttemptMs) < WIFI_RETRY_MS) return;

  lastWifiAttemptMs = millis();
  WiFi.mode(WIFI_STA);
  WiFi.begin(WIFI_SSID, WIFI_PASSWORD);
  Serial.println("Connecting to Wi-Fi...");
}

void setup() {
  Serial.begin(115200);
  delay(100);

  pinMode(BUTTON_PIN, INPUT_PULLUP);
  Wire.begin(LCD_SDA_PIN, LCD_SCL_PIN);

  lcd.init();
  lcd.backlight();
  writePaddedLine(0, "FOCUSFLOW CLOCK");
  writePaddedLine(1, "Starting...");

  if (!LittleFS.begin()) {
    Serial.println("LittleFS mount failed.");
  }
  loadPersistentState();

  WiFi.mode(WIFI_STA);
  WiFi.begin(WIFI_SSID, WIFI_PASSWORD);

  configTime(
    GMT_OFFSET_SECONDS,
    DAYLIGHT_OFFSET_SECONDS,
    "pool.ntp.org",
    "time.google.com",
    "in.pool.ntp.org"
  );

  Serial.println("FocusFlow ESP8266 clock is starting.");
  if (ownerUid.length()) {
    Serial.println("A previously paired owner UID is cached; checking cloud pairing.");
  }
}

void loop() {
  connectWiFiIfNeeded();
  processButton();

  if (WiFi.status() == WL_CONNECTED) {
    if (!deviceUid.length()) {
      if (ensureAuthenticated()) {
        Serial.println("Firebase anonymous device authentication ready.");
      }
    } else if (!idToken.length() || (long)(millis() - tokenRefreshAtMs) >= 0) {
      ensureAuthenticated();
    }

    if (deviceUid.length() &&
        (unsigned long)(millis() - lastRegistryPollMs) >= REGISTRY_POLL_MS) {
      lastRegistryPollMs = millis();
      refreshOwnerFromRegistry();
      if (ownerUid.length()) {
        Serial.println("FocusFlow pairing found.");
        updateDevicePresence(true);
      }
    }

    if (ownerUid.length() &&
        (unsigned long)(millis() - lastCommandPollMs) >= COMMAND_POLL_MS) {
      lastCommandPollMs = millis();
      pollPhoneCommand();
    }

    if (ownerUid.length() &&
        (unsigned long)(millis() - lastPresenceUpdateMs) >= PRESENCE_UPDATE_MS) {
      lastPresenceUpdateMs = millis();
      updateDevicePresence(true);
    }
  }

  checkTimedFocusExpiry();

  if (awaitingPhoneAck &&
      (unsigned long)(millis() - lastPhoneAckPollMs) >= COMMAND_POLL_MS) {
    lastPhoneAckPollMs = millis();
    checkPhoneSessionAcknowledgement();
  }
  attemptPendingSave(false);

  if (showSavedMessage &&
      (unsigned long)(millis() - savedMessageStartedMs) >= SUCCESS_MESSAGE_MS) {
    showSavedMessage = false;
  }

  if ((unsigned long)(millis() - lastDisplayMs) >= DISPLAY_REFRESH_MS) {
    lastDisplayMs = millis();
    renderDisplay();
  }

  delay(5);
}
