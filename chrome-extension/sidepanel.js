import { loadWorkspace, saveWorkspace, makeId, todayKey, STORE_KEY } from "./lib/store.js";
import { parseStudyPlan, computeSession, computeEarnedBreaks, formatClock, formatMinutes, computeStats } from "./lib/domain.js";
import { buildMonth, indianHoliday, dateFromKey, dateAtTime, dateKey, suggestedSchoolPwEvents, parsePlanInstructions, distributeGoal } from "./lib/calendar.js";
import { startFocus, finishSession, startBreak, endBreak, toggleTask } from "./lib/timer.js";
import { getAuthState, signInWithGoogle, signOut } from "./lib/auth.js";
import { ensureUserProfile, pullAndroidWorkspace, pushAndroidWorkspace, mergeAndroidSnapshot, deleteDocument } from "./lib/firestore.js";
import { testProvider, requestProviderPermission, extractStudyTasks, generateSessionSummary } from "./lib/ai.js";
import { hostFromUrl, domainMatches } from "./lib/shield.js";

const $ = (selector, root = document) => root.querySelector(selector);
const $$ = (selector, root = document) => [...root.querySelectorAll(selector)];
const app = $("#app");
const main = $("#mainContent");
const modalRoot = $("#modalRoot");
const authGate = $("#authGate");
const workspaceShell = $("#workspaceShell");
let workspace;
let auth;
let page = "home";
let selectedDate = todayKey();
let monthCursor = dateFromKey(todayKey());
let toastTimer;
let speechRecognition;
let activeTaskView = "today";

function esc(value) {
  return String(value ?? "").replace(/[&<>"']/g, char => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[char]));
}
function toast(message) {
  const node = $("#toast");
  node.textContent = message;
  node.classList.add("show");
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => node.classList.remove("show"), 2600);
}
function activeSession() {
  return workspace?.sessions.find(s => s.id === workspace.activeSessionId && s.status === "ACTIVE") || null;
}
function activeProvider() {
  if (workspace.activeProviderId === "LOCAL") return null;
  return workspace.aiProviders.find(p => p.id === workspace.activeProviderId) || workspace.aiProviders[0] || null;
}
function pageHead(title, subtitle, extra = "") {
  return `<div class="page-head"><div><p class="eyebrow">FOCUSFLOW / ${esc(page.toUpperCase())}</p><h1>${title}</h1><p>${subtitle}</p></div>${extra}</div>`;
}
function emptyState(message) { return `<div class="empty">${esc(message)}</div>`; }
function metric(value, label) { return `<div class="metric"><div class="metric-value">${esc(value)}</div><div class="metric-label">${esc(label)}</div></div>`; }
function button(action, label, cls = "btn") { return `<button class="${cls}" data-action="${esc(action)}">${label}</button>`; }
function taskRow(task, { session = false } = {}) {
  const checked = task.status === "DONE" || task.completed;
  const subtaskSummary = !session && task.subtasks?.length ? `<div class="subtask-list">${task.subtasks.map(sub => {
    const item = typeof sub === "string" ? { id: sub, title: sub, completed: false } : sub;
    return `<label class="subtask-row"><input type="checkbox" data-action="toggle-subtask" data-id="${esc(task.id)}" data-subtask-id="${esc(item.id)}" ${item.completed ? "checked" : ""}><span class="${item.completed ? "subtask-done" : ""}">${esc(item.title)}</span></label>`;
  }).join("")}</div>` : "";
  const actions = session ? "" : `<div class="row task-actions"><button class="icon-btn" title="Edit task" data-action="edit-task" data-id="${esc(task.id)}">✎</button><button class="icon-btn" title="Delete task" data-action="delete-task" data-id="${esc(task.id)}">×</button></div>`;
  return `<div class="list-item"><input class="check" type="checkbox" data-action="${session ? "toggle-session-task" : "toggle-task"}" data-id="${esc(task.id)}" ${checked ? "checked" : ""}><div class="grow"><strong style="${checked ? "text-decoration:line-through;opacity:.58" : ""}">${esc(task.title)}</strong><small>${esc(task.subjectId ? workspace.subjects.find(s => s.id === task.subjectId)?.name || "Subject" : "Unassigned")}${task.chapter ? ` · ${esc(task.chapter)}` : ""}${task.estimatedMinutes ? ` · ~${esc(task.estimatedMinutes)}m` : " · Untimed"}</small>${subtaskSummary}</div>${task.status === "DONE" || task.completed ? `<span class="pill good">DONE</span>` : `<span class="pill">PENDING</span>`}${actions}</div>`;
}
function activeTimerCard(session, compact = false) {
  const time = computeSession(session);
  const planned = time.plannedMs || 0;
  const progress = planned ? Math.min(100, Math.round(time.focusElapsedMs / planned * 100)) : 0;
  const display = time.isOnBreak ? formatClock(time.breakRemainingMs) : time.remainingMs == null ? formatClock(time.focusElapsedMs) : formatClock(time.remainingMs);
  return `<div class="card"><div class="row between"><div><p class="eyebrow">${time.isOnBreak ? "BREAK IN PROGRESS" : "FOCUS SESSION ACTIVE"}</p><div class="card-title">${esc(session.label)}</div></div><span class="pill ${session.strictMode ? "warn" : "good"}">${session.strictMode ? "STRICT SHIELD" : "RELAXED"}</span></div><div class="timer-face"><div class="timer-value">${display}</div><div class="timer-label">${time.isOnBreak ? "BREAK TIME REMAINING" : session.mode === "OPEN_ENDED" ? "FOCUS TIME ELAPSED" : "TIME REMAINING"}</div></div>${!time.isOnBreak && planned ? `<div class="progress"><span style="width:${progress}%"></span></div>` : ""}<div class="row wrap">${button("pause-session", session.pausedAt ? "Resume" : "Pause", "btn ghost")} ${button("open-focus", "Focus view", "btn")}</div>${compact ? "" : `<p class="section-note">${time.isOnBreak ? "Your focus session resumes when this break ends." : "Keep this panel open to see the timer update. The session itself stays saved if the panel closes."}</p>`}</div>`;
}

function renderAuth() {
  workspaceShell.classList.add("hidden");
  authGate.classList.remove("hidden");
  authGate.innerHTML = `<div class="auth-panel"><div class="brand-mark">F</div><p class="eyebrow">YOUR STUDY SPACE, CONNECTED</p><h1>Welcome to FocusFlow</h1><p>Sign in with the same Google account used in the Android FocusFlow app to connect the supported cloud workspace.</p><div class="feature-row"><strong>Google account sign-in</strong><div class="small muted">One-tap Google sign-in with your existing FocusFlow account.</div></div><div class="feature-row"><strong>Study workspace sync</strong><div class="small muted">Tasks, sessions, calendar events, study goals and supported preferences can sync with Android.</div></div><div class="feature-row"><strong>Local-first browser tools</strong><div class="small muted">The planner, timer, tasks, site shield and settings remain available in this browser.</div></div><button id="googleSignIn" class="btn primary full">Continue with Google</button><button id="continueLocal" class="btn ghost full" style="margin-top:8px">Continue without signing in</button><p class="tiny muted">Local mode keeps your workspace in this Chrome profile. Sign in later to enable Android cloud sync. This extension uses Google as the sign-in choice. A Firebase Auth token exchange is used behind the scenes only because the existing Android Firestore security rules are tied to Firebase user IDs.</p><p class="tiny muted" id="authError"></p></div>`;
  $("#googleSignIn").addEventListener("click", async () => {
    const btn = $("#googleSignIn"); btn.disabled = true; btn.textContent = "Connecting to Google…";
    try {
      auth = await signInWithGoogle();
      workspaceShell.classList.remove("hidden"); authGate.classList.add("hidden");
      try { await syncCloud({ quiet: true }); } catch (syncError) { toast(`Signed in. Cloud sync needs attention: ${syncError.message}`); }
      render();
    } catch (error) { $("#authError").textContent = error.message; btn.disabled = false; btn.textContent = "Continue with Google"; }
  });
  $("#continueLocal").addEventListener("click", async () => {
    workspaceShell.classList.remove("hidden"); authGate.classList.add("hidden"); render();
    await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
  });
}

function renderHome() {
  const session = activeSession();
  const stats = computeStats(workspace);
  const today = todayKey(workspace.settings.timezone);
  const todos = workspace.tasks.filter(t => t.scheduledDateKey === today && t.status !== "DONE");
  const done = workspace.tasks.filter(t => t.scheduledDateKey === today && t.status === "DONE");
  const quote = ["Small steps, repeated daily, build momentum.", "Start with the next task, not the whole mountain.", "Consistency makes difficult work feel manageable."][Number(today.slice(-2)) % 3];
  const widgets = workspace.widgets.filter(w => w.enabled).slice(0, 8);
  return `${pageHead(`Good ${Number(new Intl.DateTimeFormat("en-IN", { timeZone: workspace.settings.timezone, hour: "2-digit", hourCycle: "h23" }).format(new Date())) < 12 ? "morning" : Number(new Intl.DateTimeFormat("en-IN", { timeZone: workspace.settings.timezone, hour: "2-digit", hourCycle: "h23" }).format(new Date())) < 17 ? "afternoon" : "evening"}`, new Date().toLocaleDateString("en-IN", { timeZone: workspace.settings.timezone, weekday:"long", day:"numeric", month:"long" }), `<span class="pill">${esc(auth?.email || "LOCAL")}</span>`)}
    ${session ? activeTimerCard(session, true) : `<div class="card"><div class="row between"><div><p class="eyebrow">READY WHEN YOU ARE</p><div class="card-title">Make this study block count.</div><p class="section-note">Start a timed session, go open-ended, or describe your plan below.</p></div><div class="brand-mark small">F</div></div><div class="row wrap">${button("start-25", "Start Focus 25", "btn primary")} ${button("start-open", "Open focus", "btn")}</div></div>`}
    <div class="grid-2">${metric(formatMinutes(stats.todayFocusMinutes), "FOCUSED TODAY")}${metric(String(done.length), "TASKS COMPLETED")}${metric(String(todos.length), "TASKS LEFT")}${metric(`${stats.streakDays} days`, "STUDY STREAK")}</div>
    <div class="card"><div class="card-title">Quick Study Start <span class="pill">AI + LOCAL</span></div><p class="section-note">Type or dictate exactly what you plan to study. FocusFlow extracts tasks and estimates time when the plan provides enough information.</p><div class="field"><textarea id="quickPlan" class="textarea" placeholder="e.g. Solve 20 Physics PYQs and revise thermodynamics for 45 minutes"></textarea></div><div class="row wrap"><button class="btn ghost" data-action="voice" data-target="quickPlan">🎙 Dictate</button><button class="btn" data-action="extract-plan">Preview tasks</button><button class="btn primary" data-action="quick-start">Start focus</button></div><div id="planPreview"></div></div>
    <div class="card"><div class="card-title">Today's To-Do <span class="pill">${done.length}/${done.length + todos.length}</span></div><div class="progress"><span style="width:${done.length + todos.length ? Math.round(done.length/(done.length+todos.length)*100) : 0}%"></span></div>${[...done, ...todos].length ? `<div class="list">${[...done, ...todos].slice(0, 7).map(t => taskRow(t)).join("")}</div>` : emptyState("Nothing planned for today yet. Add a task or dictate your list.")}<div class="row between" style="margin-top:10px">${button("add-task", "+ Add task", "btn")} ${button("go-tasks", "View all tasks →", "btn ghost")}</div></div>
    <div class="card"><div class="card-title">Your shortcuts <span class="muted tiny">CUSTOMIZABLE</span></div><div class="grid-2">${widgets.map(w => `<button class="subject-chip" data-action="run-widget" data-id="${esc(w.id)}"><strong>${esc(w.title)}</strong><div class="tiny muted">${esc(w.kind.replaceAll("_"," "))}${w.minutes ? ` · ${esc(w.minutes)}m` : ""}</div></button>`).join("")}</div><div class="row" style="margin-top:10px">${button("go-widgets", "Manage widgets", "btn ghost")}</div></div>
    <div class="card"><div class="card-title">A note for today</div><p class="small muted">“${esc(quote)}”</p></div>`;
}

function renderFocus() {
  const session = activeSession();
  if (!session) {
    const presets = workspace.presets;
    return `${pageHead("Focus", "Choose a session mode and prepare your task list.")}
      <div class="grid-2"><div class="card"><p class="eyebrow">TIMED</p><div class="metric-value">25:00</div><p class="section-note">A focused block with a clear finish time.</p>${button("start-25", "Start Focus 25", "btn primary full")}</div><div class="card"><p class="eyebrow">OPEN-ENDED</p><div class="metric-value">∞</div><p class="section-note">Track elapsed time without a fixed deadline.</p>${button("start-open", "Start open focus", "btn full")}</div></div>
      <div class="card"><div class="card-title">Custom session</div><div class="field"><label class="field-label">Session label</label><input id="sessionLabel" class="input" placeholder="e.g. Physics revision" value="Study session"></div><div class="grid-2"><div class="field"><label class="field-label">Mode</label><select id="sessionMode" class="select"><option value="TIMED">Timed</option><option value="OPEN_ENDED">Open-ended</option></select></div><div class="field"><label class="field-label">Duration (minutes)</label><input id="sessionMinutes" class="input" type="number" min="5" max="480" value="45"></div></div><label class="row small"><input id="sessionStrict" class="check" type="checkbox" ${workspace.settings.strictDefault ? "checked" : ""}> Strict website shield</label><div class="field" style="margin-top:12px"><label class="field-label">Session tasks (one per line)</label><textarea id="sessionTasksInput" class="textarea" placeholder="Revise notes\nSolve 20 PYQs"></textarea></div>${button("start-custom", "Start session", "btn primary full")}</div>
      <div class="card"><div class="card-title">Saved presets ${button("save-preset", "+ Save current", "btn ghost")}</div>${presets.length ? `<div class="list">${presets.map(p => `<div class="list-item"><div class="grow"><strong>${esc(p.name)}</strong><small>${esc(p.mode)}${p.minutes ? ` · ${esc(p.minutes)}m` : ""}</small></div>${`<button class="btn" data-action="load-preset" data-id="${esc(p.id)}">Use</button>`}</div>`).join("")}</div>` : emptyState("Save a session setup to reuse it later.")}</div>`;
  }
  const time = computeSession(session);
  const tasks = workspace.sessionTasks.filter(t => t.sessionId === session.id);
  const completed = tasks.filter(t => t.completed).length;
  const breaks = computeEarnedBreaks(completed, session.shortBreaksUsed, session.longBreaksUsed, workspace.settings);
  return `${pageHead("Stay in the zone", "Your active session is saved locally and keeps running when this panel closes.")}${activeTimerCard(session)}
    <div class="grid-2">${metric(`${completed}/${tasks.length}`, "SESSION TASKS")}${metric(formatMinutes(Math.floor(time.breakElapsedMs/60000)), "BREAK TIME")}</div>
    <div class="card"><div class="card-title">Session checklist <span class="pill">${completed} complete</span></div>${tasks.length ? `<div class="list">${tasks.map(t => taskRow(t, {session:true})).join("")}</div>` : emptyState("Add tasks to track progress and earn breaks.")}<div class="row" style="margin-top:10px">${button("add-session-task", "+ Add task", "btn ghost")}</div></div>
    <div class="card"><div class="card-title">Earned breaks</div><p class="section-note">Breaks are earned from completed tasks, not just elapsed time. Every ${workspace.settings.defaultShortTasks} task(s) earns a short break; every ${workspace.settings.defaultLongTasks} task(s) earns a long break. Long milestones take priority.</p><div class="grid-2">${metric(String(breaks.shortAvailable), `${workspace.settings.defaultShortMinutes} MIN SHORT`)}${metric(String(breaks.longAvailable), `${workspace.settings.defaultLongMinutes} MIN LONG`)}</div><div class="row wrap" style="margin-top:10px">${button("start-short-break", `Short break (${workspace.settings.defaultShortMinutes}m)`, "btn good")} ${button("start-long-break", `Long break (${workspace.settings.defaultLongMinutes}m)`, "btn good")}</div>${time.isOnBreak ? button("end-break", "End break now", "btn full") : ""}</div>
    <div class="card"><div class="card-title">End session</div>${session.strictMode ? `<p class="section-note">Strict mode asks for an extra confirmation before ending early. This does not restrict access to Chrome or system controls.</p>` : ""}${button("end-session", "Finish session", "btn primary full")}</div>`;
}

function renderTasks() {
  const today = todayKey(workspace.settings.timezone);
  const list = workspace.tasks.filter(t => activeTaskView === "all" || t.scheduledDateKey === today || (!t.scheduledDateKey && activeTaskView === "today"));
  const pending = list.filter(t => t.status !== "DONE");
  const done = list.filter(t => t.status === "DONE");
  const carry = pending.filter(t => !t.carryoverDismissed && t.scheduledDateKey && t.scheduledDateKey < today);
  return `${pageHead("Tasks", "Keep today's work clear and carry unfinished tasks forward.", button("add-task", "+ New task", "btn primary"))}
    <div class="row" style="margin-bottom:12px"><button class="nav-item ${activeTaskView === "today" ? "active" : ""}" data-action="task-view" data-view="today">Today</button><button class="nav-item ${activeTaskView === "all" ? "active" : ""}" data-action="task-view" data-view="all">All tasks (${workspace.tasks.length})</button></div>
    ${carry.length ? `<div class="card"><div class="card-title">Left over from earlier <span class="pill warn">${carry.length}</span></div><p class="section-note">Incomplete tasks from earlier days remain visible. You can carry them into today or dismiss the reminder.</p>${carry.map(t => `<div class="list-item"><div class="grow"><strong>${esc(t.title)}</strong><small>From ${esc(t.scheduledDateKey)}</small></div><div class="row"><button class="btn" data-action="carry-task" data-id="${esc(t.id)}">Today</button><button class="icon-btn" title="Dismiss reminder" data-action="dismiss-carryover" data-id="${esc(t.id)}">×</button></div></div>`).join("")}</div>` : ""}
    <div class="grid-2">${metric(String(pending.length), "PENDING")}${metric(String(done.length), "DONE")}</div>
    <div class="card"><div class="card-title">To do</div>${pending.length ? `<div class="list">${pending.map(t => taskRow(t)).join("")}</div>` : emptyState("You are clear. Add a task when you have something to do.")}</div>
    <div class="card"><div class="card-title">Completed</div>${done.length ? `<div class="list">${done.map(t => taskRow(t)).join("")}</div>` : emptyState("Completed tasks will appear here.")}</div>`;
}

function renderCalendar() {
  const cells = buildMonth(monthCursor, workspace.settings.timezone);
  const monthLabel = monthCursor.toLocaleDateString("en-IN", { month:"long", year:"numeric", timeZone: workspace.settings.timezone });
  const events = workspace.calendarEvents.filter(e => dateKey(new Date(e.startDateTime)) === selectedDate).sort((a,b) => a.startDateTime-b.startDateTime);
  const suggested = suggestedSchoolPwEvents(selectedDate);
  const selectedHoliday = indianHoliday(selectedDate);
  const goals = workspace.studyGoals.filter(g => g.status === "ACTIVE");
  return `${pageHead("Study calendar", "Plan goals, preserve holidays, and see the School / PW timetable.")}
    <div class="card"><div class="row between"><button class="icon-btn" data-action="month-prev">←</button><strong>${esc(monthLabel)}</strong><button class="icon-btn" data-action="month-next">→</button></div><div class="calendar-grid" style="margin-top:8px"><span class="calendar-weekday">S</span><span class="calendar-weekday">M</span><span class="calendar-weekday">T</span><span class="calendar-weekday">W</span><span class="calendar-weekday">T</span><span class="calendar-weekday">F</span><span class="calendar-weekday">S</span>${cells.map(day => { const count = workspace.calendarEvents.filter(e => dateKey(new Date(e.startDateTime)) === day.key).length; return `<button class="calendar-day ${day.inMonth ? "" : "dim"} ${day.isToday ? "today" : ""} ${selectedDate === day.key ? "selected" : ""}" data-action="select-date" data-date="${day.key}">${day.day}${count ? `<span class="dot"></span>` : ""}${day.holiday ? `<span class="holiday">Holiday</span>` : ""}</button>`; }).join("")}</div><div class="row between" style="margin-top:10px"><span class="tiny muted">● Study event · Gold label: Indian holiday</span>${button("today-date", "Today", "btn ghost")}</div></div>
    <div class="card"><div class="card-title">${esc(dateFromKey(selectedDate).toLocaleDateString("en-IN", { weekday:"long", day:"numeric", month:"long", timeZone: workspace.settings.timezone }))} ${selectedHoliday ? `<span class="pill warn">${esc(selectedHoliday)}</span>` : ""}</div>${events.length ? `<div class="list">${events.map(e => `<div class="list-item"><div class="grow"><strong>${esc(e.title)}</strong><small>${new Date(e.startDateTime).toLocaleTimeString("en-IN", {timeZone: workspace.settings.timezone, hour:"2-digit",minute:"2-digit"})} · ${esc(e.durationMinutes || 0)} min · ${esc(e.eventType)}</small></div><div class="row">${button("edit-event", "Edit", "btn ghost").replace('data-action="edit-event"',`data-action="edit-event" data-id="${esc(e.id)}"`)}${button("delete-event", "×", "icon-btn").replace('data-action="delete-event"',`data-action="delete-event" data-id="${esc(e.id)}"`)}</div></div>`).join("")}</div>` : emptyState("No personal events planned for this date.")}${suggested.length ? `<div class="divider"></div><p class="eyebrow">RECURRING CLASS TEMPLATE</p>${suggested.map(e => `<div class="list-item"><div class="grow"><strong>${esc(e.title)}</strong><small>${new Date(e.startDateTime).toLocaleTimeString("en-IN", {timeZone: workspace.settings.timezone, hour:"2-digit",minute:"2-digit"})} – ${new Date(e.endDateTime).toLocaleTimeString("en-IN", {timeZone: workspace.settings.timezone, hour:"2-digit",minute:"2-digit"})}</small></div><span class="pill">${e.eventType === "SCHOOL_CLASS" ? "SCHOOL" : "PW"}</span></div>`).join("")}` : ""}<div class="row" style="margin-top:10px">${button("add-event", "+ Add event", "btn")}</div></div>
    <div class="card"><div class="card-title">AI Study Planner & Holiday Override</div><p class="section-note">Describe what you need to complete, a target date range, or a day off. The planner previews a workload distribution you can edit before it is saved.</p><div class="field"><textarea id="calendarPlan" class="textarea" placeholder="e.g. Complete 140 Physics PYQs in 7 days. Friday is off."></textarea></div><div class="row wrap"><button class="btn ghost" data-action="voice" data-target="calendarPlan">🎙 Dictate</button>${button("plan-calendar", "Generate plan", "btn primary")}</div><div id="calendarPlanPreview"></div></div>
    <div class="card"><div class="card-title">Active study goals</div>${goals.length ? goals.map(g => `<div class="list-item"><div class="grow"><strong>${esc(g.title)}</strong><small>${esc(g.completedTarget)}/${esc(g.totalTarget)} ${esc(g.unit)} · ${esc(g.dailyTarget)}/day</small><div class="progress"><span style="width:${Math.min(100,Math.round(g.completedTarget/g.totalTarget*100))}%"></span></div></div>${button("update-goal", "+", "icon-btn").replace('data-action="update-goal"',`data-action="update-goal" data-id="${esc(g.id)}"`)}</div>`).join("") : emptyState("No active goals. Use the planner to set one.")}</div>`;
}

function renderStats() {
  const stats = computeStats(workspace);
  const last = stats.dailyMinutes.slice(-7);
  const max = Math.max(1, ...last.map(x => x[1]));
  const bars = last.map(([date, mins]) => `<div class="chart-col"><div class="chart-bar" style="height:${Math.max(3, mins/max*70)}px" title="${esc(mins)} minutes"></div><span class="chart-label">${esc(date.slice(5))}</span></div>`).join("");
  const subjectTotals = new Map();
  for (const session of workspace.sessions.filter(s => s.status === "COMPLETED")) {
    const linked = workspace.sessionTasks.filter(t => t.sessionId === session.id && t.completed);
    const minutes = Math.max(0, Math.round((session.endedAt - session.startedAt - (session.breakMsCompleted || 0))/60000));
    const names = new Set(linked.map(t => t.subjectId).filter(Boolean));
    for (const id of names) subjectTotals.set(id, (subjectTotals.get(id)||0) + minutes / Math.max(1,names.size));
  }
  return `${pageHead("Your progress", "A grounded view of time, task completion and study consistency.")}
    <div class="grid-2">${metric(formatMinutes(stats.totalFocusMinutes), "LIFETIME FOCUS")}${metric(formatMinutes(stats.todayFocusMinutes), "TODAY")}${metric(String(stats.totalSessions), "COMPLETED SESSIONS")}${metric(String(stats.streakDays), "STREAK DAYS")}</div>
    <div class="card"><div class="card-title">Recent focus time <span class="muted tiny">MINUTES / DAY</span></div>${last.length ? `<div class="chart">${bars}</div>` : emptyState("Finish a session to see your trend.")}</div>
    <div class="card"><div class="card-title">Task completion</div><div class="grid-2">${metric(String(stats.completedTasks), "COMPLETED")}${metric(String(stats.pendingTasks), "PENDING")}</div><div class="progress"><span style="width:${stats.completedTasks+stats.pendingTasks ? stats.completedTasks/(stats.completedTasks+stats.pendingTasks)*100 : 0}%"></span></div></div>
    <div class="card"><div class="card-title">Time by subject</div>${[...subjectTotals.entries()].length ? [...subjectTotals.entries()].sort((a,b) => b[1]-a[1]).map(([id,mins]) => `<div class="row between small" style="margin:9px 0"><strong>${esc(workspace.subjects.find(s => s.id === id)?.name || "Other")}</strong><span class="muted">${formatMinutes(Math.round(mins))}</span></div><div class="bar-track"><span style="width:${Math.min(100, mins/Math.max(...subjectTotals.values())*100)}%"></span></div>`).join("") : emptyState("Attach subject-linked tasks to sessions to see the subject breakdown.")}</div>
    <div class="card"><div class="card-title">Chapter progress</div>${workspace.subjects.filter(s => workspace.chapters[s.id]?.length).map(s => `<div class="divider"></div><strong>${esc(s.name)}</strong>${workspace.chapters[s.id].map(ch => { const related=workspace.tasks.filter(t => t.chapter===ch); return `<div class="row between small" style="margin-top:7px"><span>${esc(ch)}</span><span class="muted">${related.filter(t=>t.status==="DONE").length}/${related.length}</span></div>`; }).join("")}`).join("")}</div>`;
}

function renderShield() {
  const session = activeSession();
  return `${pageHead("App & website shield", "Browser websites are shielded while a strict focus session is active.")}
    <div class="card"><div class="row between"><div><div class="card-title">Shield status</div><p class="section-note">${session ? "A focus session is active." : "Shield rules are saved and will apply during focus."} This browser extension cannot block other Windows or Android apps.</p></div><span class="pill ${session?.strictMode ? "good" : "warn"}">${session?.strictMode ? "ACTIVE" : "STANDBY"}</span></div><div class="divider"></div><label class="row between"><span><strong>Block all non-essential websites</strong><small class="muted tiny">Only domains on your allowlist stay available.</small></span><input class="toggle" type="checkbox" data-setting="blockAllExceptAllowed" ${workspace.settings.blockAllExceptAllowed ? "checked" : ""}></label><div class="divider"></div><label class="row between"><span><strong>Skip YouTube Home feed</strong><small class="muted tiny">Redirect the Home page to Subscriptions during focus.</small></span><input class="toggle" type="checkbox" data-setting="skipYoutubeHomeFeed" ${workspace.settings.skipYoutubeHomeFeed ? "checked" : ""}></label><div class="divider"></div><div class="field"><label class="field-label">YouTube Shorts policy</label><select id="shortsMode" class="select"><option value="OFF" ${workspace.settings.blockYoutubeShorts==="OFF"?"selected":""}>Off</option><option value="DURING_SESSIONS" ${workspace.settings.blockYoutubeShorts==="DURING_SESSIONS"?"selected":""}>During focus sessions</option><option value="ALWAYS" ${workspace.settings.blockYoutubeShorts==="ALWAYS"?"selected":""}>Always</option></select></div><label class="row between"><span><strong>Keep blocked sites blocked during breaks</strong><small class="muted tiny">Apply website rules even while a break runs.</small></span><input class="toggle" type="checkbox" data-setting="blockSitesDuringBreaks" ${workspace.settings.blockSitesDuringBreaks ? "checked" : ""}></label><div class="divider"></div><label class="row between"><span><strong>Block YouTube completely</strong><small class="muted tiny">Block all YouTube pages during a focus session.</small></span><input class="toggle" type="checkbox" data-setting="blockYoutubeSite" ${workspace.settings.blockYoutubeSite ? "checked" : ""}></label><label class="row between"><span><strong>Keep YouTube blocked during breaks</strong><small class="muted tiny">Do not temporarily allow YouTube during earned breaks.</small></span><input class="toggle" type="checkbox" data-setting="blockYoutubeSiteDuringBreaks" ${workspace.settings.blockYoutubeSiteDuringBreaks ? "checked" : ""}></label><div class="divider"></div><button class="btn primary full" data-action="enable-site-access">Enable browser website access</button><p class="tiny muted">Chrome asks for permission to check top-level navigation on websites. Rules only redirect matching sites while a focus session is active.</p></div>
    <div class="card"><div class="card-title">Blocked websites</div><div class="field"><label class="field-label">Add a site or domain</label><div class="row"><input id="blockedDomain" class="input" placeholder="instagram.com"><button class="btn" data-action="add-blocked-site">Add</button></div></div>${workspace.blockedSites.length ? workspace.blockedSites.map(site => `<div class="list-item"><div class="grow"><strong>${esc(site.domain)}</strong><small>Blocked during focus ${site.blockedDuringBreak ? "and breaks" : "only"}</small></div><button class="icon-btn" data-action="toggle-break-site" data-id="${esc(site.id)}">${site.blockedDuringBreak ? "☑" : "□"}</button><button class="icon-btn" data-action="remove-site" data-id="${esc(site.id)}" data-list="blockedSites">×</button></div>`).join("") : emptyState("No blocked websites yet. Add domains such as Instagram, Reddit or TikTok.")}</div>
    <div class="card"><div class="card-title">Allowed study websites</div><div class="field"><div class="row"><input id="allowedDomain" class="input" placeholder="khanacademy.org"><button class="btn" data-action="add-allowed-site">Add</button></div></div>${workspace.allowedSites.length ? workspace.allowedSites.map(site => `<div class="list-item"><div class="grow"><strong>${esc(site.domain)}</strong><small>Always allowed during focus</small></div><button class="icon-btn" data-action="remove-site" data-id="${esc(site.id)}" data-list="allowedSites">×</button></div>`).join("") : emptyState("Add learning sites that should stay available.")}</div>`;
}

function renderSettings() {
  const provider = activeProvider();
  return `${pageHead("Settings", "Tune your study workspace and connected services.")}
    <div class="card"><div class="card-title">Appearance</div><div class="field"><label class="field-label">Theme</label><select id="themeSelect" class="select"><option value="dark" ${workspace.settings.theme==="dark"?"selected":""}>Dark</option><option value="light" ${workspace.settings.theme==="light"?"selected":""}>Light</option><option value="system" ${workspace.settings.theme==="system"?"selected":""}>System</option></select></div><label class="row between"><span><strong>Strict shield by default</strong><small class="tiny muted">New focus sessions start with a strict website shield.</small></span><input class="toggle" type="checkbox" data-setting="strictDefault" ${workspace.settings.strictDefault?"checked":""}></label></div>
    <div class="card"><div class="card-title">Earned study breaks</div><label class="row between"><span><strong>Enable earned breaks</strong><small class="tiny muted">Breaks are based on completed session tasks.</small></span><input class="toggle" type="checkbox" data-setting="earnedBreaksEnabled" ${workspace.settings.earnedBreaksEnabled!==false?"checked":""}></label><div class="grid-2" style="margin-top:12px"><div class="field"><label class="field-label">Tasks for short break</label><input id="shortTasks" class="input" type="number" min="1" max="20" value="${esc(workspace.settings.defaultShortTasks)}"></div><div class="field"><label class="field-label">Short break minutes</label><input id="shortMinutes" class="input" type="number" min="1" max="60" value="${esc(workspace.settings.defaultShortMinutes)}"></div><div class="field"><label class="field-label">Tasks for long break</label><input id="longTasks" class="input" type="number" min="1" max="30" value="${esc(workspace.settings.defaultLongTasks)}"></div><div class="field"><label class="field-label">Long break minutes</label><input id="longMinutes" class="input" type="number" min="1" max="90" value="${esc(workspace.settings.defaultLongMinutes)}"></div></div><button class="btn" data-action="save-breaks">Save break rules</button><p class="tiny muted">A task milestone that qualifies for a long break does not also award a short break.</p></div>
    <div class="card"><div class="card-title">AI & voice settings</div><div class="field"><label class="field-label">Active planner</label><select id="activeAiProvider" class="select"><option value="LOCAL" ${!provider ? "selected" : ""}>FocusFlow local planner</option>${workspace.aiProviders.map(item => `<option value="${esc(item.id)}" ${provider?.id === item.id ? "selected" : ""}>${esc(item.name)}</option>`).join("")}</select></div><div class="section-note"><strong>Voice dictation</strong><br>Uses Chrome's speech-recognition service when available. Chrome extension voice recognition is not guaranteed to work offline, so the Android offline-voice preference is preserved without being changed here.</div><div class="divider"></div><label class="row between"><span><strong>Auto-generate session reflection</strong><small class="tiny muted">Create a summary from recorded session facts.</small></span><input class="toggle" type="checkbox" data-setting="autoSummaryEnabled" ${workspace.settings.autoSummaryEnabled!==false?"checked":""}></label><div class="divider"></div><p class="section-note">Active provider: <strong>${esc(provider?.name || "FocusFlow local parser")}</strong></p>${button("manage-ai", "Manage AI providers", "btn")}</div>
    <div class="card"><div class="card-title">Google account & Android sync</div>${auth ? `<p class="small muted">Signed in as ${esc(auth.email || "Google account")}. The same Google account maps to the Firebase UID used by the Android app.</p><div class="row wrap">${button("sync-now", "Sync now", "btn primary")} ${button("sign-out", "Sign out", "btn ghost")}</div>` : `<p class="small muted">This workspace is currently local to this Chrome profile. Connect the Google account used by Android to sync supported data across devices.</p>${button("connect-google", "Continue with Google", "btn primary")}`}<p class="tiny muted">Current Android cloud sync supports tasks, focus sessions, calendar events, study goals and a limited set of preferences. Subjects, chapters, subtasks, presets, widgets and shield lists stay local to each device in the existing Android implementation.</p></div>
    <div class="card"><div class="card-title">Backup & restore</div><p class="section-note">Export a full JSON backup of this extension's local workspace, including subjects, chapters, tasks, sessions, calendar, AI settings, widgets and site rules.</p><div class="row wrap">${button("export-backup", "Export backup", "btn")} ${button("import-backup", "Import backup", "btn ghost")}</div><input id="backupFile" type="file" accept="application/json,.json" class="hidden"></div>
    <div class="card"><div class="card-title">Subjects & chapters</div>${button("go-subjects", "Manage subjects", "btn")}</div>
    <div class="card"><div class="card-title">About this Chrome version</div><p class="tiny muted">Built as a browser-native FocusFlow companion. Chrome website shielding, side-panel timer, notifications and YouTube page controls replace Android-only accessibility overlays and launcher widgets where possible.</p><div class="row between"><span class="tiny muted">Version 0.1.0 · Local-first</span><span class="pill">BROWSER EDITION</span></div></div>`;
}

function renderSubjects() {
  return `${pageHead("Subjects & chapters", "Manage your study subjects and Class 11 chapter catalogue.", button("add-subject", "+ Subject", "btn primary"))}
    ${workspace.subjects.map(s => `<div class="card"><div class="row between"><strong>${esc(s.name)}</strong>${button("add-chapter", "+ Chapter", "btn ghost").replace('data-action="add-chapter"',`data-action="add-chapter" data-id="${esc(s.id)}"`)}</div>${(workspace.chapters[s.id]||[]).map(ch => `<div class="list-item"><div class="grow"><strong>${esc(ch)}</strong></div><button class="icon-btn" data-action="remove-chapter" data-subject="${esc(s.id)}" data-chapter="${esc(ch)}">×</button></div>`).join("") || emptyState("No chapters added.")}</div>`).join("")}`;
}

function renderWidgets() {
  return `${pageHead("Widgets & shortcuts", "Create quick-start cards for common study sessions.", button("add-widget", "+ Add widget", "btn primary"))}
    <div class="card"><p class="section-note">Chrome cannot pin Android launcher widgets, so these shortcuts live on your FocusFlow dashboard and side panel.</p><div class="list">${workspace.widgets.map(w => `<div class="list-item"><div class="grow"><strong>${esc(w.title)}</strong><small>${esc(w.kind)}${w.minutes?` · ${esc(w.minutes)} min`:""}</small></div><input class="toggle" type="checkbox" data-action="toggle-widget" data-id="${esc(w.id)}" ${w.enabled?"checked":""}>${button("edit-widget", "Edit", "btn ghost").replace('data-action="edit-widget"',`data-action="edit-widget" data-id="${esc(w.id)}"`)}</div>`).join("")}</div></div>`;
}

function renderHistory() {
  const sessions = workspace.sessions.filter(s => s.status !== "ACTIVE");
  return `${pageHead("Session history", "Review completed and previously ended focus sessions.")}${sessions.length ? sessions.map(s => { const time = computeSession(s, s.endedAt || Date.now()); const tasks=workspace.sessionTasks.filter(t=>t.sessionId===s.id); return `<div class="card"><div class="row between"><strong>${esc(s.label)}</strong><span class="pill ${s.status==="COMPLETED"?"good":"warn"}">${esc(s.status)}</span></div><p class="small muted">${new Date(s.startedAt).toLocaleString("en-IN", { timeZone: workspace.settings.timezone, dateStyle: "medium", timeStyle: "short" })} · ${formatMinutes(Math.round(time.focusElapsedMs/60000))} focused · ${tasks.filter(t=>t.completed).length}/${tasks.length} tasks</p>${button("session-summary", "View reflection", "btn ghost").replace('data-action="session-summary"',`data-action="session-summary" data-id="${esc(s.id)}"`)}</div>`; }).join("") : emptyState("Completed sessions will appear here.")}`;
}

function render() {
  if (!workspace) return;
  document.body.classList.toggle("light", workspace.settings.theme === "light" || (workspace.settings.theme === "system" && matchMedia("(prefers-color-scheme: light)").matches));
  workspaceShell.classList.remove("hidden");
  authGate.classList.add("hidden");
  $$(".nav-item[data-page]").forEach(el => el.classList.toggle("active", el.dataset.page === page));
  $("#profileBtn").textContent = (auth?.displayName || auth?.email || "G").trim().charAt(0).toUpperCase();
  $("#syncDot").title = auth ? `Signed in as ${auth.email}` : "Local workspace";
  const pages = { home: renderHome, focus: renderFocus, tasks: renderTasks, calendar: renderCalendar, stats: renderStats, shield: renderShield, settings: renderSettings, subjects: renderSubjects, widgets: renderWidgets, history: renderHistory };
  main.innerHTML = (pages[page] || renderHome)();
}

function showModal(title, body, onSave, saveLabel = "Save") {
  modalRoot.innerHTML = `<div class="modal-backdrop" data-action="dismiss-modal"><div class="modal" role="dialog" aria-modal="true"><h2>${esc(title)}</h2>${body}<div class="modal-actions"><button class="btn ghost" data-action="dismiss-modal">Cancel</button><button class="btn primary" id="modalSave">${esc(saveLabel)}</button></div></div></div>`;
  $(".modal", modalRoot).addEventListener("click", e => e.stopPropagation());
  $("#modalSave", modalRoot).addEventListener("click", async () => {
    try { await onSave(modalRoot); modalRoot.innerHTML = ""; render(); }
    catch (error) { toast(error.message); }
  });
}
function modalInput(id, label, placeholder = "", type = "text", value = "") {
  return `<div class="field"><label class="field-label" for="${esc(id)}">${esc(label)}</label><input id="${esc(id)}" class="input" type="${esc(type)}" placeholder="${esc(placeholder)}" value="${esc(value)}"></div>`;
}

async function persist() { await saveWorkspace(workspace); }
async function requestWebsitePermissions() {
  const granted = await chrome.permissions.request({ origins: ["http://*/*", "https://*/*"] });
  if (!granted) throw new Error("Chrome website access was not granted. Site blocking needs this permission to check navigation.");
  toast("Website access enabled. Your shield rules can now apply in Chrome.");
}

function startVoice(targetId) {
  const Speech = window.SpeechRecognition || window.webkitSpeechRecognition;
  if (!Speech) { toast("Speech recognition is not supported in this Chrome context. Type your plan instead."); return; }
  if (speechRecognition) { speechRecognition.stop(); speechRecognition = null; }
  const input = document.getElementById(targetId);
  if (!input) return;
  speechRecognition = new Speech();
  speechRecognition.lang = "en-IN";
  speechRecognition.interimResults = true;
  speechRecognition.continuous = false;
  speechRecognition.onresult = event => {
    input.value = Array.from(event.results).map(x => x[0].transcript).join(" ");
  };
  speechRecognition.onerror = event => toast(`Voice input: ${event.error || "unavailable"}`);
  speechRecognition.onend = () => { speechRecognition = null; };
  speechRecognition.start();
  toast("Listening. Speak your plan.");
}

async function syncCloud({ quiet = false } = {}) {
  if (!auth?.uid) throw new Error("Sign in with Google to sync your workspace.");
  const user = { uid: auth.uid, email: auth.email, displayName: auth.displayName, photoUrl: auth.photoUrl };
  await ensureUserProfile(user);
  const cloud = await pullAndroidWorkspace(auth.uid);
  mergeAndroidSnapshot(workspace, cloud);
  await persist();
  await pushAndroidWorkspace(auth.uid, workspace, cloud);
  workspace.lastSyncAt = Date.now();
  await persist();
  if (!quiet) toast("FocusFlow cloud sync complete.");
  return true;
}

async function addTaskFromForm(root = document) {
  const title = $("#newTaskTitle", root)?.value.trim();
  if (!title) throw new Error("Enter a task title.");
  const subjectId = $("#newTaskSubject", root)?.value || null;
  const chapter = $("#newTaskChapter", root)?.value || null;
  const minutesValue = $("#newTaskMinutes", root)?.value;
  const task = {
    id: makeId("task"), localId: workspace.nextTaskLocalId || 1,
    title, subjectId, chapter: chapter || null,
    estimatedMinutes: minutesValue ? Math.max(1, Number(minutesValue)) : null,
    status: "PENDING", origin: "MANUAL", scheduledDateKey: todayKey(workspace.settings.timezone),
    carryoverDismissed: false, createdAt: Date.now(), subtasks: String($("newTaskSubtasks", root)?.value || "").split(/\n+/).map(title => title.trim()).filter(Boolean).map(title => ({ id: makeId("subtask"), title, completed: false }))
  };
  workspace.nextTaskLocalId = task.localId + 1;
  workspace.tasks.unshift(task);
  await persist();
}

function openAddTask() {
  const subjectOptions = workspace.subjects.map(s => `<option value="${esc(s.id)}">${esc(s.name)}</option>`).join("");
  showModal("Create a task", `${modalInput("newTaskTitle", "Task title", "e.g. Solve 30 Physics PYQs")}
    <div class="field"><label class="field-label">Subject</label><select id="newTaskSubject" class="select"><option value="">None</option>${subjectOptions}</select></div>
    <div class="field"><label class="field-label">Chapter</label><select id="newTaskChapter" class="select"><option value="">Any chapter</option></select></div>${modalInput("newTaskMinutes", "Estimated minutes (optional)", "Leave blank for untimed", "number")}<div class="field"><label class="field-label">Subtasks (one per line)</label><textarea id="newTaskSubtasks" class="textarea" placeholder="Read the examples\nSolve the practice set"></textarea></div>`,
    async root => { await addTaskFromForm(root); toast("Task added to today's list."); });
  const subjectSelect = $("#newTaskSubject", modalRoot);
  const chapterSelect = $("#newTaskChapter", modalRoot);
  subjectSelect.addEventListener("change", () => {
    const chapters = workspace.chapters[subjectSelect.value] || [];
    chapterSelect.innerHTML = `<option value="">Any chapter</option>${chapters.map(c=>`<option>${esc(c)}</option>`).join("")}`;
  });
}

function openEditTask(task) {
  const subjectOptions = workspace.subjects.map(subject => `<option value="${esc(subject.id)}" ${task.subjectId === subject.id ? "selected" : ""}>${esc(subject.name)}</option>`).join("");
  const subtasks = (task.subtasks || []).map(item => typeof item === "string" ? item : item.title).join("\n");
  showModal("Edit study task", `${modalInput("editTaskTitle", "Task title", "", "text", task.title)}<div class="field"><label class="field-label">Subject</label><select id="editTaskSubject" class="select"><option value="">None</option>${subjectOptions}</select></div><div class="field"><label class="field-label">Chapter</label><select id="editTaskChapter" class="select"><option value="">Any chapter</option></select></div>${modalInput("editTaskMinutes", "Estimated minutes (optional)", "Leave blank for untimed", "number", task.estimatedMinutes ?? "")}<div class="field"><label class="field-label">Subtasks (one per line)</label><textarea id="editTaskSubtasks" class="textarea">${esc(subtasks)}</textarea></div>`, async root => {
    const title = $("#editTaskTitle", root).value.trim();
    if (!title) throw new Error("Enter a task title.");
    task.title = title;
    task.subjectId = $("#editTaskSubject", root).value || null;
    task.chapter = $("#editTaskChapter", root).value || null;
    const minutesValue = $("#editTaskMinutes", root).value;
    task.estimatedMinutes = minutesValue ? Math.max(1, Math.min(600, Number(minutesValue))) : null;
    task.subtasks = $("#editTaskSubtasks", root).value.split(/\n+/).map(value => value.trim()).filter(Boolean).map(value => ({ id: makeId("subtask"), title: value, completed: false }));
    await persist();
  });
  const subjectSelect = $("#editTaskSubject", modalRoot);
  const chapterSelect = $("#editTaskChapter", modalRoot);
  const populate = () => {
    const chapters = workspace.chapters[subjectSelect.value] || [];
    chapterSelect.innerHTML = `<option value="">Any chapter</option>${chapters.map(chapter => `<option ${chapter === task.chapter ? "selected" : ""}>${esc(chapter)}</option>`).join("")}`;
  };
  populate();
  subjectSelect.addEventListener("change", populate);
}

async function startNewSession(options = {}) {
  if (activeSession()) throw new Error("Finish the current session first.");
  const session = await startFocus(workspace, options);
  await chrome.alarms.clear("focusflow-session-deadline");
  if (session.plannedDurationMinutes != null) await chrome.alarms.create("focusflow-session-deadline", { when: session.startedAt + session.plannedDurationMinutes * 60000 });
  page = "focus";
  try { await requestWebsitePermissions(); } catch { toast("Website shielding needs Chrome site access. You can enable it from the Shield tab."); }
  await persist();
  render();
  chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
  toast("Focus session started.");
}

async function finishActiveSession() {
  const session = activeSession();
  if (!session) return;
  const pending = workspace.sessionTasks.filter(t => t.sessionId === session.id && !t.completed).length;
  const strictText = session.strictMode ? "Strict mode is on. Ending early requires a deliberate confirmation." : "Your session and task progress will be saved.";
  showModal("Finish this session?", `<p class="small muted">${esc(strictText)}</p><p class="small">${pending} session task(s) remain incomplete. You can still finish and review them in the summary.</p>${session.strictMode ? modalInput("confirmStop", "Type STOP to confirm", "STOP") : ""}`,
    async root => {
      if (session.strictMode && $("#confirmStop", root)?.value.trim() !== "STOP") throw new Error("Type STOP exactly to confirm early exit.");
      await finishSession(workspace, session, "COMPLETED");
      await chrome.alarms.clear("focusflow-session-deadline");
      await chrome.alarms.clear("focusflow-break-deadline");
      page = "history";
      await persist();
      await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
      if (workspace.settings.autoSummaryEnabled) {
        try { session.summary = await generateSessionSummary(session, workspace.sessionTasks.filter(t => t.sessionId === session.id), activeProvider()); await persist(); }
        catch { /* A summary failure must never undo the completed session. */ }
      }
      toast("Session saved.");
    }, "Finish session");
}

async function planCalendar() {
  const raw = $("#calendarPlan")?.value.trim();
  if (!raw) throw new Error("Describe a goal or a day off first.");
  const intent = parsePlanInstructions(raw);
  if (intent.offDays.length) {
    workspace.calendarEvents = workspace.calendarEvents.filter(e => !intent.offDays.includes(dateKey(new Date(e.startDateTime))));
    for (const key of intent.offDays) {
      const localId = workspace.nextEventLocalId || 2000000000;
      workspace.nextEventLocalId = localId + 1;
      const start = dateAtTime(key, 0, 0).getTime();
      workspace.calendarEvents.push({ id: makeId("event"), localId, title: "Personal day off", description: raw, eventType: "HOLIDAY", startDateTime: start, endDateTime: start + 86400000, durationMinutes: 1440, status: "PENDING" });
    }
  }
  if (intent.workload) {
    const start = todayKey(workspace.settings.timezone);
    const goal = { id: makeId("goal"), localId: workspace.nextGoalLocalId || 2000000000, title: `${intent.workload.totalTarget} ${intent.workload.unit}`, totalTarget: intent.workload.totalTarget, completedTarget: 0, unit: intent.workload.unit, startDate: Date.now(), endDate: Date.now() + intent.workload.days*86400000, dailyTarget: Math.ceil(intent.workload.totalTarget / intent.workload.days), estimatedTotalMinutes: intent.workload.totalTarget*2, status: "ACTIVE" };
    workspace.nextGoalLocalId = goal.localId + 1;
    workspace.studyGoals.push(goal);
    const plan = distributeGoal(goal, start, intent.offDays);
    for (const event of plan.slice(0, intent.workload.days)) {
      event.localId = workspace.nextEventLocalId || 2000000000;
      workspace.nextEventLocalId = event.localId + 1;
      workspace.calendarEvents.push(event);
    }
  }
  await persist();
  $("#calendarPlanPreview").innerHTML = `<p class="small muted">${intent.offDays.length ? `Marked ${intent.offDays.length} matching day(s) as off. ` : ""}${intent.workload ? `Created a ${intent.workload.days}-day plan for ${intent.workload.totalTarget} ${esc(intent.workload.unit)}.` : "Your day-off instruction has been saved."}</p>`;
  toast("Calendar plan saved. Review and edit the generated events.");
}

async function extractQuickPlan(startImmediately = false) {
  const raw = $("#quickPlan")?.value.trim();
  if (!raw) throw new Error("Describe what you want to study.");
  const provider = activeProvider();
  let result;
  try { result = await extractStudyTasks(raw, workspace, provider); }
  catch (error) { result = { tasks: parseStudyPlan(raw, workspace), providerUsed: "Local parser (AI fallback)", warning: error.message }; }
  if (!result.tasks.length) throw new Error("I could not find a task in that plan. Try a more specific description.");
  const preview = $("#planPreview");
  if (preview) preview.innerHTML = `<div class="divider"></div><p class="eyebrow">TASK PREVIEW · ${esc(result.providerUsed)}</p>${result.warning ? `<p class="tiny muted">${esc(result.warning)}</p>` : ""}<div class="list">${result.tasks.map(t => `<div class="list-item"><div class="grow"><strong>${esc(t.title)}</strong><small>${esc(t.subjectId ? workspace.subjects.find(s=>s.id===t.subjectId)?.name : "No subject")}${t.chapter?` · ${esc(t.chapter)}`:""} · ${t.estimatedMinutes?`${t.estimatedMinutes}m`:"Untimed"}</small></div></div>`).join("")}</div>`;
  if (startImmediately) {
    const total = result.tasks.reduce((sum,t)=>sum+(t.estimatedMinutes||0),0);
    const tasks = result.tasks.map(t => ({ ...t, sourceTaskId: null }));
    await startNewSession({ label: "Smart plan session", mode: "TIMED", minutes: total || 25, strictMode: workspace.settings.strictDefault, tasks });
  }
  return result.tasks;
}

function addCalendarEvent() {
  showModal("Add calendar event", `${modalInput("eventTitle", "Event title", "e.g. Chemistry revision")}${modalInput("eventStart", "Start time", "09:00", "time", "09:00")}${modalInput("eventDuration", "Duration (minutes)", "45", "number", "45")}<div class="field"><label class="field-label">Event type</label><select id="eventType" class="select"><option value="STUDY">Study</option><option value="REVISION">Revision</option><option value="OTHER">Other</option></select></div>`, async root => {
    const title = $("#eventTitle", root).value.trim(); if (!title) throw new Error("Enter an event title.");
    const [hour, minute] = $("#eventStart", root).value.split(":").map(Number);
    const date = dateAtTime(selectedDate, Number.isFinite(hour) ? hour : 9, Number.isFinite(minute) ? minute : 0);
    const mins = Math.max(1, Number($("#eventDuration", root).value || 45));
    const localId = workspace.nextEventLocalId || 2000000000; workspace.nextEventLocalId = localId + 1;
    workspace.calendarEvents.push({ id: makeId("event"), localId, title, eventType: $("#eventType", root).value, startDateTime: date.getTime(), endDateTime: date.getTime()+mins*60000, durationMinutes: mins, status:"PENDING", description:"" });
    await persist(); toast("Calendar event added.");
  });
}

function editCalendarEvent(event) {
  const start = new Date(event.startDateTime);
  const time = new Intl.DateTimeFormat("en-GB", { timeZone: workspace.settings.timezone, hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(start);
  const types = ["STUDY", "PW_CLASS", "SCHOOL_CLASS", "HOLIDAY", "REVISION", "BREAK", "OTHER"];
  showModal("Edit calendar event", `${modalInput("editEventTitle", "Event title", "", "text", event.title)}${modalInput("editEventDate", "Date", "", "date", dateKey(start))}${modalInput("editEventStart", "Start time", "09:00", "time", time)}${modalInput("editEventDuration", "Duration (minutes)", "45", "number", String(event.durationMinutes || 45))}<div class="field"><label class="field-label">Event type</label><select id="editEventType" class="select">${types.map(type => `<option value="${type}" ${event.eventType === type ? "selected" : ""}>${type.replaceAll("_", " ")}</option>`).join("")}</select></div><div class="field"><label class="field-label">Description</label><textarea id="editEventDescription" class="textarea">${esc(event.description || "")}</textarea></div>`, async root => {
    const title = $("#editEventTitle", root).value.trim();
    const key = $("#editEventDate", root).value;
    if (!title || !/^\d{4}-\d{2}-\d{2}$/.test(key)) throw new Error("Enter a title and valid date.");
    const [hour, minute] = $("#editEventStart", root).value.split(":").map(Number);
    if (!Number.isFinite(hour) || !Number.isFinite(minute)) throw new Error("Enter a valid start time.");
    const duration = Math.max(1, Math.min(1440, Number($("#editEventDuration", root).value || 45)));
    const startAt = dateAtTime(key, hour, minute).getTime();
    event.title = title;
    event.description = $("#editEventDescription", root).value.trim().slice(0, 500);
    event.eventType = $("#editEventType", root).value;
    event.startDateTime = startAt;
    event.endDateTime = startAt + duration * 60000;
    event.durationMinutes = duration;
    selectedDate = key;
    monthCursor = dateFromKey(key);
    await persist();
  });
}

function manageAiProviders() {
  const provider = activeProvider();
  const defaults = {
    FREE_LLM_API: { name: "FreeLLMAPI", url: "http://localhost:3001/v1", model: "auto" },
    OPENAI: { name: "OpenAI", url: "https://api.openai.com/v1", model: "gpt-4o-mini" },
    OPENAI_COMPATIBLE: { name: "OpenAI-compatible", url: "", model: "" },
    GEMINI: { name: "Gemini", url: "https://generativelanguage.googleapis.com/v1beta", model: "gemini-3.8-flash" },
    OPENROUTER: { name: "OpenRouter", url: "https://openrouter.ai/api/v1", model: "openai/gpt-4o-mini" }
  };
  const selectedType = provider?.type || "FREE_LLM_API";
  const options = Object.entries(defaults).map(([value, config]) => `<option value="${value}" ${selectedType === value ? "selected" : ""}>${esc(config.name)}</option>`).join("");
  const savedUrl = provider?.baseUrl || defaults[selectedType].url;
  const savedModel = provider?.model || defaults[selectedType].model;
  showModal("AI provider settings", `<p class="section-note">Use a provider you already have access to. FreeLLMAPI defaults to a local gateway at localhost:3001. API keys are stored in this browser only.</p><div class="field"><label class="field-label">Provider type</label><select id="providerType" class="select">${options}</select></div>${modalInput("providerName", "Display name", "My AI", "text", provider?.name || defaults[selectedType].name)}${modalInput("providerUrl", "Base URL", "https://.../v1", "url", savedUrl)}${modalInput("providerModel", "Model / routing mode", "auto", "text", savedModel)}${modalInput("providerKey", "API key", "Required by selected provider", "password", provider?.apiKey || "")}<div class="row wrap"><button type="button" id="testProviderButton" class="btn ghost">Test connection</button><span id="providerTestResult" class="tiny muted"></span></div>`, async root => {
    const type = $("#providerType", root).value;
    const defaultsForType = defaults[type];
    const p = {
      id: provider?.id || makeId("provider"),
      name: $("#providerName", root).value.trim() || defaultsForType.name,
      type,
      baseUrl: $("#providerUrl", root).value.trim() || defaultsForType.url,
      model: $("#providerModel", root).value.trim() || defaultsForType.model,
      apiKey: $("#providerKey", root).value.trim()
    };
    if (!p.baseUrl) throw new Error("Enter a base URL for this provider.");
    if (["OPENAI", "OPENROUTER", "GEMINI"].includes(type) && !p.apiKey) throw new Error("Enter the API key required by this provider.");
    await requestProviderPermission(p.baseUrl);
    const idx = workspace.aiProviders.findIndex(item => item.id === p.id);
    if (idx >= 0) workspace.aiProviders[idx] = p; else workspace.aiProviders.push(p);
    workspace.activeProviderId = p.id;
    await persist();
    toast("AI provider saved.");
  }, "Save provider");

  $("#providerType", modalRoot).addEventListener("change", event => {
    const choice = defaults[event.target.value];
    $("#providerName", modalRoot).value = choice.name;
    $("#providerUrl", modalRoot).value = choice.url;
    $("#providerModel", modalRoot).value = choice.model;
  });
  $("#testProviderButton", modalRoot).addEventListener("click", async () => {
    const type = $("#providerType", modalRoot).value;
    const choice = defaults[type];
    const candidate = {
      type,
      baseUrl: $("#providerUrl", modalRoot).value.trim() || choice.url,
      model: $("#providerModel", modalRoot).value.trim() || choice.model,
      apiKey: $("#providerKey", modalRoot).value.trim()
    };
    const result = $("#providerTestResult", modalRoot);
    result.textContent = "Testing…";
    try {
      const models = await testProvider(candidate);
      result.textContent = `Connected · ${models.slice(0, 3).join(", ")}`;
    } catch (error) {
      result.textContent = error.message;
    }
  });
}
async function sessionSummary(sessionId) {
  const session = workspace.sessions.find(s => s.id === sessionId);
  if (!session) return;
  const tasks = workspace.sessionTasks.filter(t => t.sessionId === session.id);
  let summary = session.summary || "";
  try { if (!summary) summary = await generateSessionSummary(session, tasks, activeProvider()); }
  catch (error) { summary = `Summary unavailable: ${error.message}`; }
  showModal("Session reflection", `<div class="card soft"><p class="small">${esc(summary)}</p></div><p class="tiny muted">Facts: ${tasks.filter(t=>t.completed).length}/${tasks.length} session tasks completed. ${formatMinutes(Math.round((session.endedAt-session.startedAt-(session.breakMsCompleted||0))/60000))} focus time.</p>`, async () => { session.summary = summary; await persist(); }, "Save reflection");
}

async function handleClick(action, el) {
  switch (action) {
    case "go-tasks": page="tasks"; render(); break;
    case "go-widgets": page="widgets"; render(); break;
    case "go-subjects": page="subjects"; render(); break;
    case "open-focus": page="focus"; render(); break;
    case "start-25": await startNewSession({ label:"Focus 25", mode:"TIMED", minutes:25, strictMode:true }); break;
    case "start-open": await startNewSession({ label:"Open focus", mode:"OPEN_ENDED", strictMode:true }); break;
    case "start-custom": {
      const label=$("#sessionLabel")?.value.trim() || "Custom session";
      const mode=$("#sessionMode")?.value || "TIMED";
      const minutes=Math.max(5,Number($("#sessionMinutes")?.value||25));
      const strict=Boolean($("#sessionStrict")?.checked);
      const tasks=($("#sessionTasksInput")?.value||"").split(/\n+/).map(s=>s.trim()).filter(Boolean).map(title=>({id:makeId("stask"),title,estimatedMinutes:25,completed:false,subjectId:null,chapter:null}));
      await startNewSession({label,mode,minutes,strictMode:strict,tasks}); break;
    }
    case "add-task": openAddTask(); break;
    case "edit-task": { const task = workspace.tasks.find(item => item.id === el.dataset.id); if (task) openEditTask(task); break; }
    case "delete-task": { const task = workspace.tasks.find(item => item.id === el.dataset.id); if (task) showModal("Delete this task?", `<p class="small muted">${esc(task.title)}</p>`, async () => { if (auth?.uid && task.localId) await deleteDocument(`users/${auth.uid}/studyTasks/task_${task.localId}`); workspace.tasks = workspace.tasks.filter(item => item.id !== task.id); await persist(); }, "Delete task"); break; }
    case "add-session-task": {
      const session=activeSession(); if(!session)break;
      showModal("Add session task", modalInput("sessionTaskTitle","Task title","e.g. Review the formula sheet"), async root=>{
        const title=$("#sessionTaskTitle",root).value.trim(); if(!title)throw new Error("Enter a task title.");
        workspace.sessionTasks.push({id:makeId("sessiontask"),sessionId:session.id,title,estimatedMinutes:25,completed:false,subjectId:null,chapter:null,createdAt:Date.now()});
        await persist();
      }); break;
    }
    case "toggle-task": { const t=workspace.tasks.find(x=>x.id===el.dataset.id); if(t){t.status=t.status==="DONE"?"PENDING":"DONE"; t.completedAt=t.status==="DONE"?Date.now():null; await persist();render();} break; }
    case "toggle-session-task": { const s=activeSession(); if(s){await toggleTask(workspace,s.id,el.dataset.id);render();} break; }
    case "pause-session": {
      const s=activeSession(); if (!s) break;
      if (s.pausedAt) {
        const delta=Date.now()-s.pausedAt;
        s.startedAt += delta;
        if (s.breakStartedAt) s.breakStartedAt += delta;
        if (s.breakEndsAt) s.breakEndsAt += delta;
        s.pausedAt=null; toast("Focus resumed.");
      } else { s.pausedAt=Date.now(); toast("Focus paused."); }
      await persist();
      await chrome.runtime.sendMessage({type:"REFRESH_ALARMS"}).catch(()=>{});
      render(); break;
    }
    case "start-short-break": case "start-long-break": {
      const s=activeSession(); if(!s)break;
      await startBreak(workspace,s,action.includes("long")?"LONG":"SHORT");
      const endAt=s.breakEndsAt; await chrome.alarms.create("focusflow-break-deadline",{when:endAt}); await chrome.alarms.clear("focusflow-session-deadline");
      await chrome.runtime.sendMessage({type:"REFRESH_ALARMS"}).catch(()=>{}); render(); toast("Break started."); break;
    }
    case "end-break": { const s=activeSession(); if(s){await endBreak(workspace,s);await chrome.alarms.clear("focusflow-break-deadline");await chrome.runtime.sendMessage({type:"REFRESH_ALARMS"}).catch(()=>{});render();toast("Focus resumed.");} break; }
    case "end-session": await finishActiveSession(); break;
    case "task-view": activeTaskView=el.dataset.view; render(); break;
    case "carry-task": { const t=workspace.tasks.find(x=>x.id===el.dataset.id); if(t){t.scheduledDateKey=todayKey(workspace.settings.timezone);t.carryoverDismissed=false;await persist();render();} break; }
    case "dismiss-carryover": { const t=workspace.tasks.find(x=>x.id===el.dataset.id); if(t){t.carryoverDismissed=true;await persist();render();} break; }
    case "voice": startVoice(el.dataset.target); break;
    case "extract-plan": await extractQuickPlan(false); break;
    case "quick-start": await extractQuickPlan(true); break;
    case "select-date": selectedDate=el.dataset.date; render(); break;
    case "month-prev": monthCursor.setUTCMonth(monthCursor.getUTCMonth()-1); render(); break;
    case "month-next": monthCursor.setUTCMonth(monthCursor.getUTCMonth()+1); render(); break;
    case "today-date": selectedDate=todayKey(workspace.settings.timezone); monthCursor=dateFromKey(selectedDate); render(); break;
    case "add-event": addCalendarEvent(); break;
    case "edit-event": { const event = workspace.calendarEvents.find(item => item.id === el.dataset.id); if (event) editCalendarEvent(event); break; }
    case "delete-event": { const event = workspace.calendarEvents.find(item => item.id === el.dataset.id); if (event?.localId && auth?.uid) await deleteDocument(`users/${auth.uid}/calendarEvents/event_${event.localId}`); workspace.calendarEvents=workspace.calendarEvents.filter(e=>e.id!==el.dataset.id); await persist();render();break; }
    case "plan-calendar": await planCalendar(); break;
    case "update-goal": { const g=workspace.studyGoals.find(x=>x.id===el.dataset.id); if(g){showModal("Update goal progress",modalInput("goalCompleted","Completed amount","0","number",String(g.completedTarget)),async root=>{g.completedTarget=Math.min(g.totalTarget,Math.max(0,Number($("#goalCompleted",root).value||0)));if(g.completedTarget>=g.totalTarget)g.status="COMPLETED";await persist();});}break; }
    case "enable-site-access": await requestWebsitePermissions(); break;
    case "add-blocked-site": case "add-allowed-site": {
      const field = action === "add-blocked-site" ? "blockedDomain" : "allowedDomain";
      const domain=hostFromUrl(`https://${$("#"+field)?.value.trim()||""}`) || $("#"+field)?.value.trim().toLowerCase().replace(/^www\./,"");
      if(!domain)throw new Error("Enter a valid domain.");
      const list=action==="add-blocked-site"?workspace.blockedSites:workspace.allowedSites;
      if(!list.some(x=>x.domain===domain))list.push({id:makeId("site"),domain,blockedDuringBreak:false});
      await persist();render();toast("Website rule saved.");break;
    }
    case "remove-site": { const list=el.dataset.list;workspace[list]=workspace[list].filter(x=>x.id!==el.dataset.id);await persist();render();break; }
    case "toggle-break-site": { const site=workspace.blockedSites.find(x=>x.id===el.dataset.id);if(site){site.blockedDuringBreak=!site.blockedDuringBreak;await persist();render();}break; }
    case "manage-ai": manageAiProviders(); break;
    case "sync-now": try{await syncCloud();}catch(e){toast(e.message);} break;
    case "connect-google": renderAuth(); break;
    case "sign-out": await signOut(); auth=null; render(); toast("Signed out. Your local workspace is still available."); break;
    case "export-backup": {
      const blob=new Blob([JSON.stringify(workspace,null,2)],{type:"application/json"});const url=URL.createObjectURL(blob);const a=document.createElement("a");a.href=url;a.download=`focusflow-backup-${todayKey()}.json`;a.click();URL.revokeObjectURL(url);toast("Backup exported.");break;
    }
    case "import-backup": $("#backupFile")?.click(); break;
    case "add-subject": showModal("Add subject",modalInput("subjectName","Subject name","e.g. Computer Science"),async root=>{const name=$("#subjectName",root).value.trim();if(!name)throw new Error("Enter a subject name.");const id=makeId("subject");workspace.subjects.push({id,name,color:"#8b83ff",builtIn:false});workspace.chapters[id]=[];await persist();});break;
    case "add-chapter": { const id=el.dataset.id;showModal("Add chapter",modalInput("chapterName","Chapter name","e.g. Thermodynamics"),async root=>{const name=$("#chapterName",root).value.trim();if(!name)throw new Error("Enter a chapter name.");workspace.chapters[id] ||= [];if(!workspace.chapters[id].includes(name))workspace.chapters[id].push(name);await persist();});break; }
    case "remove-chapter": {const id=el.dataset.subject, ch=el.dataset.chapter;workspace.chapters[id]=(workspace.chapters[id]||[]).filter(x=>x!==ch);await persist();render();break;}
    case "save-preset": showModal("Save session preset",modalInput("presetName","Preset name","e.g. Physics practice"),async root=>{const name=$("#presetName",root).value.trim();if(!name)throw new Error("Enter a preset name.");workspace.presets.push({id:makeId("preset"),name,mode:"TIMED",minutes:25,strictMode:workspace.settings.strictDefault,tasks:[]});await persist();});break;
    case "load-preset": {const p=workspace.presets.find(x=>x.id===el.dataset.id);if(p)await startNewSession({label:p.name,mode:p.mode,minutes:p.minutes,strictMode:p.strictMode,tasks:p.tasks||[]});break;}
    case "add-widget": showModal("Create shortcut",`${modalInput("widgetTitle","Shortcut title","e.g. Chemistry 45")}${modalInput("widgetDuration","Duration minutes","45","number","45")}<div class="field"><label class="field-label">Mode</label><select id="widgetMode" class="select"><option value="TIMED">Timed</option><option value="OPEN_ENDED">Open-ended</option></select></div>`,async root=>{const title=$("#widgetTitle",root).value.trim();if(!title)throw new Error("Enter a title.");workspace.widgets.push({id:makeId("widget"),title,kind:"TIMER",mode:$("#widgetMode",root).value,minutes:Number($("#widgetDuration",root).value||25),strict:true,enabled:true});await persist();});break;
    case "toggle-widget": {const w=workspace.widgets.find(x=>x.id===el.dataset.id);if(w){w.enabled=el.checked;await persist();render();}break;}
    case "edit-widget": {const w=workspace.widgets.find(x=>x.id===el.dataset.id);if(w)showModal("Edit shortcut",modalInput("widgetTitle","Title","", "text",w.title)+modalInput("widgetDuration","Duration","", "number",String(w.minutes||25)),async root=>{w.title=$("#widgetTitle",root).value.trim()||w.title;w.minutes=Number($("#widgetDuration",root).value||25);await persist();});break;}
    case "run-widget": {const w=workspace.widgets.find(x=>x.id===el.dataset.id);if(!w)break;if(w.kind==="PROGRESS"){page="stats";render();}else if(w.kind==="CALENDAR"){page="calendar";render();}else if(w.kind==="SMART_PLAN"){page="home";render();$("#quickPlan")?.focus();}else await startNewSession({label:w.title,mode:w.mode||"TIMED",minutes:w.minutes||25,strictMode:w.strict!==false});break;}
    case "go-widgets": page="widgets";render();break;
    case "go-subjects": page="subjects";render();break;
    case "session-summary": await sessionSummary(el.dataset.id);break;
    case "dismiss-modal": modalRoot.innerHTML="";break;
    default: break;
  }
}

main.addEventListener("click", async event => {
  const actionEl=event.target.closest("[data-action]");
  if(!actionEl)return;
  const action=actionEl.dataset.action;
  // Checkboxes and switches are processed in change handlers to avoid duplicate toggles.
  if(actionEl.matches("input[type=checkbox]"))return;
  try{await handleClick(action,actionEl);}catch(error){toast(error.message||"Something went wrong.");}
});

workspaceShell.addEventListener("click", event => {
  const pageButton=event.target.closest("[data-page]");
  if(pageButton){page=pageButton.dataset.page;render();}
});

modalRoot.addEventListener("click", event => {
  if(event.target.closest("[data-action='dismiss-modal']")) modalRoot.innerHTML="";
});

main.addEventListener("change", async event => {
  const target=event.target;
  if(target.matches("[data-action='toggle-task']")){const task=workspace.tasks.find(t=>t.id===target.dataset.id);if(task){task.status=target.checked?"DONE":"PENDING";task.completedAt=target.checked?Date.now():null;await persist();render();}}
  if(target.matches("[data-action='toggle-session-task']")){const s=activeSession();if(s){await toggleTask(workspace,s.id,target.dataset.id);await persist();render();}}
  if(target.matches("[data-action='toggle-subtask']")){const task=workspace.tasks.find(item=>item.id===target.dataset.id);const sub=task?.subtasks?.find(item=>(typeof item === "string" ? item : item.id)===target.dataset.subtaskId);if(sub && typeof sub === "object"){sub.completed=target.checked;await persist();render();}}
  if(target.matches("[data-setting]")){workspace.settings[target.dataset.setting]=target.type==="checkbox"?target.checked:target.value;await persist();render();}
  if(target.matches("[data-action='toggle-widget']")){const w=workspace.widgets.find(x=>x.id===target.dataset.id);if(w){w.enabled=target.checked;await persist();render();}}
  if(target.id==="shortsMode"){workspace.settings.blockYoutubeShorts=target.value;await persist();render();}
  if(target.id==="themeSelect"){workspace.settings.theme=target.value;await persist();render();}
  if(target.id==="activeAiProvider"){workspace.activeProviderId=target.value || "LOCAL";await persist();render();}
  if(target.id==="backupFile" && target.files?.[0]){
    try{const parsed=JSON.parse(await target.files[0].text());if(!parsed.schemaVersion||!Array.isArray(parsed.tasks)||!Array.isArray(parsed.subjects))throw new Error("This file is not a FocusFlow backup.");workspace=parsed;await persist();render();toast("Backup restored.");}
    catch(error){toast(error.message);}finally{target.value="";}
  }
});

modalRoot.addEventListener("click", event=>{if(event.target.matches(".modal-backdrop"))modalRoot.innerHTML="";});

$("#profileBtn").addEventListener("click",()=>{if(auth){page="settings";render();}else{renderAuth();}});

// Pause is represented by shifting the anchor timestamps when resuming.
chrome.storage.onChanged.addListener((changes, area)=>{
  if(area==="local" && changes[STORE_KEY] && page!=="settings"){
    void loadWorkspace().then(next=>{workspace=next;render();});
  }
});

$("#modalRoot").addEventListener("change", event=>{
  if(event.target.id==="providerType")return;
});

$("#app").addEventListener("click", async event=>{
  const actionEl=event.target.closest("[data-action]");
  if(actionEl?.dataset.action==="save-breaks"){
    workspace.settings.defaultShortTasks=Math.max(1,Number($("#shortTasks").value||1));
    workspace.settings.defaultShortMinutes=Math.max(1,Number($("#shortMinutes").value||5));
    workspace.settings.defaultLongTasks=Math.max(1,Number($("#longTasks").value||3));
    workspace.settings.defaultLongMinutes=Math.max(1,Number($("#longMinutes").value||15));
    await persist();toast("Break rules saved.");return;
  }
  if(actionEl?.dataset.action==="extract-plan"||actionEl?.dataset.action==="quick-start"||actionEl?.dataset.action==="plan-calendar")return;
});

async function init(){
  workspace=await loadWorkspace();
  auth=await getAuthState();
  if(!auth){renderAuth();await chrome.runtime.sendMessage({type:"REFRESH_ALARMS"}).catch(()=>{});return;}
  try{workspaceShell.classList.remove("hidden");await syncCloud({quiet:true});}catch(error){toast(`Cloud sync not available: ${error.message}`);}
  render();
  await chrome.runtime.sendMessage({type:"REFRESH_ALARMS"}).catch(()=>{});
}

setInterval(()=>{if(workspace && authGate.classList.contains("hidden") && (page==="focus"||page==="home"))render();},1000);
void init();
