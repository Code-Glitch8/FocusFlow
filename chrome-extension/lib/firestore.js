import { CONFIG } from "./config.js";
import { getFirebaseIdToken } from "./auth.js";
import { chapterStorageKey, makeId } from "./store.js";

const ROOT = "https://firestore.googleapis.com/v1/projects";

const VALID_WIDGET_TYPES = new Set(["TIMER", "OPEN_ENDED", "SUBJECT", "PROGRESS", "QUOTE", "SMART_PLAN", "CALENDAR"]);
const VALID_WIDGET_ACTIONS = new Set(["START_SESSION", "OPEN_STATISTICS", "OPEN_AI_SETUP", "OPEN_CALENDAR"]);
const VALID_WIDGET_SIZES = new Set(["SMALL", "LARGE"]);
const VALID_PROGRESS_RANGES = new Set(["DAYS", "WEEKS", "MONTH"]);

function databaseRoot() {
  if (!CONFIG.firebaseProjectId || CONFIG.firebaseProjectId.startsWith("YOUR_")) {
    throw new Error("Set firebaseProjectId in lib/config.js.");
  }
  const database = encodeURIComponent(CONFIG.firestoreDatabaseId || "(default)");
  return `${ROOT}/${encodeURIComponent(CONFIG.firebaseProjectId)}/databases/${database}/documents`;
}

function encodeValue(value) {
  if (value === null || value === undefined) return { nullValue: null };
  if (typeof value === "boolean") return { booleanValue: value };
  if (typeof value === "number") return Number.isInteger(value) ? { integerValue: String(value) } : { doubleValue: value };
  if (Array.isArray(value)) return { arrayValue: { values: value.map(encodeValue) } };
  if (typeof value === "object") {
    return {
      mapValue: {
        fields: Object.fromEntries(Object.entries(value).map(([k, v]) => [k, encodeValue(v)]))
      }
    };
  }
  return { stringValue: String(value) };
}

function decodeValue(value) {
  if (!value || typeof value !== "object") return null;
  if ("stringValue" in value) return value.stringValue;
  if ("integerValue" in value) return Number(value.integerValue);
  if ("doubleValue" in value) return value.doubleValue;
  if ("booleanValue" in value) return value.booleanValue;
  if ("nullValue" in value) return null;
  if ("timestampValue" in value) return value.timestampValue;
  if ("arrayValue" in value) return (value.arrayValue.values || []).map(decodeValue);
  if ("mapValue" in value) return Object.fromEntries(Object.entries(value.mapValue.fields || {}).map(([k, v]) => [k, decodeValue(v)]));
  return null;
}

function decodeDocument(document) {
  const fields = Object.fromEntries(Object.entries(document.fields || {}).map(([k, v]) => [k, decodeValue(v)]));
  return { ...fields, documentId: document.name?.split("/").pop() || "" };
}

async function request(path, options = {}, retry = true) {
  const idToken = await getFirebaseIdToken();
  const response = await fetch(`${databaseRoot()}${path}`, {
    ...options,
    headers: { "Content-Type": "application/json", Authorization: `Bearer ${idToken}`, ...(options.headers || {}) }
  });
  if (response.status === 401 && retry) {
    await getFirebaseIdToken({ forceRefresh: true });
    return request(path, options, false);
  }
  const payload = await response.json().catch(() => ({}));
  if (!response.ok) {
    if (response.status === 404) return { notFound: true };
    throw new Error(payload.error?.message || `Firestore request failed (${response.status}).`);
  }
  return payload;
}

export async function listDocuments(collectionPath) {
  const result = await request(`/${collectionPath}?pageSize=1000`);
  if (result.notFound) return [];
  return (result.documents || []).map(decodeDocument);
}

export async function getDocument(documentPath) {
  const result = await request(`/${documentPath}`);
  return result.notFound ? null : decodeDocument(result);
}

export async function patchDocument(documentPath, data, { existsHint = undefined } = {}) {
  const existing = existsHint === undefined ? await getDocument(documentPath) : (existsHint ? {} : null);
  const fields = Object.fromEntries(
    Object.entries(data)
      .filter(([, value]) => value !== null && value !== undefined)
      .map(([key, value]) => [key, encodeValue(value)])
  );
  // Any field listed in updateMask but omitted from fields is deleted by Firestore.
  const fieldPaths = Object.keys(data);
  const transforms = [{ fieldPath: "updatedAt", setToServerValue: "REQUEST_TIME" }];
  if (!existing) transforms.push({ fieldPath: "createdAt", setToServerValue: "REQUEST_TIME" });
  if (documentPath.split("/").length === 2 && documentPath.startsWith("users/")) {
    transforms.push({ fieldPath: "lastSyncedAt", setToServerValue: "REQUEST_TIME" });
  }
  const name = `${databaseRoot().replace("https://firestore.googleapis.com/v1/", "projects/")}/${documentPath}`;
  return request(":commit", {
    method: "POST",
    body: JSON.stringify({
      writes: [{
        update: { name, fields },
        updateMask: { fieldPaths },
        updateTransforms: transforms,
        currentDocument: { exists: Boolean(existing) }
      }]
    })
  });
}

export async function deleteDocument(documentPath) {
  return request(`/${documentPath}`, { method: "DELETE" });
}

export async function ensureUserProfile(user) {
  const path = `users/${user.uid}`;
  const existing = await getDocument(path);
  const profile = {
    displayName: String(user.displayName || "FocusFlow student").slice(0, 80)
  };
  if (user.email) profile.email = String(user.email).slice(0, 160);
  if (user.photoUrl) profile.photoUrl = String(user.photoUrl).slice(0, 500);
  if (!existing) profile.userId = user.uid;
  await patchDocument(path, profile, { existsHint: Boolean(existing) });
}

export function shieldDocId(ruleType, domain) {
  const prefix = ruleType === "ALLOWED" ? "chrome_a_" : "chrome_b_";
  const safe = String(domain || "").toLowerCase().replace(/[^a-zA-Z0-9_-]/g, "_").slice(0, 100) || "site";
  return `${prefix}${safe}`;
}

// --- Pure Firestore Document Builders (Aligned with firestore.rules & Android FirestoreModels.kt) ---

export function buildStudyTaskDoc(task, workspace, isExisting = false) {
  const subtasks = (task.subtasks || []).slice(0, 50).map((sub, idx) => ({
    title: String(typeof sub === "string" ? sub : (sub?.title || "")).trim().slice(0, 200) || "Subtask",
    done: Boolean(typeof sub === "object" && sub?.completed),
    sortOrder: idx
  }));
  return {
    ...(isExisting ? {} : { localId: Number(task.localId) }),
    title: String(task.title || "Study task").slice(0, 200),
    subjectName: (workspace.subjects || []).find(s => s.id === task.subjectId)?.name?.slice(0, 80) || "",
    estimatedMinutes: task.estimatedMinutes == null ? null : Math.max(1, Math.min(600, Math.round(Number(task.estimatedMinutes)))),
    scheduledDateKey: String(task.scheduledDateKey || "").slice(0, 10),
    carryoverDismissed: Boolean(task.carryoverDismissed),
    subtasks,
    completedAtMs: task.status === "DONE" ? Math.max(0, Number(task.completedAt || Date.now())) : null,
    status: task.status === "DONE" ? "DONE" : "PENDING",
    origin: ["MANUAL", "AI_TEXT", "AI_VOICE"].includes(task.origin) ? task.origin : "MANUAL"
  };
}

export function buildFocusSessionDoc(session, workspace, existing = null) {
  const subjectNames = new Map((workspace.subjects || []).map(s => [s.id, s.name]));
  const sessionTasks = (workspace.sessionTasks || [])
    .filter(t => t.sessionId === session.id)
    .slice(0, 50)
    .map((t, idx) => {
      const linkedTask = (workspace.tasks || []).find(item => item.id === t.sourceTaskId);
      const base = {
        title: String(t.title || "Task").slice(0, 200),
        subjectName: subjectNames.get(t.subjectId) || "",
        estimatedMinutes: Math.max(1, Math.min(600, Math.round(Number(t.estimatedMinutes || 25)))),
        completed: Boolean(t.completed),
        sortOrder: idx
      };
      if (linkedTask?.localId) base.studyTaskId = Number(linkedTask.localId);
      return base;
    });
  const commonMeta = {
    label: String(session.label || "Focus session").slice(0, 120),
    plannedDurationMinutes: session.plannedDurationMinutes == null ? null : Math.max(1, Math.min(720, Math.round(Number(session.plannedDurationMinutes)))),
    breakMsCompleted: Math.max(0, Math.round(Number(session.breakMsCompleted || 0))),
    summaryText: session.summary ? String(session.summary).slice(0, 4000) : null,
    summaryProvider: session.summaryProvider ? String(session.summaryProvider).slice(0, 120) : null,
    sessionTasks
  };
  if (existing && existing.status !== "ACTIVE") {
    // Firestore rules lock terminal session status and timestamps after completion/abandonment.
    return commonMeta;
  }
  return {
    ...(existing ? {} : {
      localId: Number(session.localId),
      startedAtMs: Math.max(0, Math.round(Number(session.startedAt || 0)))
    }),
    ...commonMeta,
    mode: session.mode === "OPEN_ENDED" ? "OPEN_ENDED" : "TIMED",
    status: ["ACTIVE", "COMPLETED", "ABANDONED"].includes(session.status) ? session.status : "ABANDONED",
    endedAtMs: session.endedAt == null ? null : Math.max(Number(session.startedAt || 0), Math.round(Number(session.endedAt))),
    strictMode: Boolean(session.strictMode)
  };
}

export function buildWidgetDoc(widget, workspace, isExisting = false, index = 0) {
  const type = VALID_WIDGET_TYPES.has(widget.kind) ? widget.kind : "TIMER";
  const defaultAction = type === "PROGRESS"
    ? "OPEN_STATISTICS"
    : type === "CALENDAR"
      ? "OPEN_CALENDAR"
      : type === "SMART_PLAN"
        ? "OPEN_AI_SETUP"
        : "START_SESSION";
  const action = VALID_WIDGET_ACTIONS.has(widget.action) ? widget.action : defaultAction;
  const presetTasks = (widget.presetTasks || []).slice(0, 30).map(pt => ({
    title: String(pt.title || "Study task").slice(0, 160),
    estimatedMinutes: Math.max(1, Math.min(600, Math.round(Number(pt.estimatedMinutes || 25))))
  }));
  const subjectName = widget.subjectId
    ? ((workspace.subjects || []).find(s => s.id === widget.subjectId)?.name?.slice(0, 80) || null)
    : null;
  return {
    ...(isExisting ? {} : { localId: Number(widget.localId) }),
    title: String(widget.title || "Focus shortcut").slice(0, 120),
    type,
    action,
    icon: String(widget.icon || "TIMER").slice(0, 30),
    accent: String(widget.accent || "INDIGO").slice(0, 30),
    size: VALID_WIDGET_SIZES.has(widget.size) ? widget.size : "SMALL",
    mode: widget.mode === "OPEN_ENDED" ? "OPEN_ENDED" : "TIMED",
    durationMinutes: widget.minutes == null || widget.mode === "OPEN_ENDED"
      ? null
      : Math.max(1, Math.min(720, Math.round(Number(widget.minutes)))),
    strictMode: widget.strict !== false,
    subjectName,
    progressRange: VALID_PROGRESS_RANGES.has(widget.progressRange) ? widget.progressRange : "DAYS",
    sortOrder: Math.max(0, Math.min(1000, Math.round(Number(widget.sortOrder ?? index)))),
    enabled: widget.enabled !== false,
    presetTasks
  };
}

export function buildSubjectDoc(subject, sortOrder = 0, isExisting = false) {
  return {
    ...(isExisting ? {} : {
      localId: Number(subject.localId),
      builtIn: Boolean(subject.builtIn)
    }),
    name: String(subject.name || "Subject").slice(0, 80),
    sortOrder: Math.max(0, Math.min(1000, Math.round(Number(subject.sortOrder ?? sortOrder))))
  };
}

export function buildChapterDoc(localId, subject, name, sortOrder, confidence, isExisting = false) {
  return {
    ...(isExisting ? {} : { localId: Number(localId) }),
    subjectLocalId: Math.max(1, Number(subject.localId || 1)),
    subjectName: String(subject.name || "Subject").slice(0, 80),
    name: String(name || "Chapter").slice(0, 150),
    sortOrder: Math.max(0, Math.min(1000, Math.round(Number(sortOrder || 0)))),
    confidence: confidence >= 1 && confidence <= 5 ? Math.round(Number(confidence)) : null
  };
}

export function buildPresetDoc(preset, workspace, isExisting = false) {
  const subjectNames = (preset.subjectIds || [])
    .map(id => (workspace.subjects || []).find(s => s.id === id)?.name)
    .filter(Boolean)
    .slice(0, 30);
  const tasks = (preset.tasks || []).slice(0, 50).map(t => ({
    title: String(typeof t === "string" ? t : (t.title || "")).slice(0, 160) || "Task",
    estimatedMinutes: Math.max(1, Math.min(360, Math.round(Number(t.estimatedMinutes || 25))))
  }));
  return {
    ...(isExisting ? {} : { localId: Number(preset.localId) }),
    name: String(preset.name || "Preset").slice(0, 120),
    mode: preset.mode === "OPEN_ENDED" ? "OPEN_ENDED" : "TIMED",
    plannedDurationMinutes: preset.mode === "OPEN_ENDED" || preset.minutes == null
      ? null
      : Math.max(1, Math.min(720, Math.round(Number(preset.minutes)))),
    strictMode: preset.strictMode !== false,
    subjectNames,
    tasks
  };
}

export function buildShieldRuleDoc(domain, ruleType, blockedDuringBreak, isExisting = false) {
  return {
    ...(isExisting ? {} : { identifier: String(domain).slice(0, 200) }),
    label: String(domain).slice(0, 120),
    category: "CUSTOM",
    ruleType: ruleType === "ALLOWED" ? "ALLOWED" : "BLOCKED",
    blockedDuringBreak: ruleType === "ALLOWED" ? false : Boolean(blockedDuringBreak),
    platform: "CHROME"
  };
}

export function buildPreferencesDoc(settings) {
  return {
    themeMode: ["DARK", "LIGHT", "SYSTEM"].includes(settings.theme?.toUpperCase()) ? settings.theme.toUpperCase() : "DARK",
    strictDefault: Boolean(settings.strictDefault),
    assistantBubbleEnabled: Boolean(settings.assistantBubbleEnabled ?? true),
    autoSummaryEnabled: Boolean(settings.autoSummaryEnabled ?? true),
    voiceOfflineOnly: Boolean(settings.voiceOfflineOnly ?? false),
    blockYoutubeShorts: ["OFF", "DURING_SESSIONS", "ALWAYS"].includes(settings.blockYoutubeShorts) ? settings.blockYoutubeShorts : "DURING_SESSIONS",
    blockYoutubeApp: Boolean(settings.blockYoutubeSite),
    blockYoutubeAppDuringBreaks: Boolean(settings.blockYoutubeSiteDuringBreaks),
    skipYoutubeHomeFeed: Boolean(settings.skipYoutubeHomeFeed),
    blockAllExceptAllowed: Boolean(settings.blockAllExceptAllowed),
    autoLaunchSnapGpt: Boolean(settings.autoLaunchSnapGpt),
    snapGptPackage: String(settings.snapGptPackage || "com.snapgpt.assistant").slice(0, 160),
    earnedBreaksEnabled: settings.earnedBreaksEnabled !== false,
    tasksForShortBreak: Math.max(1, Math.min(20, Math.round(Number(settings.defaultShortTasks || 1)))),
    shortBreakMinutes: Math.max(1, Math.min(60, Math.round(Number(settings.defaultShortMinutes || 5)))),
    tasksForLongBreak: Math.max(1, Math.min(30, Math.round(Number(settings.defaultLongTasks || 3)))),
    longBreakMinutes: Math.max(1, Math.min(90, Math.round(Number(settings.defaultLongMinutes || 15)))),
    shortsDailyLimitEnabled: Boolean(settings.shortsDailyLimitEnabled),
    shortsDailyLimit: Math.max(1, Math.min(500, Math.round(Number(settings.shortsDailyLimit || 20))))
  };
}

export async function pullAndroidWorkspace(uid) {
  const [
    tasks,
    sessions,
    events,
    goals,
    widgets,
    subjects,
    chapters,
    presets,
    shieldRules,
    preferences,
    digitalLimitsConfig,
    digitalUsage
  ] = await Promise.all([
    listDocuments(`users/${uid}/studyTasks`),
    listDocuments(`users/${uid}/focusSessions`),
    listDocuments(`users/${uid}/calendarEvents`),
    listDocuments(`users/${uid}/studyGoals`),
    listDocuments(`users/${uid}/dashboardWidgets`),
    listDocuments(`users/${uid}/subjects`),
    listDocuments(`users/${uid}/chapters`),
    listDocuments(`users/${uid}/presets`),
    listDocuments(`users/${uid}/shieldRules`),
    getDocument(`users/${uid}/preferences/workspace`),
    getDocument(`users/${uid}/digitalLimits/config`),
    listDocuments(`users/${uid}/digitalLimitsUsage/${new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kolkata", year: "numeric", month: "2-digit", day: "2-digit" }).format(new Date())}/devices`)
  ]);
  return { tasks, sessions, events, goals, widgets, subjects, chapters, presets, shieldRules, preferences, digitalLimitsConfig, digitalUsage };
}

/**
 * Keeps app-group and Shorts counters synchronized even when the side panel is closed.
 * Uses the same canonical Firestore schema and device ID as Android.
 */
export async function syncDigitalLimitsCloud(uid, workspace) {
  if (!uid) return workspace;
  workspace.settings ||= {};
  const timezone = workspace.settings.timezone || "Asia/Kolkata";
  const day = new Intl.DateTimeFormat("en-CA", {
    timeZone: timezone, year: "numeric", month: "2-digit", day: "2-digit"
  }).format(new Date());
  const deviceId = workspace.settings.digitalLimitsDeviceId || makeId("chrome-device");
  workspace.settings.digitalLimitsDeviceId = deviceId;

  const configPath = `users/${uid}/digitalLimits/config`;
  const devicesPath = `users/${uid}/digitalLimitsUsage/${day}/devices`;
  const [config, devices] = await Promise.all([
    getDocument(configPath),
    listDocuments(devicesPath)
  ]);

  // Import newer Android/Chrome config and aggregate all other devices first.
  mergeAndroidSnapshot(workspace, {
    digitalLimitsConfig: config,
    digitalUsage: devices
  });

  const groups = (workspace.settings.appLimitGroups || []).slice(0, 30).map((group, index) => ({
    id: String(group.id || makeId(`group${index}`)).slice(0, 80),
    name: String(group.name || `App group ${index + 1}`).slice(0, 60),
    dailyLimitMinutes: Math.max(1, Math.min(1440, Number(group.dailyLimitMinutes || 60))),
    packages: Array.isArray(group.packages) ? [...new Set(group.packages.map(String))].slice(0, 100) : [],
    hosts: Array.isArray(group.hosts) ? [...new Set(group.hosts.map(v => String(v).trim().toLowerCase()).filter(Boolean))].slice(0, 100) : []
  }));
  workspace.settings.appLimitGroups = groups;

  const configUpdatedAt = Math.max(
    Number(workspace.settings.digitalLimitsConfigUpdatedAt || 0),
    Number(config?.updatedAtMs || 0),
    config ? 0 : Date.now()
  );
  workspace.settings.digitalLimitsConfigUpdatedAt = configUpdatedAt;
  await patchDocument(configPath, {
    groupsJson: JSON.stringify(groups.map(group => ({
      id: group.id,
      name: group.name,
      dailyLimitMs: group.dailyLimitMinutes * 60_000,
      packages: group.packages,
      hosts: group.hosts
    }))),
    chromeGroupsJson: JSON.stringify(groups),
    shortsEnabled: Boolean(workspace.settings.shortsDailyLimitEnabled),
    shortsLimit: Math.max(1, Math.min(500, Number(workspace.settings.shortsDailyLimit || 20))),
    updatedAtMs: configUpdatedAt
  }, { existsHint: Boolean(config) });

  const dailyUsage = workspace.settings.appLimitUsageByDay?.[day] || {};
  const shortsCount = day === workspace.settings.shortsCountDay
    ? Math.max(0, Number(workspace.settings.shortsDailyCount || 0))
    : 0;
  const usagePath = `${devicesPath}/${deviceId}`;
  const ownUsage = devices.find(item => String(item.deviceId || item.documentId || "") === deviceId);
  await patchDocument(usagePath, {
    deviceId,
    day,
    usageJson: JSON.stringify({
      shortsCount,
      ...Object.fromEntries(Object.entries(dailyUsage).map(([id, value]) => [
        id, Math.max(0, Number(value || 0)) * 60_000
      ]))
    }),
    updatedAtMs: Date.now()
  }, { existsHint: Boolean(ownUsage) });

  return workspace;
}

export async function pushAndroidWorkspace(uid, workspace, cloud = {}) {
  const jobs = [];
  workspace.syncedCloudIds ||= {};

  // 1. Subjects
  const cloudSubjects = new Map((cloud.subjects || []).map(item => [Number(item.localId), item]));
  const cloudSubjectsByName = new Map((cloud.subjects || []).map(item => [String(item.name || "").toLowerCase(), item]));
  workspace.subjects.forEach((subj, idx) => {
    if (!subj.localId) {
      subj.localId = workspace.nextSubjectLocalId || 2000000020;
      workspace.nextSubjectLocalId = subj.localId + 1;
    }
    const existing = cloudSubjects.get(Number(subj.localId)) || (subj.builtIn ? cloudSubjectsByName.get(subj.name.toLowerCase()) : null);
    if (existing && Number(existing.localId) !== Number(subj.localId)) subj.localId = Number(existing.localId);
    if (subj.builtIn && existing) {
      // Built-in subject already seeded; keep its canonical name.
      return;
    }
    const payload = buildSubjectDoc(subj, idx, Boolean(existing));
    jobs.push(patchDocument(`users/${uid}/subjects/subj_${subj.localId}`, payload, { existsHint: Boolean(existing) }));
  });

  // 2. Chapters & Confidence
  const cloudChapters = new Map((cloud.chapters || []).map(item => [Number(item.localId), item]));
  const cloudChaptersByKey = new Map((cloud.chapters || []).map(item => [
    `${String(item.subjectName || "").toLowerCase()}::${String(item.name || "").toLowerCase()}`,
    item
  ]));
  workspace.chapterMeta ||= {};
  for (const subj of workspace.subjects) {
    const chList = workspace.chapters[subj.id] || [];
    chList.forEach((chName, idx) => {
      const mKey = chapterStorageKey(subj.id, chName);
      const cloudMatch = cloudChaptersByKey.get(`${subj.name.toLowerCase()}::${chName.toLowerCase()}`);
      if (!workspace.chapterMeta[mKey]?.localId) {
        if (cloudMatch?.localId) {
          workspace.chapterMeta[mKey] = { localId: Number(cloudMatch.localId), sortOrder: idx };
        } else {
          const nextId = workspace.nextChapterLocalId || 2000000100;
          workspace.nextChapterLocalId = nextId + 1;
          workspace.chapterMeta[mKey] = { localId: nextId, sortOrder: idx };
        }
      }
      const chLocalId = Number(workspace.chapterMeta[mKey].localId);
      const existing = cloudChapters.has(chLocalId) || Boolean(cloudMatch);
      const conf = workspace.chapterConfidence?.[mKey] ?? workspace.chapterConfidence?.[chName] ?? null;
      const payload = buildChapterDoc(chLocalId, subj, chName, idx, conf, existing);
      jobs.push(patchDocument(`users/${uid}/chapters/chap_${chLocalId}`, payload, { existsHint: existing }));
    });
  }

  // 3. Tasks (+ subtasks)
  const cloudTasks = new Map((cloud.tasks || []).map(item => [Number(item.localId), item]));
  for (const task of workspace.tasks) {
    if (!task.localId) {
      task.localId = workspace.nextTaskLocalId || 2000000000;
      workspace.nextTaskLocalId = task.localId + 1;
    }
    const existing = cloudTasks.has(Number(task.localId));
    jobs.push(patchDocument(`users/${uid}/studyTasks/task_${task.localId}`, buildStudyTaskDoc(task, workspace, existing), { existsHint: existing }));
  }

  // 4. Focus Sessions (+ sessionTasks + summary)
  const cloudSessions = new Map((cloud.sessions || []).map(item => [Number(item.localId), item]));
  for (const session of workspace.sessions) {
    if (!session.localId) {
      session.localId = workspace.nextSessionLocalId || 2000000000;
      workspace.nextSessionLocalId = session.localId + 1;
    }
    const existing = cloudSessions.get(Number(session.localId)) || null;
    jobs.push(patchDocument(`users/${uid}/focusSessions/session_${session.localId}`, buildFocusSessionDoc(session, workspace, existing), { existsHint: Boolean(existing) }));
  }

  // 5. Calendar Events
  const cloudEvents = new Map((cloud.events || []).map(item => [Number(item.localId), item]));
  for (const event of workspace.calendarEvents) {
    if (!event.localId) {
      event.localId = workspace.nextEventLocalId || 2000000000;
      workspace.nextEventLocalId = event.localId + 1;
    }
    const existing = cloudEvents.has(Number(event.localId));
    const payload = {
      ...(existing ? {} : { localId: Number(event.localId) }),
      title: String(event.title || "Study Block").slice(0, 150),
      description: String(event.description || "").slice(0, 500),
      eventType: ["STUDY", "PW_CLASS", "SCHOOL_CLASS", "HOLIDAY", "REVISION", "BREAK", "OTHER"].includes(event.eventType) ? event.eventType : "STUDY",
      startDateTime: Math.max(0, Number(event.startDateTime || 0)),
      endDateTime: Math.max(Number(event.startDateTime || 0), Number(event.endDateTime || event.startDateTime || 0)),
      durationMinutes: Math.max(1, Math.min(1440, Math.round(Number(event.durationMinutes || 30)))),
      status: ["PENDING", "COMPLETED", "RESCHEDULED", "CANCELLED"].includes(event.status) ? event.status : "PENDING"
    };
    jobs.push(patchDocument(`users/${uid}/calendarEvents/event_${event.localId}`, payload, { existsHint: existing }));
  }

  // 6. Study Goals
  const cloudGoals = new Map((cloud.goals || []).map(item => [Number(item.localId), item]));
  for (const goal of workspace.studyGoals) {
    if (!goal.localId) {
      goal.localId = workspace.nextGoalLocalId || 2000000000;
      workspace.nextGoalLocalId = goal.localId + 1;
    }
    const existing = cloudGoals.has(Number(goal.localId));
    const payload = {
      ...(existing ? {} : { localId: Number(goal.localId) }),
      title: String(goal.title || "Study Goal").slice(0, 150),
      totalTarget: Math.max(1, Math.min(100000, Math.round(Number(goal.totalTarget || 1)))),
      completedTarget: Math.max(0, Math.min(100000, Math.round(Number(goal.completedTarget || 0)))),
      unit: String(goal.unit || "questions").slice(0, 40),
      startDate: Math.max(0, Number(goal.startDate || Date.now())),
      endDate: Math.max(Number(goal.startDate || 0), Number(goal.endDate || Date.now())),
      dailyTarget: Math.max(1, Math.min(10000, Math.round(Number(goal.dailyTarget || 1)))),
      estimatedTotalMinutes: Math.max(1, Math.min(100000, Math.round(Number(goal.estimatedTotalMinutes || 1)))),
      status: ["ACTIVE", "COMPLETED", "ARCHIVED"].includes(goal.status) ? goal.status : "ACTIVE"
    };
    jobs.push(patchDocument(`users/${uid}/studyGoals/goal_${goal.localId}`, payload, { existsHint: existing }));
  }

  // 7. Dashboard Widgets (+ presetTasks)
  const cloudWidgets = new Map((cloud.widgets || []).map(item => [Number(item.localId), item]));
  workspace.widgets.forEach((widget, idx) => {
    if (!widget.localId) {
      widget.localId = workspace.nextWidgetLocalId || 2000000020;
      workspace.nextWidgetLocalId = widget.localId + 1;
    }
    const existing = cloudWidgets.has(Number(widget.localId));
    const payload = buildWidgetDoc(widget, workspace, existing, idx);
    jobs.push(patchDocument(`users/${uid}/dashboardWidgets/widget_${widget.localId}`, payload, { existsHint: existing }));
  });

  // 8. Presets
  const cloudPresets = new Map((cloud.presets || []).map(item => [Number(item.localId), item]));
  for (const preset of workspace.presets) {
    if (!preset.localId) {
      preset.localId = workspace.nextPresetLocalId || 2000000000;
      workspace.nextPresetLocalId = preset.localId + 1;
    }
    const existing = cloudPresets.has(Number(preset.localId));
    jobs.push(patchDocument(`users/${uid}/presets/preset_${preset.localId}`, buildPresetDoc(preset, workspace, existing), { existsHint: existing }));
  }

  // 9. Chrome Website Shield Rules (platform = "CHROME", isolated from Android package names)
  const cloudChromeRules = new Map((cloud.shieldRules || []).filter(r => r.platform === "CHROME").map(r => [r.documentId, r]));
  for (const site of workspace.blockedSites) {
    const id = shieldDocId("BLOCKED", site.domain);
    const existing = cloudChromeRules.has(id);
    jobs.push(patchDocument(`users/${uid}/shieldRules/${id}`, buildShieldRuleDoc(site.domain, "BLOCKED", site.blockedDuringBreak, existing), { existsHint: existing }));
  }
  for (const site of workspace.allowedSites) {
    const id = shieldDocId("ALLOWED", site.domain);
    const existing = cloudChromeRules.has(id);
    jobs.push(patchDocument(`users/${uid}/shieldRules/${id}`, buildShieldRuleDoc(site.domain, "ALLOWED", false, existing), { existsHint: existing }));
  }

  // 10. Preferences & Break Config
  jobs.push(
    patchDocument(
      `users/${uid}/preferences/workspace`,
      buildPreferencesDoc(workspace.settings),
      { existsHint: Boolean(cloud.preferences) }
    )
  );

  // Use the same group IDs and millisecond counters as Android so allowances are
  // genuinely shared across browser + phone devices (rather than parallel totals).
  const digitalDeviceId = workspace.settings.digitalLimitsDeviceId || makeId("chrome-device");
  workspace.settings.digitalLimitsDeviceId = digitalDeviceId;
  const digitalDay = new Intl.DateTimeFormat("en-CA", { timeZone: workspace.settings.timezone || "Asia/Kolkata", year: "numeric", month: "2-digit", day: "2-digit" }).format(new Date());
  const dailyUsage = workspace.settings.appLimitUsageByDay?.[digitalDay] || {};
  const shortsCount = digitalDay === workspace.settings.shortsCountDay ? Number(workspace.settings.shortsDailyCount || 0) : 0;
  const remoteGroups = (() => {
    try {
      const raw = cloud.digitalLimitsConfig?.groupsJson || cloud.digitalLimitsConfig?.chromeGroupsJson || "[]";
      return JSON.parse(raw).slice(0, 30);
    } catch { return []; }
  })();
  const groupsById = new Map(remoteGroups.map(g => {
    const id = String(g.id || makeId("group")).slice(0, 80);
    return [id, {
      id,
      name: String(g.name || "App group").slice(0, 60),
      dailyLimitMinutes: Math.max(1, Math.min(1440, Number(g.dailyLimitMinutes ?? (Number(g.dailyLimitMs || 3 * 60 * 60_000) / 60_000)))),
      packages: Array.isArray(g.packages) ? g.packages.map(v => String(v)).slice(0, 100) : [],
      hosts: Array.isArray(g.hosts) ? g.hosts.map(v => String(v).trim().toLowerCase()).filter(Boolean).slice(0, 100) : []
    }];
  }));
  for (const g of (workspace.settings.appLimitGroups || []).slice(0, 30)) {
    const id = String(g.id || makeId("group")).slice(0, 80);
    const previous = groupsById.get(id);
    groupsById.set(id, {
      id,
      name: String(g.name || previous?.name || "Website group").slice(0, 60),
      dailyLimitMinutes: Math.max(1, Math.min(1440, Number(g.dailyLimitMinutes || previous?.dailyLimitMinutes || 60))),
      packages: Array.isArray(previous?.packages) ? previous.packages : (Array.isArray(g.packages) ? g.packages : []),
      hosts: Array.isArray(g.hosts) ? [...new Set(g.hosts.map(h => String(h).trim().toLowerCase()).filter(Boolean))].slice(0, 100) : (previous?.hosts || [])
    });
  }
  const sharedGroups = [...groupsById.values()].slice(0, 30);
  workspace.settings.appLimitGroups = sharedGroups;
  const groupsJson = JSON.stringify(sharedGroups.map(g => ({
    id: g.id,
    name: g.name,
    dailyLimitMs: g.dailyLimitMinutes * 60_000,
    packages: g.packages,
    hosts: g.hosts
  })));
  const chromeGroupsJson = JSON.stringify(sharedGroups);
  const configUpdatedAt = Math.max(Date.now(), Number(workspace.settings.digitalLimitsConfigUpdatedAt || 0));
  jobs.push(patchDocument(`users/${uid}/digitalLimits/config`, {
    groupsJson,
    chromeGroupsJson,
    shortsEnabled: Boolean(workspace.settings.shortsDailyLimitEnabled),
    shortsLimit: Math.max(1, Math.min(500, Number(workspace.settings.shortsDailyLimit || 20))),
    updatedAtMs: configUpdatedAt
  }));
  workspace.settings.digitalLimitsConfigUpdatedAt = configUpdatedAt;
  jobs.push(patchDocument(`users/${uid}/digitalLimitsUsage/${digitalDay}/devices/${digitalDeviceId}`, {
    deviceId: digitalDeviceId,
    day: digitalDay,
    usageJson: JSON.stringify({
      shortsCount,
      ...Object.fromEntries(Object.entries(dailyUsage).map(([id, value]) => [id, Math.max(0, Number(value || 0)) * 60_000]))
    }),
    updatedAtMs: Date.now()
  }));
  await Promise.all(jobs);

  // Refresh known synced ID sets for future remote-delete tracking
  workspace.syncedCloudIds = {
    subjects: workspace.subjects.map(s => Number(s.localId)).filter(Boolean),
    chapters: Object.values(workspace.chapterMeta || {}).map(m => Number(m.localId)).filter(Boolean),
    tasks: workspace.tasks.map(t => Number(t.localId)).filter(Boolean),
    sessions: workspace.sessions.map(s => Number(s.localId)).filter(Boolean),
    events: workspace.calendarEvents.map(e => Number(e.localId)).filter(Boolean),
    goals: workspace.studyGoals.map(g => Number(g.localId)).filter(Boolean),
    widgets: workspace.widgets.map(w => Number(w.localId)).filter(Boolean),
    presets: workspace.presets.map(p => Number(p.localId)).filter(Boolean),
    shieldRules: [
      ...workspace.blockedSites.map(s => shieldDocId("BLOCKED", s.domain)),
      ...workspace.allowedSites.map(s => shieldDocId("ALLOWED", s.domain))
    ]
  };
}

export function mergeAndroidSnapshot(workspace, cloud) {
  workspace.syncedCloudIds ||= {};
  workspace.chapterMeta ||= {};
  workspace.chapterConfidence ||= {};
  if (cloud.digitalLimitsConfig) {
    const cfg = cloud.digitalLimitsConfig;
    const remoteUpdatedAt = Number(cfg.updatedAtMs || 0);
    const localUpdatedAt = Number(workspace.settings.digitalLimitsConfigUpdatedAt || 0);
    if (remoteUpdatedAt >= localUpdatedAt) {
      const rawGroups = cfg.groupsJson || cfg.chromeGroupsJson;
      if (rawGroups) {
        try {
          workspace.settings.appLimitGroups = JSON.parse(rawGroups).slice(0, 30).map(g => ({
            ...g,
            id: String(g.id || makeId("group")).slice(0, 80),
            name: String(g.name || "App group").slice(0, 60),
            dailyLimitMinutes: Math.max(1, Math.min(1440, Number(g.dailyLimitMinutes ?? (Number(g.dailyLimitMs || 3 * 60 * 60_000) / 60_000)))),
            packages: Array.isArray(g.packages) ? g.packages : [],
            hosts: Array.isArray(g.hosts) ? g.hosts : []
          }));
        } catch { /* ignore malformed remote config */ }
      }
      if (cfg.shortsEnabled !== undefined) workspace.settings.shortsDailyLimitEnabled = Boolean(cfg.shortsEnabled);
      if (cfg.shortsLimit != null) workspace.settings.shortsDailyLimit = Math.max(1, Math.min(500, Number(cfg.shortsLimit)));
      workspace.settings.digitalLimitsConfigUpdatedAt = remoteUpdatedAt;
    }
  }
  if (Array.isArray(cloud.digitalUsage)) {
    const today = new Intl.DateTimeFormat("en-CA", { timeZone: workspace.settings.timezone || "Asia/Kolkata", year: "numeric", month: "2-digit", day: "2-digit" }).format(new Date());
    const ownDevice = workspace.settings.digitalLimitsDeviceId || "";
    const knownGroupIds = new Set((workspace.settings.appLimitGroups || []).map(g => String(g.id)));
    let otherShorts = 0;
    const otherGroupUsage = {};
    for (const doc of cloud.digitalUsage) {
      if (String(doc.deviceId || "") === ownDevice) continue;
      try {
        const usage = JSON.parse(doc.usageJson || "{}");
        otherShorts += Math.max(0, Number(usage.shortsCount || 0));
        for (const [key, value] of Object.entries(usage)) {
          if (knownGroupIds.has(key)) {
            otherGroupUsage[key] = (otherGroupUsage[key] || 0) + Math.max(0, Number(value || 0)) / 60_000;
          } else if (key.startsWith("chrome_")) {
            const id = key.slice(7);
            if (knownGroupIds.has(id)) otherGroupUsage[id] = (otherGroupUsage[id] || 0) + Math.max(0, Number(value || 0));
          }
        }
      } catch { /* ignore invalid usage records */ }
    }
    workspace.settings.cloudOtherShortsCount = otherShorts;
    workspace.settings.cloudOtherAppLimitUsageByDay ||= {};
    workspace.settings.cloudOtherAppLimitUsageByDay[today] = otherGroupUsage;
  }


  // 1. Subjects (match by localId or built-in name)
  if (Array.isArray(cloud.subjects)) {
    const cloudSubjects = cloud.subjects;
    const prevSyncedSubjs = new Set((workspace.syncedCloudIds.subjects || []).map(Number));
    const remoteSubjIds = new Set(cloudSubjects.map(s => Number(s.localId)).filter(Boolean));
    for (const item of cloudSubjects) {
      const id = Number(item.localId);
      if (!id) continue;
      let match = workspace.subjects.find(s => Number(s.localId) === id);
      if (!match && item.builtIn) {
        match = workspace.subjects.find(s => s.builtIn && s.name.toLowerCase() === String(item.name || "").toLowerCase());
        if (match) match.localId = id;
      }
      if (!match) {
        const sid = `subj_cloud_${id}`;
        workspace.subjects.push({
          id: sid,
          localId: id,
          name: item.name || "Subject",
          color: "#8b83ff",
          builtIn: Boolean(item.builtIn),
          sortOrder: Number(item.sortOrder || workspace.subjects.length)
        });
        workspace.chapters[sid] ||= [];
      } else if (!match.builtIn) {
        match.name = item.name || match.name;
        if (item.sortOrder != null) match.sortOrder = Number(item.sortOrder);
      }
    }
    if (prevSyncedSubjs.size) {
      const removedIds = new Set([...prevSyncedSubjs].filter(id => !remoteSubjIds.has(id)));
      workspace.subjects = workspace.subjects.filter(s => {
        if (!s.builtIn && s.localId && removedIds.has(Number(s.localId))) {
          delete workspace.chapters[s.id];
          return false;
        }
        return true;
      });
    }
    workspace.syncedCloudIds.subjects = [...new Set([...(workspace.syncedCloudIds.subjects || []), ...remoteSubjIds])];
  }

  const subjectByName = new Map(workspace.subjects.map(s => [s.name.toLowerCase(), s.id]));
  const subjectByLocalId = new Map(workspace.subjects.filter(s => s.localId).map(s => [Number(s.localId), s.id]));

  // 2. Chapters (+ Confidence Stars)
  if (Array.isArray(cloud.chapters)) {
    const cloudChapters = cloud.chapters;
    const prevSyncedChaps = new Set((workspace.syncedCloudIds.chapters || []).map(Number));
    const remoteChapIds = new Set(cloudChapters.map(c => Number(c.localId)).filter(Boolean));
    for (const item of cloudChapters) {
      const id = Number(item.localId);
      if (!id || !item.name) continue;
      const sid = subjectByName.get(String(item.subjectName || "").toLowerCase()) || subjectByLocalId.get(Number(item.subjectLocalId));
      if (!sid) continue;
      workspace.chapters[sid] ||= [];
      if (!workspace.chapters[sid].some(c => c.toLowerCase() === item.name.toLowerCase())) {
        workspace.chapters[sid].push(item.name);
      }
      const mKey = chapterStorageKey(sid, item.name);
      workspace.chapterMeta[mKey] = { localId: id, sortOrder: Number(item.sortOrder || 0) };
      if (item.confidence != null && item.confidence >= 1 && item.confidence <= 5) {
        workspace.chapterConfidence[mKey] = Number(item.confidence);
      }
    }
    if (prevSyncedChaps.size) {
      const removed = new Set([...prevSyncedChaps].filter(id => !remoteChapIds.has(id)));
      for (const [mKey, meta] of Object.entries(workspace.chapterMeta)) {
        if (meta?.localId && removed.has(Number(meta.localId))) {
          const [sid, lowerName] = mKey.split("::");
          if (workspace.chapters[sid]) {
            workspace.chapters[sid] = workspace.chapters[sid].filter(c => c.toLowerCase() !== lowerName);
          }
          delete workspace.chapterMeta[mKey];
        }
      }
    }
    workspace.syncedCloudIds.chapters = [...new Set([...(workspace.syncedCloudIds.chapters || []), ...remoteChapIds])];
  }

  // 3. Tasks (+ Subtasks + CompletedAt)
  if (Array.isArray(cloud.tasks)) {
    const cloudTasks = cloud.tasks;
  const prevSyncedTasks = new Set((workspace.syncedCloudIds.tasks || []).map(Number));
  const remoteTaskIds = new Set(cloudTasks.map(t => Number(t.localId)).filter(Boolean));
  for (const item of cloudTasks) {
    const id = Number(item.localId);
    if (!id) continue;
    const mappedSubjId = subjectByName.get(String(item.subjectName || "").toLowerCase()) || null;
    const mappedSubs = Array.isArray(item.subtasks)
      ? item.subtasks.map(sub => ({
          id: makeId("subtask"),
          title: String(sub?.title || "").trim(),
          completed: Boolean(sub?.done)
        })).filter(s => s.title)
      : [];
    const existing = workspace.tasks.find(x => Number(x.localId) === id);
    if (!existing) {
      workspace.tasks.push({
        id: `task_cloud_${id}`,
        localId: id,
        title: item.title || "Study task",
        subjectId: mappedSubjId,
        chapter: null,
        estimatedMinutes: item.estimatedMinutes == null ? null : Number(item.estimatedMinutes),
        scheduledDateKey: item.scheduledDateKey || "",
        carryoverDismissed: Boolean(item.carryoverDismissed),
        status: item.status === "DONE" ? "DONE" : "PENDING",
        origin: item.origin || "MANUAL",
        subtasks: mappedSubs,
        completedAt: item.completedAtMs == null ? null : Number(item.completedAtMs),
        createdAt: Date.now()
      });
    } else {
      existing.title = item.title || existing.title;
      if (mappedSubjId) existing.subjectId = mappedSubjId;
      existing.estimatedMinutes = item.estimatedMinutes == null ? null : Number(item.estimatedMinutes);
      if (item.scheduledDateKey) existing.scheduledDateKey = item.scheduledDateKey;
      existing.carryoverDismissed = Boolean(item.carryoverDismissed);
      existing.status = item.status === "DONE" ? "DONE" : "PENDING";
      if (item.completedAtMs != null) existing.completedAt = Number(item.completedAtMs);
      else if (existing.status === "PENDING") existing.completedAt = null;
      if (Array.isArray(item.subtasks)) existing.subtasks = mappedSubs;
    }
  }
    if (prevSyncedTasks.size) {
      const removed = new Set([...prevSyncedTasks].filter(id => !remoteTaskIds.has(id)));
      if (removed.size) {
        workspace.tasks = workspace.tasks.filter(t => !(t.localId && removed.has(Number(t.localId))));
      }
    }
    workspace.syncedCloudIds.tasks = [...new Set([...(workspace.syncedCloudIds.tasks || []), ...remoteTaskIds])];
  }

  // 4. Focus Sessions (+ SessionTasks + AI Reflection)
  if (Array.isArray(cloud.sessions)) {
    const cloudSessions = cloud.sessions;
  const prevSyncedSessions = new Set((workspace.syncedCloudIds.sessions || []).map(Number));
  const remoteSessionIds = new Set(cloudSessions.map(s => Number(s.localId)).filter(Boolean));
  for (const item of cloudSessions) {
    const id = Number(item.localId);
    if (!id) continue;
    let session = workspace.sessions.find(x => Number(x.localId) === id);
    if (!session) {
      session = {
        id: `session_cloud_${id}`,
        localId: id,
        label: item.label || "Focus session",
        mode: item.mode || "TIMED",
        status: item.status || "COMPLETED",
        plannedDurationMinutes: item.plannedDurationMinutes == null ? null : Number(item.plannedDurationMinutes),
        startedAt: Number(item.startedAtMs || 0),
        endedAt: item.endedAtMs == null ? null : Number(item.endedAtMs),
        breakMsCompleted: Number(item.breakMsCompleted || 0),
        strictMode: Boolean(item.strictMode),
        summary: item.summaryText || "",
        summaryProvider: item.summaryProvider || "",
        shortBreaksUsed: 0,
        longBreaksUsed: 0
      };
      workspace.sessions.push(session);
    } else {
      session.label = item.label || session.label;
      session.mode = item.mode || session.mode;
      session.status = item.status || session.status;
      session.plannedDurationMinutes = item.plannedDurationMinutes == null ? null : Number(item.plannedDurationMinutes);
      if (item.endedAtMs != null) session.endedAt = Number(item.endedAtMs);
      session.breakMsCompleted = Number(item.breakMsCompleted ?? session.breakMsCompleted ?? 0);
      session.strictMode = Boolean(item.strictMode);
      if (item.summaryText) session.summary = item.summaryText;
      if (item.summaryProvider) session.summaryProvider = item.summaryProvider;
    }

    if (Array.isArray(item.sessionTasks) && item.sessionTasks.length) {
      workspace.sessionTasks = workspace.sessionTasks.filter(st => st.sessionId !== session.id);
      for (const rawTask of item.sessionTasks) {
        if (!rawTask?.title) continue;
        const linked = rawTask.studyTaskId
          ? workspace.tasks.find(t => Number(t.localId) === Number(rawTask.studyTaskId))
          : null;
        workspace.sessionTasks.push({
          id: makeId("sessiontask"),
          sessionId: session.id,
          sourceTaskId: linked?.id || null,
          title: rawTask.title,
          subjectId: subjectByName.get(String(rawTask.subjectName || "").toLowerCase()) || null,
          estimatedMinutes: Number(rawTask.estimatedMinutes || 25),
          completed: Boolean(rawTask.completed),
          createdAt: session.startedAt || Date.now()
        });
      }
    }
  }
  if (prevSyncedSessions.size) {
    const removed = new Set([...prevSyncedSessions].filter(id => !remoteSessionIds.has(id)));
    if (removed.size) {
      const removedIds = new Set(workspace.sessions.filter(s => s.localId && removed.has(Number(s.localId))).map(s => s.id));
      workspace.sessions = workspace.sessions.filter(s => !removedIds.has(s.id));
      workspace.sessionTasks = workspace.sessionTasks.filter(st => !removedIds.has(st.sessionId));
      if (removedIds.has(workspace.activeSessionId)) workspace.activeSessionId = null;
    }
  }
  workspace.syncedCloudIds.sessions = [...new Set([...(workspace.syncedCloudIds.sessions || []), ...remoteSessionIds])];
  }

  // 5. Calendar Events
  if (Array.isArray(cloud.events)) {
    const cloudEvents = cloud.events;
  const prevSyncedEvents = new Set((workspace.syncedCloudIds.events || []).map(Number));
  const remoteEventIds = new Set(cloudEvents.map(e => Number(e.localId)).filter(Boolean));
  for (const item of cloudEvents) {
    const id = Number(item.localId);
    if (!id) continue;
    const existing = workspace.calendarEvents.find(x => Number(x.localId) === id);
    if (!existing) {
      workspace.calendarEvents.push({
        id: `event_cloud_${id}`,
        localId: id,
        title: item.title || "Study Block",
        description: item.description || "",
        eventType: item.eventType || "STUDY",
        startDateTime: Number(item.startDateTime || 0),
        endDateTime: Number(item.endDateTime || 0),
        durationMinutes: Number(item.durationMinutes || 30),
        status: item.status || "PENDING"
      });
    } else {
      existing.title = item.title || existing.title;
      existing.description = item.description ?? existing.description;
      existing.eventType = item.eventType || existing.eventType;
      existing.startDateTime = Number(item.startDateTime || existing.startDateTime);
      existing.endDateTime = Number(item.endDateTime || existing.endDateTime);
      existing.durationMinutes = Number(item.durationMinutes || existing.durationMinutes);
      existing.status = item.status || existing.status;
    }
  }
  if (prevSyncedEvents.size) {
    const removed = new Set([...prevSyncedEvents].filter(id => !remoteEventIds.has(id)));
    if (removed.size) workspace.calendarEvents = workspace.calendarEvents.filter(e => !(e.localId && removed.has(Number(e.localId))));
  }
  workspace.syncedCloudIds.events = [...new Set([...(workspace.syncedCloudIds.events || []), ...remoteEventIds])];
  }

  // 6. Study Goals
  if (Array.isArray(cloud.goals)) {
    const cloudGoals = cloud.goals;
  const prevSyncedGoals = new Set((workspace.syncedCloudIds.goals || []).map(Number));
  const remoteGoalIds = new Set(cloudGoals.map(g => Number(g.localId)).filter(Boolean));
  for (const item of cloudGoals) {
    const id = Number(item.localId);
    if (!id) continue;
    const existing = workspace.studyGoals.find(x => Number(x.localId) === id);
    if (!existing) {
      workspace.studyGoals.push({
        id: `goal_cloud_${id}`,
        localId: id,
        title: item.title || "Study Goal",
        totalTarget: Number(item.totalTarget || 1),
        completedTarget: Number(item.completedTarget || 0),
        unit: item.unit || "questions",
        startDate: Number(item.startDate || 0),
        endDate: Number(item.endDate || 0),
        dailyTarget: Number(item.dailyTarget || 1),
        estimatedTotalMinutes: Number(item.estimatedTotalMinutes || 1),
        status: item.status || "ACTIVE"
      });
    } else {
      existing.title = item.title || existing.title;
      existing.totalTarget = Number(item.totalTarget || existing.totalTarget);
      existing.completedTarget = Number(item.completedTarget ?? existing.completedTarget);
      existing.unit = item.unit || existing.unit;
      existing.startDate = Number(item.startDate || existing.startDate);
      existing.endDate = Number(item.endDate || existing.endDate);
      existing.dailyTarget = Number(item.dailyTarget || existing.dailyTarget);
      existing.estimatedTotalMinutes = Number(item.estimatedTotalMinutes || existing.estimatedTotalMinutes);
      existing.status = item.status || existing.status;
    }
  }
  if (prevSyncedGoals.size) {
    const removed = new Set([...prevSyncedGoals].filter(id => !remoteGoalIds.has(id)));
    if (removed.size) workspace.studyGoals = workspace.studyGoals.filter(g => !(g.localId && removed.has(Number(g.localId))));
  }
  workspace.syncedCloudIds.goals = [...new Set([...(workspace.syncedCloudIds.goals || []), ...remoteGoalIds])];
  }

  // 7. Dashboard Widgets (adopt matching built-in template or upsert by localId)
  if (Array.isArray(cloud.widgets)) {
    const cloudWidgets = cloud.widgets;
    const prevSyncedWidgets = new Set((workspace.syncedCloudIds.widgets || []).map(Number));
    const remoteWidgetIds = new Set(cloudWidgets.map(w => Number(w.localId)).filter(Boolean));
    for (const item of cloudWidgets) {
      const id = Number(item.localId);
      if (!id) continue;
      let existing = workspace.widgets.find(w => Number(w.localId) === id);
      if (!existing && Number(item.localId) < 2000000000) {
        existing = workspace.widgets.find(w =>
          Number(w.localId) >= 2000000001 && Number(w.localId) <= 2000000007 &&
          w.kind === item.type && w.title.toLowerCase() === String(item.title || "").toLowerCase()
        );
        if (existing) existing.localId = id;
      }
      const mappedSubjectId = item.subjectName ? (subjectByName.get(String(item.subjectName).toLowerCase()) || null) : null;
      const presetTasks = Array.isArray(item.presetTasks)
        ? item.presetTasks.map(pt => ({ title: String(pt?.title || "").trim(), estimatedMinutes: Number(pt?.estimatedMinutes || 25) })).filter(pt => pt.title)
        : [];
      if (!existing) {
        workspace.widgets.push({
          id: `widget_cloud_${id}`,
          localId: id,
          title: item.title || "Focus shortcut",
          kind: item.type || "TIMER",
          action: item.action || "START_SESSION",
          icon: item.icon || "TIMER",
          accent: item.accent || "INDIGO",
          size: item.size || "SMALL",
          mode: item.mode || "TIMED",
          minutes: item.durationMinutes == null ? null : Number(item.durationMinutes),
          strict: item.strictMode !== false,
          subjectId: mappedSubjectId,
          progressRange: item.progressRange || "DAYS",
          sortOrder: Number(item.sortOrder ?? workspace.widgets.length),
          enabled: item.enabled !== false,
          presetTasks
        });
      } else {
        existing.title = item.title || existing.title;
        existing.kind = item.type || existing.kind;
        existing.action = item.action || existing.action;
        existing.icon = item.icon || existing.icon;
        existing.accent = item.accent || existing.accent;
        existing.size = item.size || existing.size;
        existing.mode = item.mode || existing.mode;
        existing.minutes = item.durationMinutes == null ? null : Number(item.durationMinutes);
        existing.strict = item.strictMode !== false;
        existing.subjectId = mappedSubjectId;
        existing.progressRange = item.progressRange || existing.progressRange;
        if (item.sortOrder != null) existing.sortOrder = Number(item.sortOrder);
        if (item.enabled !== undefined) existing.enabled = Boolean(item.enabled);
        existing.presetTasks = presetTasks;
      }
    }
    if (prevSyncedWidgets.size) {
      const removed = new Set([...prevSyncedWidgets].filter(id => !remoteWidgetIds.has(id)));
      if (removed.size) workspace.widgets = workspace.widgets.filter(w => !(w.localId && removed.has(Number(w.localId))));
    }
    workspace.widgets.sort((a, b) => Number(a.sortOrder ?? 0) - Number(b.sortOrder ?? 0));
    workspace.syncedCloudIds.widgets = [...new Set([...(workspace.syncedCloudIds.widgets || []), ...remoteWidgetIds])];
  }

  // 8. Presets
  if (Array.isArray(cloud.presets)) {
    const cloudPresets = cloud.presets;
    const prevSyncedPresets = new Set((workspace.syncedCloudIds.presets || []).map(Number));
    const remotePresetIds = new Set(cloudPresets.map(p => Number(p.localId)).filter(Boolean));
    for (const item of cloudPresets) {
      const id = Number(item.localId);
      if (!id) continue;
      const subjectIds = Array.isArray(item.subjectNames)
        ? item.subjectNames.map(n => subjectByName.get(String(n).toLowerCase())).filter(Boolean)
        : [];
      const tasks = Array.isArray(item.tasks)
        ? item.tasks.map(t => ({ title: String(t?.title || "").trim(), estimatedMinutes: Number(t?.estimatedMinutes || 25) })).filter(t => t.title)
        : [];
      const existing = workspace.presets.find(p => Number(p.localId) === id);
      if (!existing) {
        workspace.presets.push({
          id: `preset_cloud_${id}`,
          localId: id,
          name: item.name || "Preset",
          mode: item.mode || "TIMED",
          minutes: item.plannedDurationMinutes == null ? null : Number(item.plannedDurationMinutes),
          strictMode: item.strictMode !== false,
          subjectIds,
          tasks
        });
      } else {
        existing.name = item.name || existing.name;
        existing.mode = item.mode || existing.mode;
        existing.minutes = item.plannedDurationMinutes == null ? null : Number(item.plannedDurationMinutes);
        existing.strictMode = item.strictMode !== false;
        existing.subjectIds = subjectIds;
        existing.tasks = tasks;
      }
    }
    if (prevSyncedPresets.size) {
      const removed = new Set([...prevSyncedPresets].filter(id => !remotePresetIds.has(id)));
      if (removed.size) workspace.presets = workspace.presets.filter(p => !(p.localId && removed.has(Number(p.localId))));
    }
    workspace.syncedCloudIds.presets = [...new Set([...(workspace.syncedCloudIds.presets || []), ...remotePresetIds])];
  }

  // 9. Chrome Website Shield Rules
  if (Array.isArray(cloud.shieldRules)) {
    const chromeRules = cloud.shieldRules.filter(r => r.platform === "CHROME" || r.platform === "ALL");
    const prevRules = new Set(workspace.syncedCloudIds.shieldRules || []);
    const remoteRuleIds = new Set(chromeRules.map(r => r.documentId));
    for (const r of chromeRules) {
      const domain = String(r.identifier || "").trim().toLowerCase();
      if (!domain) continue;
      if (r.ruleType === "ALLOWED") {
        workspace.blockedSites = workspace.blockedSites.filter(s => s.domain !== domain);
        if (!workspace.allowedSites.some(s => s.domain === domain)) {
          workspace.allowedSites.push({ id: makeId("site"), domain, blockedDuringBreak: false });
        }
      } else {
        workspace.allowedSites = workspace.allowedSites.filter(s => s.domain !== domain);
        const existing = workspace.blockedSites.find(s => s.domain === domain);
        if (!existing) {
          workspace.blockedSites.push({ id: makeId("site"), domain, blockedDuringBreak: Boolean(r.blockedDuringBreak) });
        } else {
          existing.blockedDuringBreak = Boolean(r.blockedDuringBreak);
        }
      }
    }
    if (prevRules.size) {
      for (const oldId of prevRules) {
        if (!remoteRuleIds.has(oldId)) {
          workspace.blockedSites = workspace.blockedSites.filter(s => shieldDocId("BLOCKED", s.domain) !== oldId);
          workspace.allowedSites = workspace.allowedSites.filter(s => shieldDocId("ALLOWED", s.domain) !== oldId);
        }
      }
    }
    workspace.syncedCloudIds.shieldRules = [...new Set([...(workspace.syncedCloudIds.shieldRules || []), ...remoteRuleIds])];
  }

  // Advance local ID allocators safely past every synced record
  workspace.nextTaskLocalId = Math.max(Number(workspace.nextTaskLocalId || 2000000000), ...workspace.tasks.map(x => Number(x.localId || 0) + 1));
  workspace.nextSessionLocalId = Math.max(Number(workspace.nextSessionLocalId || 2000000000), ...workspace.sessions.map(x => Number(x.localId || 0) + 1));
  workspace.nextEventLocalId = Math.max(Number(workspace.nextEventLocalId || 2000000000), ...workspace.calendarEvents.map(x => Number(x.localId || 0) + 1));
  workspace.nextGoalLocalId = Math.max(Number(workspace.nextGoalLocalId || 2000000000), ...workspace.studyGoals.map(x => Number(x.localId || 0) + 1));
  workspace.nextWidgetLocalId = Math.max(Number(workspace.nextWidgetLocalId || 2000000020), ...workspace.widgets.map(x => Number(x.localId || 0) + 1));
  workspace.nextPresetLocalId = Math.max(Number(workspace.nextPresetLocalId || 2000000000), ...workspace.presets.map(x => Number(x.localId || 0) + 1));
  workspace.nextSubjectLocalId = Math.max(Number(workspace.nextSubjectLocalId || 2000000020), ...workspace.subjects.map(x => Number(x.localId || 0) + 1));
  workspace.nextChapterLocalId = Math.max(Number(workspace.nextChapterLocalId || 2000000100), ...Object.values(workspace.chapterMeta || {}).map(m => Number(m?.localId || 0) + 1));

  // 10. Preferences & Break Config
  if (cloud.preferences) {
    const p = cloud.preferences;
    workspace.settings.theme = (p.themeMode || "DARK").toLowerCase();
    workspace.settings.strictDefault = Boolean(p.strictDefault);
    workspace.settings.autoSummaryEnabled = Boolean(p.autoSummaryEnabled);
    if (p.assistantBubbleEnabled !== undefined) workspace.settings.assistantBubbleEnabled = Boolean(p.assistantBubbleEnabled);
    workspace.settings.voiceOfflineOnly = Boolean(p.voiceOfflineOnly);
    workspace.settings.blockYoutubeShorts = p.blockYoutubeShorts || "DURING_SESSIONS";
    if (p.blockYoutubeApp !== undefined) workspace.settings.blockYoutubeSite = Boolean(p.blockYoutubeApp);
    if (p.blockYoutubeAppDuringBreaks !== undefined) workspace.settings.blockYoutubeSiteDuringBreaks = Boolean(p.blockYoutubeAppDuringBreaks);
    if (p.skipYoutubeHomeFeed !== undefined) workspace.settings.skipYoutubeHomeFeed = Boolean(p.skipYoutubeHomeFeed);
    if (p.blockAllExceptAllowed !== undefined) workspace.settings.blockAllExceptAllowed = Boolean(p.blockAllExceptAllowed);
    if (p.autoLaunchSnapGpt !== undefined) workspace.settings.autoLaunchSnapGpt = Boolean(p.autoLaunchSnapGpt);
    if (p.snapGptPackage) workspace.settings.snapGptPackage = p.snapGptPackage;
    if (p.earnedBreaksEnabled !== undefined) workspace.settings.earnedBreaksEnabled = Boolean(p.earnedBreaksEnabled);
    if (p.tasksForShortBreak != null) workspace.settings.defaultShortTasks = Number(p.tasksForShortBreak);
    if (p.shortBreakMinutes != null) workspace.settings.defaultShortMinutes = Number(p.shortBreakMinutes);
    if (p.tasksForLongBreak != null) workspace.settings.defaultLongTasks = Number(p.tasksForLongBreak);
    if (p.longBreakMinutes != null) workspace.settings.defaultLongMinutes = Number(p.longBreakMinutes);
    if (p.shortsDailyLimitEnabled !== undefined) workspace.settings.shortsDailyLimitEnabled = Boolean(p.shortsDailyLimitEnabled);
    if (p.shortsDailyLimit != null) workspace.settings.shortsDailyLimit = Math.max(1, Math.min(500, Number(p.shortsDailyLimit)));
  }
  return workspace;
}
