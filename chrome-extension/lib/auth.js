import { CONFIG, isConfigured } from "./config.js";
import { AUTH_KEY } from "./store.js";

const AUTH_ENDPOINT = "https://identitytoolkit.googleapis.com/v1/accounts:signInWithIdp";
const REFRESH_ENDPOINT = "https://securetoken.googleapis.com/v1/token";

function authError(payload, fallback) {
  const message = payload?.error?.message || fallback;
  const safe = String(message).replace(/\s+/g, " ").slice(0, 240);
  return new Error(safe);
}

export async function getAuthState() {
  const record = (await chrome.storage.local.get(AUTH_KEY))[AUTH_KEY] || null;
  if (!record?.idToken || !record?.localId) return null;
  return {
    uid: record.localId,
    email: record.email || "",
    displayName: record.displayName || "",
    photoUrl: record.photoUrl || "",
    expiresAt: record.expiresAt || 0
  };
}

export async function signInWithGoogle() {
  if (!isConfigured()) throw new Error("Add your Firebase Web API key and project ID in lib/config.js before signing in.");
  let result;
  try {
    result = await chrome.identity.getAuthToken({ interactive: true });
  } catch (error) {
    const detail = String(error?.message || error || "").replace(/\s+/g, " ").slice(0, 180);
    throw new Error(detail || "Google sign-in failed. Check the Chrome OAuth client ID and that this Chrome profile is signed in to the intended Google account.");
  }
  const accessToken = result?.token;
  if (!accessToken) throw new Error("Google did not return an access token. Check that Chrome is signed in to the intended Google account and that the extension OAuth client is configured.");

  const response = await fetch(`${AUTH_ENDPOINT}?key=${encodeURIComponent(CONFIG.firebaseApiKey)}`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      postBody: `access_token=${encodeURIComponent(accessToken)}&providerId=google.com`,
      requestUri: "http://localhost",
      returnIdpCredential: true,
      returnSecureToken: true
    })
  });
  const payload = await response.json().catch(() => ({}));
  if (!response.ok || !payload.idToken || !payload.localId) throw authError(payload, "Google sign-in could not be exchanged for a FocusFlow session.");
  const record = {
    idToken: payload.idToken,
    refreshToken: payload.refreshToken,
    localId: payload.localId,
    email: payload.email || "",
    displayName: payload.displayName || payload.fullName || "",
    photoUrl: payload.photoUrl || "",
    expiresAt: Date.now() + Math.max(60, Number(payload.expiresIn || 3600) - 60) * 1000
  };
  await chrome.storage.local.set({ [AUTH_KEY]: record });
  return getAuthState();
}

export async function getFirebaseIdToken({ forceRefresh = false } = {}) {
  if (!isConfigured()) throw new Error("Firebase project configuration is missing.");
  const stored = (await chrome.storage.local.get(AUTH_KEY))[AUTH_KEY];
  if (!stored?.refreshToken) throw new Error("Sign in with Google first.");
  if (!forceRefresh && stored.idToken && stored.expiresAt > Date.now() + 30_000) return stored.idToken;

  const response = await fetch(`${REFRESH_ENDPOINT}?key=${encodeURIComponent(CONFIG.firebaseApiKey)}`, {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded" },
    body: new URLSearchParams({ grant_type: "refresh_token", refresh_token: stored.refreshToken })
  });
  const payload = await response.json().catch(() => ({}));
  if (!response.ok || !payload.id_token) {
    await chrome.storage.local.remove(AUTH_KEY);
    throw authError(payload, "Your Google session expired. Sign in again.");
  }
  const updated = {
    ...stored,
    idToken: payload.id_token,
    refreshToken: payload.refresh_token || stored.refreshToken,
    localId: payload.user_id || stored.localId,
    expiresAt: Date.now() + Math.max(60, Number(payload.expires_in || 3600) - 60) * 1000
  };
  await chrome.storage.local.set({ [AUTH_KEY]: updated });
  return updated.idToken;
}

export async function signOut() {
  await chrome.storage.local.remove(AUTH_KEY);
  // Clear Chrome's cached Google OAuth grant so the next sign-in can choose an account again.
  await chrome.identity.clearAllCachedAuthTokens().catch(() => {});
  // Firebase Auth is the identity bridge for the existing Android Firestore UID.
  // Google remains the only sign-in choice shown by FocusFlow.
}
