import { CONFIG } from "./config.js";
import { getFirebaseIdToken } from "./auth.js";

const ROOT = "https://firestore.googleapis.com/v1/projects";

function databaseRoot() {
  if (!CONFIG.firebaseProjectId || CONFIG.firebaseProjectId.startsWith("YOUR_")) throw new Error("Set firebaseProjectId in lib/config.js.");
  const database = encodeURIComponent(CONFIG.firestoreDatabaseId || "(default)");
  return `${ROOT}/${encodeURIComponent(CONFIG.firebaseProjectId)}/databases/${database}/documents`;
}

function encodeValue(value) {
  if (value === null || value === undefined) return { nullValue: null };
  if (typeof value === "boolean") return { booleanValue: value };
  if (typeof value === "number") return Number.isInteger(value) ? { integerValue: String(value) } : { doubleValue: value };
  if (Array.isArray(value)) return { arrayValue: { values: value.map(encodeValue) } };
  if (typeof value === "object") return { mapValue: { fields: Object.fromEntries(Object.entries(value).map(([k,v]) => [k, encodeValue(v)])) } };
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
  if ("mapValue" in value) return Object.fromEntries(Object.entries(value.mapValue.fields || {}).map(([k,v]) => [k, decodeValue(v)]));
  return null;
}

function decodeDocument(document) {
  const fields = Object.fromEntries(Object.entries(document.fields || {}).map(([k,v]) => [k, decodeValue(v)]));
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

export async function patchDocument(documentPath, data) {
  const existing = await getDocument(documentPath);
  const fields = Object.fromEntries(Object.entries(data)
    .filter(([, value]) => value !== null && value !== undefined)
    .map(([key, value]) => [key, encodeValue(value)]));
  // A masked field omitted from the update map is deleted. This mirrors Android's
  // FieldValue.delete() behavior for optional duration / end-time fields.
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
  await patchDocument(path, profile);
}

export async function pullAndroidWorkspace(uid) {
  const [tasks, sessions, events, goals, preferences] = await Promise.all([
    listDocuments(`users/${uid}/studyTasks`),
    listDocuments(`users/${uid}/focusSessions`),
    listDocuments(`users/${uid}/calendarEvents`),
    listDocuments(`users/${uid}/studyGoals`),
    getDocument(`users/${uid}/preferences/workspace`)
  ]);
  return { tasks, sessions, events, goals, preferences };
}

export async function pushAndroidWorkspace(uid, workspace, cloud = { tasks: [], sessions: [], events: [], goals: [] }) {
  const jobs = [];
  const cloudTasks = new Map((cloud.tasks || []).map(item => [Number(item.localId), item]));
  for (const task of workspace.tasks) {
    if (!task.localId) continue;
    const payload = {
      ...(cloudTasks.has(Number(task.localId)) ? {} : { localId: task.localId }),
      title: String(task.title || "Study task").slice(0, 200),
      subjectName: workspace.subjects.find(s => s.id === task.subjectId)?.name || "",
      estimatedMinutes: task.estimatedMinutes == null ? null : Math.max(1, Math.min(600, Number(task.estimatedMinutes))),
      scheduledDateKey: String(task.scheduledDateKey || "").slice(0, 10),
      carryoverDismissed: Boolean(task.carryoverDismissed),
      status: task.status === "DONE" ? "DONE" : "PENDING",
      origin: ["MANUAL", "AI_TEXT", "AI_VOICE"].includes(task.origin) ? task.origin : "MANUAL"
    };
    jobs.push(patchDocument(`users/${uid}/studyTasks/task_${task.localId}`, payload));
  }
  const cloudSessions = new Map((cloud.sessions || []).map(item => [Number(item.localId), item]));
  for (const session of workspace.sessions) {
    if (!session.localId) continue;
    const existing = cloudSessions.get(Number(session.localId));
    const payload = existing ? (existing.status === "ACTIVE" ? {
      label: String(session.label || "Focus session").slice(0, 120),
      mode: session.mode === "OPEN_ENDED" ? "OPEN_ENDED" : "TIMED",
      status: ["ACTIVE", "COMPLETED", "ABANDONED"].includes(session.status) ? session.status : "ABANDONED",
      plannedDurationMinutes: session.plannedDurationMinutes == null ? null : Math.max(1, Math.min(720, Number(session.plannedDurationMinutes))),
      endedAtMs: session.endedAt == null ? null : Math.max(0, Number(session.endedAt)),
      breakMsCompleted: Math.max(0, Number(session.breakMsCompleted || 0)),
      strictMode: Boolean(session.strictMode)
    } : {
      // Android locks terminal session status and end time; only mutable metadata is synced.
      label: String(session.label || "Focus session").slice(0, 120),
      plannedDurationMinutes: session.plannedDurationMinutes == null ? null : Math.max(1, Math.min(720, Number(session.plannedDurationMinutes))),
      breakMsCompleted: Math.max(0, Number(session.breakMsCompleted || 0))
    }) : {
      localId: session.localId,
      label: String(session.label || "Focus session").slice(0, 120),
      mode: session.mode === "OPEN_ENDED" ? "OPEN_ENDED" : "TIMED",
      status: ["ACTIVE", "COMPLETED", "ABANDONED"].includes(session.status) ? session.status : "ABANDONED",
      plannedDurationMinutes: session.plannedDurationMinutes == null ? null : Math.max(1, Math.min(720, Number(session.plannedDurationMinutes))),
      startedAtMs: Math.max(0, Number(session.startedAt || 0)),
      endedAtMs: session.endedAt == null ? null : Math.max(0, Number(session.endedAt)),
      breakMsCompleted: Math.max(0, Number(session.breakMsCompleted || 0)),
      strictMode: Boolean(session.strictMode)
    };
    jobs.push(patchDocument(`users/${uid}/focusSessions/session_${session.localId}`, payload));
  }
  const cloudEvents = new Map((cloud.events || []).map(item => [Number(item.localId), item]));
  for (const event of workspace.calendarEvents) {
    if (!event.localId) continue;
    const payload = {
      ...(cloudEvents.has(Number(event.localId)) ? {} : { localId: event.localId }),
      title: String(event.title || "Study Block").slice(0, 150),
      description: String(event.description || "").slice(0, 500),
      eventType: ["STUDY", "PW_CLASS", "SCHOOL_CLASS", "HOLIDAY", "REVISION", "BREAK", "OTHER"].includes(event.eventType) ? event.eventType : "STUDY",
      startDateTime: Number(event.startDateTime || 0),
      endDateTime: Number(event.endDateTime || event.startDateTime || 0),
      durationMinutes: Math.max(1, Math.min(1440, Number(event.durationMinutes || 30))),
      status: ["PENDING", "COMPLETED", "RESCHEDULED", "CANCELLED"].includes(event.status) ? event.status : "PENDING"
    };
    jobs.push(patchDocument(`users/${uid}/calendarEvents/event_${event.localId}`, payload));
  }
  const cloudGoals = new Map((cloud.goals || []).map(item => [Number(item.localId), item]));
  for (const goal of workspace.studyGoals) {
    if (!goal.localId) continue;
    const payload = {
      ...(cloudGoals.has(Number(goal.localId)) ? {} : { localId: goal.localId }),
      title: String(goal.title || "Study Goal").slice(0, 150),
      totalTarget: Math.max(1, Number(goal.totalTarget || 1)),
      completedTarget: Math.max(0, Number(goal.completedTarget || 0)),
      unit: String(goal.unit || "questions").slice(0, 40),
      startDate: Number(goal.startDate || Date.now()),
      endDate: Number(goal.endDate || Date.now()),
      dailyTarget: Math.max(1, Number(goal.dailyTarget || 1)),
      estimatedTotalMinutes: Math.max(1, Number(goal.estimatedTotalMinutes || 1)),
      status: ["ACTIVE", "COMPLETED", "ARCHIVED"].includes(goal.status) ? goal.status : "ACTIVE"
    };
    jobs.push(patchDocument(`users/${uid}/studyGoals/goal_${goal.localId}`, payload));
  }
  const settings = workspace.settings;
  jobs.push(patchDocument(`users/${uid}/preferences/workspace`, {
    themeMode: ["DARK", "LIGHT", "SYSTEM"].includes(settings.theme?.toUpperCase()) ? settings.theme.toUpperCase() : "DARK",
    strictDefault: Boolean(settings.strictDefault),
    assistantBubbleEnabled: Boolean(cloud.preferences?.assistantBubbleEnabled ?? true),
    autoSummaryEnabled: Boolean(settings.autoSummaryEnabled),
    // Chrome's browser speech API cannot guarantee offline recognition. Preserve
    // the Android-only preference rather than silently changing it from desktop.
    voiceOfflineOnly: Boolean(cloud.preferences?.voiceOfflineOnly ?? false),
    blockYoutubeShorts: ["OFF", "DURING_SESSIONS", "ALWAYS"].includes(settings.blockYoutubeShorts) ? settings.blockYoutubeShorts : "DURING_SESSIONS"
  }));
  await Promise.all(jobs);
}

export function mergeAndroidSnapshot(workspace, cloud) {
  const subjectByName = new Map(workspace.subjects.map(s => [s.name.toLowerCase(), s.id]));
  const localTaskIds = new Set(workspace.tasks.map(x => Number(x.localId)).filter(Boolean));
  for (const item of cloud.tasks) {
    const id = Number(item.localId);
    if (!id || localTaskIds.has(id)) continue;
    workspace.tasks.push({
      id: `task_cloud_${id}`,
      localId: id,
      title: item.title || "Study task",
      subjectId: subjectByName.get((item.subjectName || "").toLowerCase()) || null,
      estimatedMinutes: item.estimatedMinutes == null ? null : Number(item.estimatedMinutes),
      scheduledDateKey: item.scheduledDateKey || "",
      carryoverDismissed: Boolean(item.carryoverDismissed),
      status: item.status === "DONE" ? "DONE" : "PENDING",
      origin: item.origin || "MANUAL",
      subtasks: [],
      createdAt: Date.now()
    });
  }
  const localSessionIds = new Set(workspace.sessions.map(x => Number(x.localId)).filter(Boolean));
  for (const item of cloud.sessions) {
    const id = Number(item.localId);
    if (!id || localSessionIds.has(id)) continue;
    workspace.sessions.push({
      id: `session_cloud_${id}`, localId: id, label: item.label || "Focus session", mode: item.mode || "TIMED",
      status: item.status || "COMPLETED", plannedDurationMinutes: item.plannedDurationMinutes == null ? null : Number(item.plannedDurationMinutes),
      startedAt: Number(item.startedAtMs || 0), endedAt: item.endedAtMs == null ? null : Number(item.endedAtMs),
      breakMsCompleted: Number(item.breakMsCompleted || 0), strictMode: Boolean(item.strictMode), shortBreaksUsed: 0, longBreaksUsed: 0
    });
  }
  const localEventIds = new Set(workspace.calendarEvents.map(x => Number(x.localId)).filter(Boolean));
  for (const item of cloud.events) {
    const id = Number(item.localId);
    if (!id || localEventIds.has(id)) continue;
    workspace.calendarEvents.push({ id: `event_cloud_${id}`, localId: id, title: item.title || "Study Block", description: item.description || "", eventType: item.eventType || "STUDY", startDateTime: Number(item.startDateTime || 0), endDateTime: Number(item.endDateTime || 0), durationMinutes: Number(item.durationMinutes || 30), status: item.status || "PENDING" });
  }
  const localGoalIds = new Set(workspace.studyGoals.map(x => Number(x.localId)).filter(Boolean));
  for (const item of cloud.goals) {
    const id = Number(item.localId);
    if (!id || localGoalIds.has(id)) continue;
    workspace.studyGoals.push({ id: `goal_cloud_${id}`, localId: id, title: item.title || "Study Goal", totalTarget: Number(item.totalTarget || 1), completedTarget: Number(item.completedTarget || 0), unit: item.unit || "questions", startDate: Number(item.startDate || 0), endDate: Number(item.endDate || 0), dailyTarget: Number(item.dailyTarget || 1), estimatedTotalMinutes: Number(item.estimatedTotalMinutes || 1), status: item.status || "ACTIVE" });
  }
  workspace.nextTaskLocalId = Math.max(Number(workspace.nextTaskLocalId || 1), ...workspace.tasks.map(x => Number(x.localId || 0) + 1), 1);
  workspace.nextSessionLocalId = Math.max(Number(workspace.nextSessionLocalId || 1), ...workspace.sessions.map(x => Number(x.localId || 0) + 1), 1);
  workspace.nextEventLocalId = Math.max(Number(workspace.nextEventLocalId || 1), ...workspace.calendarEvents.map(x => Number(x.localId || 0) + 1), 1);
  workspace.nextGoalLocalId = Math.max(Number(workspace.nextGoalLocalId || 1), ...workspace.studyGoals.map(x => Number(x.localId || 0) + 1), 1);
  if (cloud.preferences) {
    const p = cloud.preferences;
    workspace.settings.theme = (p.themeMode || "DARK").toLowerCase();
    workspace.settings.strictDefault = Boolean(p.strictDefault);
    workspace.settings.autoSummaryEnabled = Boolean(p.autoSummaryEnabled);
    workspace.settings.voiceOfflineOnly = Boolean(p.voiceOfflineOnly);
    workspace.settings.blockYoutubeShorts = p.blockYoutubeShorts || "DURING_SESSIONS";
  }
  return workspace;
}
