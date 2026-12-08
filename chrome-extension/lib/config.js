// Public application configuration matching the FocusFlow Firebase project (google-services.json).
export const CONFIG = Object.freeze({
  firebaseApiKey: "AIzaSyDWEZpO-z5820TQoz92s4CW2ysD9l7eTZU",
  firebaseProjectId: "gen-lang-client-0450354945",
  firestoreDatabaseId: "ai-studio-android-appbuild-572a192f-eca2-411b-8655-433437a539d7",
  firebaseAuthTenantId: "",
  defaultTimezone: "Asia/Kolkata"
});

export function isFirebaseConfigured() {
  return Boolean(
    CONFIG.firebaseApiKey && !CONFIG.firebaseApiKey.startsWith("YOUR_") &&
    CONFIG.firebaseProjectId && !CONFIG.firebaseProjectId.startsWith("YOUR_")
  );
}

export function getOAuthClientId() {
  return typeof chrome !== "undefined"
    ? chrome.runtime?.getManifest?.()?.oauth2?.client_id || ""
    : "";
}

export function isOAuthConfigured() {
  const oauthClientId = getOAuthClientId();
  return Boolean(oauthClientId && !oauthClientId.startsWith("YOUR_"));
}

export function isConfigured() {
  return isFirebaseConfigured() && isOAuthConfigured();
}
