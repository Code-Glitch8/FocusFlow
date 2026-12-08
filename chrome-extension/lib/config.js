// Public application configuration. These values identify your Firebase / Google project;
// they are not server credentials. Replace the placeholders with values from your own project.
export const CONFIG = Object.freeze({
  firebaseApiKey: "YOUR_FIREBASE_WEB_API_KEY",
  firebaseProjectId: "YOUR_FIREBASE_PROJECT_ID",
  firestoreDatabaseId: "ai-studio-android-appbuild-572a192f-eca2-411b-8655-433437a539d7",
  firebaseAuthTenantId: "",
  defaultTimezone: "Asia/Kolkata"
});

export function isConfigured() {
  const oauthClientId = typeof chrome !== "undefined"
    ? chrome.runtime?.getManifest?.()?.oauth2?.client_id || ""
    : "";
  return Boolean(
    CONFIG.firebaseApiKey && !CONFIG.firebaseApiKey.startsWith("YOUR_") &&
    CONFIG.firebaseProjectId && !CONFIG.firebaseProjectId.startsWith("YOUR_") &&
    oauthClientId && !oauthClientId.startsWith("YOUR_")
  );
}
