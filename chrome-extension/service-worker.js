import { loadWorkspace, saveWorkspace, STORE_KEY } from "./lib/store.js";
import { computeSession } from "./lib/domain.js";
import { finishSession, endBreak } from "./lib/timer.js";
import { isWebsiteBlocked } from "./lib/shield.js";
import { syncShieldState } from "./lib/shield.js";
import { generateSessionSummaryWithMeta } from "./lib/ai.js";

const SESSION_ALARM = "focusflow-session-deadline";
const BREAK_ALARM = "focusflow-break-deadline";

async function configurePanel() {
  if (chrome.sidePanel?.setPanelBehavior) {
    await chrome.sidePanel.setPanelBehavior({ openPanelOnActionClick: true }).catch(() => {});
  }
}

async function restoreAlarms() {
  const workspace = await loadWorkspace();
  const session = workspace.sessions.find(s => s.id === workspace.activeSessionId && s.status === "ACTIVE");
  if (!session) {
    await chrome.alarms.clear(SESSION_ALARM);
    await chrome.alarms.clear(BREAK_ALARM);
    await syncShieldState();
    return;
  }
  const time = computeSession(session, Date.now());
  if (session.pausedAt) {
    await chrome.alarms.clear(SESSION_ALARM);
    await chrome.alarms.clear(BREAK_ALARM);
    await syncShieldState();
    return;
  }
  if (session.breakEndsAt && !time.isOnBreak) {
    await endBreak(workspace, session);
    await chrome.alarms.clear(BREAK_ALARM);
  } else if (time.isOnBreak) {
    await chrome.alarms.create(BREAK_ALARM, { when: session.breakEndsAt });
  }
  const currentTime = computeSession(session, Date.now());
  if (currentTime.isTimedFinished) {
    await finishSession(workspace, session, "COMPLETED");
    if (workspace.settings.autoSummaryEnabled !== false) {
      try {
        const res = await generateSessionSummaryWithMeta(
          session,
          workspace.sessionTasks.filter(task => task.sessionId === session.id),
          workspace.aiProviders.find(provider => provider.id === workspace.activeProviderId) || workspace.aiProviders[0] || null
        );
        session.summary = res.text;
        session.summaryProvider = res.providerUsed;
        await saveWorkspace(workspace);
      } catch { /* A summary provider must never prevent the timer from completing. */ }
    }
    await notify("Focus session complete", "Your study session has been saved.");
    await syncShieldState();
    return;
  }
  if (session.plannedDurationMinutes != null && !session.breakStartedAt && currentTime.remainingMs > 0) {
    const deadline = session.startedAt + session.plannedDurationMinutes * 60000 + Number(session.breakMsCompleted || 0);
    await chrome.alarms.create(SESSION_ALARM, { when: deadline });
  } else {
    await chrome.alarms.clear(SESSION_ALARM);
  }
  await syncShieldState();
}

async function notify(title, message) {
  await chrome.notifications.create(`ff-${Date.now()}`, {
    type: "basic",
    iconUrl: "icons/focusflow-128.png",
    title,
    message,
    priority: 1
  }).catch(() => {});
}

async function handleNavigation(tabId, url) {
  if (tabId < 0 || !url || url.startsWith(chrome.runtime.getURL(""))) return;
  const workspace = await loadWorkspace();
  const decision = isWebsiteBlocked(workspace, url);
  if (!decision.blocked) return;
  const blockedUrl = `${chrome.runtime.getURL("blocked.html")}?url=${encodeURIComponent(url)}&reason=${encodeURIComponent(decision.reason || "Stay focused")}`;
  await chrome.tabs.update(tabId, { url: blockedUrl }).catch(() => {});
}

chrome.runtime.onInstalled.addListener(async () => {
  await loadWorkspace();
  await configurePanel();
  await restoreAlarms();
});

chrome.runtime.onStartup.addListener(async () => {
  await configurePanel();
  await restoreAlarms();
});

chrome.alarms.onAlarm.addListener(async alarm => {
  const workspace = await loadWorkspace();
  const session = workspace.sessions.find(s => s.id === workspace.activeSessionId && s.status === "ACTIVE");
  if (!session) return restoreAlarms();
  if (alarm.name === BREAK_ALARM && session.breakEndsAt && Date.now() >= session.breakEndsAt) {
    await endBreak(workspace, session);
    await notify("Break finished", "Your focus session has resumed.");
    await restoreAlarms();
  }
  if (alarm.name === SESSION_ALARM) {
    const time = computeSession(session, Date.now());
    if (time.isTimedFinished) {
      await finishSession(workspace, session, "COMPLETED");
      if (workspace.settings.autoSummaryEnabled !== false) {
        try {
          const res = await generateSessionSummaryWithMeta(
            session,
            workspace.sessionTasks.filter(task => task.sessionId === session.id),
            workspace.aiProviders.find(provider => provider.id === workspace.activeProviderId) || workspace.aiProviders[0] || null
          );
          session.summary = res.text;
          session.summaryProvider = res.providerUsed;
          await saveWorkspace(workspace);
        } catch { /* Keep the completed session even if a provider is unavailable. */ }
      }
      await notify("Focus session complete", "Your study session has been saved.");
      await syncShieldState();
    } else {
      await restoreAlarms();
    }
  }
});

chrome.webNavigation.onBeforeNavigate.addListener(details => {
  if (details.frameId === 0) void handleNavigation(details.tabId, details.url);
}, { url: [{ schemes: ["http", "https"] }] });

chrome.webNavigation.onHistoryStateUpdated.addListener(details => {
  if (details.frameId === 0) void handleNavigation(details.tabId, details.url);
}, { url: [{ schemes: ["http", "https"] }] });

chrome.storage.onChanged.addListener((changes, area) => {
  if (area === "local" && changes[STORE_KEY]) {
    void restoreAlarms();
  }
});

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  (async () => {
    switch (message?.type) {
      case "OPEN_SIDE_PANEL": {
        if (sender.tab?.id != null) await chrome.sidePanel.open({ tabId: sender.tab.id });
        else await chrome.tabs.create({ url: chrome.runtime.getURL("sidepanel.html") });
        return { ok: true };
      }
      case "CHECK_URL": {
        const workspace = await loadWorkspace();
        return { ok: true, decision: isWebsiteBlocked(workspace, message.url) };
      }
      case "REFRESH_ALARMS": {
        await restoreAlarms();
        return { ok: true };
      }
      default:
        return { ok: false, error: "Unknown command." };
    }
  })().then(sendResponse).catch(error => sendResponse({ ok: false, error: error.message }));
  return true;
});

void configurePanel();
