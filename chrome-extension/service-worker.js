import { loadWorkspace } from "./lib/store.js";
import { shouldBlock } from "./lib/shield.js";
import { endFocusSession } from "./lib/timer.js";

chrome.runtime.onInstalled.addListener(async () => {
  await loadWorkspace();
  await chrome.sidePanel.setPanelBehavior({ openPanelOnActionClick: true });
  chrome.alarms.create("focusflow-tick", { periodInMinutes: 1 });
});
chrome.webNavigation.onCommitted.addListener(async ({ tabId, url, frameId }) => {
  if (frameId !== 0 || !url.startsWith("http")) return;
  try {
    if (await shouldBlock(url)) await chrome.tabs.update(tabId, { url: chrome.runtime.getURL("blocked.html") });
  } catch (error) { console.warn("FocusFlow shield:", error); }
});
chrome.alarms.onAlarm.addListener(async alarm => {
  if (alarm.name !== "focusflow-tick") return;
  const w = await loadWorkspace();
  const session = w.sessions.find(s => s.id === w.activeSessionId);
  if (!session || !session.plannedMinutes) return;
  if (Date.now() - session.startedAt >= session.plannedMinutes * 60000) {
    await endFocusSession();
    await chrome.action.setBadgeText({ text: "✓" });
  }
});
chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  (async () => {
    if (message?.type === "FOCUSFLOW_GET_STATUS") {
      const w = await loadWorkspace();
      return { active: Boolean(w.activeSessionId), strict: Boolean(w.sessions.find(s => s.id === w.activeSessionId)?.strict) };
    }
    return { ok: false };
  })().then(sendResponse).catch(error => sendResponse({ ok: false, error: error.message }));
  return true;
});
