import { loadWorkspace } from "./store.js";

export function hostFromUrl(raw) {
  try { return new URL(raw).hostname.toLowerCase().replace(/^www\./, ""); }
  catch { return ""; }
}

export function domainMatches(host, rule) {
  const clean = String(rule || "").toLowerCase().trim().replace(/^https?:\/\//, "").replace(/^www\./, "").split(/[/:?#]/)[0];
  return Boolean(host && clean && (host === clean || host.endsWith(`.${clean}`)));
}

export function isWebsiteBlocked(workspace, rawUrl, now = Date.now()) {
  let parsed;
  try { parsed = new URL(rawUrl); } catch { return { blocked: false }; }
  if (!/^https?:$/.test(parsed.protocol)) return { blocked: false };
  const host = parsed.hostname.toLowerCase().replace(/^www\./, "");
  const session = workspace.sessions.find(s => s.id === workspace.activeSessionId && s.status === "ACTIVE");
  const onBreak = Boolean(session && session.breakStartedAt && session.breakEndsAt && now < session.breakEndsAt && !session.pausedAt);

  if (host === "youtube.com" || host.endsWith(".youtube.com")) {
    const shortsMode = workspace.settings.blockYoutubeShorts || "DURING_SESSIONS";
    if (parsed.pathname.startsWith("/shorts/") && (shortsMode === "ALWAYS" || (shortsMode === "DURING_SESSIONS" && session && !onBreak))) {
      return { blocked: true, reason: "YouTube Shorts are paused by your FocusFlow shield." };
    }
    if (session && workspace.settings.blockYoutubeSite && (!onBreak || workspace.settings.blockYoutubeSiteDuringBreaks)) {
      return { blocked: true, reason: "YouTube is blocked during this focus session." };
    }
  }

  // The strict shield controls arbitrary site rules; the explicit Shorts
  // "Always" policy above remains independent of a running strict session.
  if (!session || !session.strictMode) return { blocked: false };
  const allowed = workspace.allowedSites.some(x => domainMatches(host, x.domain));
  if (allowed) return { blocked: false };
  if (workspace.settings.blockAllExceptAllowed) {
    if (onBreak && !workspace.settings.blockSitesDuringBreaks) return { blocked: false };
    return { blocked: true, reason: "Only your allowed study websites are available during focus." };
  }
  const rule = workspace.blockedSites.find(x => domainMatches(host, x.domain));
  if (!rule) return { blocked: false };
  if (onBreak && !rule.blockedDuringBreak && !workspace.settings.blockSitesDuringBreaks) return { blocked: false };
  return { blocked: true, reason: `${host} is on your FocusFlow block list.` };
}

export async function syncShieldState() {
  const workspace = await loadWorkspace();
  const active = workspace.sessions.find(s => s.id === workspace.activeSessionId && s.status === "ACTIVE");
  if (!active) {
    await chrome.storage.local.set({ focusflowShieldActive: false, focusflowShieldMode: "OFF", focusflowShieldDomains: [] });
    return;
  }
  const domains = workspace.settings.blockAllExceptAllowed
    ? workspace.allowedSites.map(x => x.domain)
    : workspace.blockedSites.map(x => x.domain);
  await chrome.storage.local.set({ focusflowShieldActive: true, focusflowShieldMode: workspace.settings.blockAllExceptAllowed ? "ALLOWLIST" : "BLOCKLIST", focusflowShieldDomains: domains });
}
