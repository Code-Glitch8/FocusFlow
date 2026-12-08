import { makeId, saveWorkspace } from "./store.js";
import { computeSession, computeEarnedBreaks } from "./domain.js";

export async function startFocus(workspace, options = {}) {
  if (workspace.activeSessionId) throw new Error("A focus session is already running.");
  const now = Date.now();
  const localId = Number(workspace.nextSessionLocalId || 1);
  workspace.nextSessionLocalId = localId + 1;
  const session = {
    id: makeId("session"), localId,
    label: options.label || "Focus session",
    mode: options.mode === "OPEN_ENDED" ? "OPEN_ENDED" : "TIMED",
    status: "ACTIVE",
    plannedDurationMinutes: options.mode === "OPEN_ENDED" ? null : Math.max(1, Number(options.minutes || 25)),
    startedAt: now, endedAt: null, strictMode: options.strictMode ?? workspace.settings.strictDefault,
    breakMsCompleted: 0, breakStartedAt: null, breakEndsAt: null,
    shortBreaksUsed: 0, longBreaksUsed: 0,
    pausedAt: null, pausedElapsedMs: 0
  };
  workspace.sessions.unshift(session);
  workspace.activeSessionId = session.id;
  workspace.sessionTasks = workspace.sessionTasks.filter(t => t.sessionId !== session.id);
  for (const draft of options.tasks || []) {
    workspace.sessionTasks.push({ ...draft, id: makeId("sessiontask"), sessionId: session.id, completed: false, createdAt: now });
  }
  await saveWorkspace(workspace);
  return session;
}

export async function finishSession(workspace, session, status = "COMPLETED") {
  if (!session || session.status !== "ACTIVE") return;
  const now = Date.now();
  const time = computeSession(session, now);
  session.status = status;
  session.endedAt = session.pausedAt || now;
  session.breakMsCompleted = time.breakElapsedMs;
  session.breakStartedAt = null;
  session.breakEndsAt = null;
  workspace.activeSessionId = null;
  await saveWorkspace(workspace);
}

export async function startBreak(workspace, session, kind = "SHORT") {
  if (!session || session.status !== "ACTIVE") throw new Error("No active focus session.");
  if (session.pausedAt) throw new Error("Resume your focus session before taking a break.");
  if (session.breakStartedAt) throw new Error("A break is already running.");
  const tasks = workspace.sessionTasks.filter(t => t.sessionId === session.id && t.completed).length;
  const earned = computeEarnedBreaks(tasks, session.shortBreaksUsed, session.longBreaksUsed, workspace.settings);
  const available = kind === "LONG" ? earned.longAvailable : earned.shortAvailable;
  if (available < 1) throw new Error(`Complete more session tasks to earn a ${kind.toLowerCase()} break.`);
  const mins = kind === "LONG" ? Number(workspace.settings.defaultLongMinutes || 15) : Number(workspace.settings.defaultShortMinutes || 5);
  const now = Date.now();
  session.breakStartedAt = now;
  session.breakEndsAt = now + mins * 60000;
  if (kind === "LONG") session.longBreaksUsed++;
  else session.shortBreaksUsed++;
  await saveWorkspace(workspace);
  return session;
}

export async function endBreak(workspace, session) {
  if (!session?.breakStartedAt || !session?.breakEndsAt) return;
  const now = Date.now();
  session.breakMsCompleted = Number(session.breakMsCompleted || 0) + Math.max(0, Math.min(now, session.breakEndsAt) - session.breakStartedAt);
  session.breakStartedAt = null;
  session.breakEndsAt = null;
  await saveWorkspace(workspace);
}

export async function toggleTask(workspace, sessionId, taskId) {
  const task = workspace.sessionTasks.find(t => t.id === taskId && t.sessionId === sessionId);
  if (!task) return;
  task.completed = !task.completed;
  task.completedAt = task.completed ? Date.now() : null;
  const linked = workspace.tasks.find(t => t.id === task.sourceTaskId);
  if (linked) linked.status = task.completed ? "DONE" : "PENDING";
  await saveWorkspace(workspace);
}
