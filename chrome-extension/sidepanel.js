import {
  loadWorkspace, saveWorkspace, makeId, todayKey, chapterStorageKey, DEFAULT_WIDGETS, STORE_KEY
} from "./lib/store.js";
import {
  parseStudyPlan, computeSession, computeEarnedBreaks, formatClock, formatMinutes,
  computeStats, getChapterConfidence, setChapterConfidenceValue
} from "./lib/domain.js";
import {
  buildMonth, indianHoliday, dateFromKey, dateAtTime, dateKey, addDaysKey,
  suggestedSchoolPwEvents, parsePlanInstructions, distributeGoal
} from "./lib/calendar.js";
import { startFocus, finishSession, startBreak, endBreak, toggleTask } from "./lib/timer.js";
import { getAuthState, signInWithGoogle, signOut } from "./lib/auth.js";
import {
  ensureUserProfile, pullAndroidWorkspace, pushAndroidWorkspace,
  mergeAndroidSnapshot, deleteDocument, shieldDocId
} from "./lib/firestore.js";
import {
  FREE_LLM_API_ROUTING_MODES, testProvider, requestProviderPermission,
  extractStudyTasks, generateSessionSummaryWithMeta
} from "./lib/ai.js";
import { hostFromUrl } from "./lib/shield.js";

const $ = (selector, root = document) => root.querySelector(selector);
const $$ = (selector, root = document) => [...root.querySelectorAll(selector)];

const app = $("#app");
const main = $("#mainContent");
const modalRoot = $("#modalRoot");
const authGate = $("#authGate");
const workspaceShell = $("#workspaceShell");

let workspace;
let auth = null;
let page = "home";
let selectedDate = todayKey();
let calendarDetailsOpen = false;
let monthCursor = dateFromKey(todayKey());
let toastTimer;
let syncDebounceTimer;
let syncInFlight = false;
let speechRecognition = null;
let activeTaskView = "today";
let statsRange = "daily";

const ICONS = {
  play: `<svg class="nav-ico" viewBox="0 0 24 24" fill="currentColor"><path d="M8 5v14l11-7z"/></svg>`,
  mic: `<svg class="nav-ico" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 1a3 3 0 0 0-3 3v8a3 3 0 0 0 6 0V4a3 3 0 0 0-3-3z"/><path d="M19 10v2a7 7 0 0 1-14 0v-2"/><line x1="12" y1="19" x2="12" y2="23"/></svg>`,
  edit: `<svg class="nav-ico" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 20h9"/><path d="M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z"/></svg>`,
  trash: `<svg class="nav-ico" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><polyline points="3 6 5 6 21 6"/><path d="M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6"/><path d="M10 11v6"/><path d="M14 11v6"/></svg>`,
  calendar: `<svg class="nav-ico" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="4" width="18" height="18" rx="2"/><line x1="16" y1="2" x2="16" y2="6"/><line x1="8" y1="2" x2="8" y2="6"/><line x1="3" y1="10" x2="21" y2="10"/></svg>`,
  sync: `<svg class="nav-ico" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><polyline points="23 4 23 10 17 10"/><polyline points="1 20 1 14 7 14"/><path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"/></svg>`,
  spark: `<svg class="nav-ico" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 3l1.9 5.8L20 11l-6.1 2.2L12 19l-1.9-5.8L4 11l6.1-2.2z"/></svg>`
};

function esc(value) {
  return String(value ?? "").replace(/[&<>"']/g, c => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  }[c]));
}

function toast(message) {
  const node = $("#toast");
  node.textContent = message;
  node.classList.add("show");
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => node.classList.remove("show"), 2800);
}

function activeSession() {
  return workspace?.sessions.find(s => s.id === workspace.activeSessionId && s.status === "ACTIVE") || null;
}

function activeProvider() {
  if (!workspace || workspace.activeProviderId === "LOCAL") return null;
  return workspace.aiProviders.find(p => p.id === workspace.activeProviderId) || workspace.aiProviders[0] || null;
}

function pageHead(title, subtitle, extra = "") {
  return `<div class="page-head"><div><p class="eyebrow">FOCUSFLOW / ${esc(page.toUpperCase())}</p><h1>${title}</h1><p>${subtitle}</p></div>${extra}</div>`;
}

function emptyState(message) {
  return `<div class="empty">${esc(message)}</div>`;
}

function metric(value, label) {
  return `<div class="metric"><div class="metric-value">${esc(value)}</div><div class="metric-label">${esc(label)}</div></div>`;
}

function button(action, label, cls = "btn", attrs = "") {
  return `<button class="${cls}" data-action="${esc(action)}" ${attrs}>${label}</button>`;
}

function renderStars(subjectId, chapterName) {
  const level = getChapterConfidence(workspace, subjectId, chapterName);
  return `<div class="stars" role="group" aria-label="Confidence rating for ${esc(chapterName)}">${[1, 2, 3, 4, 5].map(star => `<button class="star-btn ${star <= level ? "on" : ""}" data-action="rate-chapter" data-subject="${esc(subjectId)}" data-chapter="${esc(chapterName)}" data-stars="${star}" title="${star} star confidence">★</button>`).join("")}</div>`;
}

function taskRow(task, { session = false } = {}) {
  const checked = task.status === "DONE" || task.completed;
  const subj = task.subjectId ? workspace.subjects.find(s => s.id === task.subjectId)?.name || "Subject" : "Unassigned";
  const subtaskHtml = !session && task.subtasks?.length ? `<div class="subtask-list">${task.subtasks.map(sub => {
    const item = typeof sub === "string" ? { id: sub, title: sub, completed: false } : sub;
    return `<label class="subtask-row"><input type="checkbox" data-action="toggle-subtask" data-id="${esc(task.id)}" data-subtask-id="${esc(item.id)}" ${item.completed ? "checked" : ""}><span class="${item.completed ? "subtask-done" : ""}">${esc(item.title)}</span></label>`;
  }).join("")}</div>` : "";

  const durationPill = session
    ? ""
    : `<button class="chip-btn" data-action="quick-time" data-id="${esc(task.id)}" title="Set or change estimated duration">${task.estimatedMinutes ? `~${esc(task.estimatedMinutes)}m` : "+ Time"}</button>`;

  const focusBtn = !session && !checked
    ? `<button class="btn sm good" title="Start focus for this task" data-action="focus-task" data-id="${esc(task.id)}">${ICONS.play}<span>Focus</span></button>`
    : "";

  const actions = session
    ? `<button class="icon-btn" title="Remove from session" data-action="delete-session-task" data-id="${esc(task.id)}">×</button>`
    : `<div class="row task-actions">${focusBtn}${durationPill}<button class="icon-btn" title="Edit task" data-action="edit-task" data-id="${esc(task.id)}">${ICONS.edit}</button><button class="icon-btn" title="Delete task" data-action="delete-task" data-id="${esc(task.id)}">×</button></div>`;

  return `<div class="list-item"><input class="check" type="checkbox" data-action="${session ? "toggle-session-task" : "toggle-task"}" data-id="${esc(task.id)}" ${checked ? "checked" : ""}><div class="grow"><strong style="${checked ? "text-decoration:line-through;opacity:.58" : ""}">${esc(task.title)}</strong><small>${esc(subj)}${task.chapter ? ` · ${esc(task.chapter)}` : ""}${task.estimatedMinutes ? ` · ~${esc(task.estimatedMinutes)}m` : " · Untimed"}</small>${subtaskHtml}</div>${actions}</div>`;
}

function carryoverItemHtml(task) {
  const subj = task.subjectId ? workspace.subjects.find(s => s.id === task.subjectId)?.name : "";
  return `<div class="list-item carryover-item">
    <input class="check" type="checkbox" data-action="toggle-task" data-id="${esc(task.id)}" aria-label="Mark ${esc(task.title)} done">
    <div class="grow">
      <strong>${esc(task.title)}</strong>
      <span class="left-out-note">You left this out · From ${esc(task.scheduledDateKey || "earlier")}${subj ? ` · ${esc(subj)}` : ""}${task.estimatedMinutes ? ` · ~${esc(task.estimatedMinutes)}m` : ""}</span>
    </div>
    <div class="row task-actions">
      <button class="btn sm danger" data-action="focus-task" data-id="${esc(task.id)}" title="Focus now">${ICONS.play}</button>
      <button class="btn sm" data-action="carry-task" data-id="${esc(task.id)}">Today</button>
      <button class="icon-btn" title="Dismiss reminder" data-action="dismiss-carryover" data-id="${esc(task.id)}">×</button>
    </div>
  </div>`;
}

function activeTimerCard(session, compact = false) {
  const time = computeSession(session);
  const planned = time.plannedMs || 0;
  const progress = planned ? Math.min(100, Math.round((time.focusElapsedMs / planned) * 100)) : 0;
  const display = time.isOnBreak
    ? formatClock(time.breakRemainingMs)
    : time.remainingMs == null ? formatClock(time.focusElapsedMs) : formatClock(time.remainingMs);
  const label = time.isOnBreak ? "BREAK TIME REMAINING" : session.mode === "OPEN_ENDED" ? "FOCUS TIME ELAPSED" : "TIME REMAINING";
  return `<div class="card" data-active-timer-card="1">
    <div class="row between">
      <div>
        <p class="eyebrow" data-timer-eyebrow="1">${time.isOnBreak ? "BREAK IN PROGRESS" : session.pausedAt ? "SESSION PAUSED" : "FOCUS SESSION ACTIVE"}</p>
        <div class="card-title">${esc(session.label)}</div>
      </div>
      <span class="pill ${session.strictMode ? "warn" : "good"}">${session.strictMode ? "STRICT SHIELD" : "RELAXED"}</span>
    </div>
    <div class="timer-face">
      <div class="timer-value" data-timer-value="1">${display}</div>
      <div class="timer-label" data-timer-label="1">${label}</div>
    </div>
    ${!time.isOnBreak && planned ? `<div class="progress"><span data-timer-progress="1" style="width:${progress}%"></span></div>` : ""}
    <div class="row wrap">
      ${button("pause-session", session.pausedAt ? "Resume" : "Pause", "btn ghost")}
      ${!compact && session.mode === "TIMED" ? button("edit-session-duration", "+5m / Duration", "btn ghost") : ""}
      ${compact ? button("open-focus", "Focus view", "btn") : ""}
      ${button("end-session", "Finish", "btn primary")}
    </div>
    ${compact ? "" : `<p class="section-note">${time.isOnBreak ? "Your focus session resumes automatically when this break ends." : "Session timers run via background alarms even if this panel closes."}</p>`}
  </div>`;
}

function renderAuth() {
  workspaceShell.classList.add("hidden");
  authGate.classList.remove("hidden");
  authGate.innerHTML = `<div class="auth-panel">
    <div class="brand-mark">F</div>
    <p class="eyebrow">ALL DEVICES, ONE ACCOUNT</p>
    <h1>Welcome to FocusFlow</h1>
    <p>Sign in with the same Google account used on your Android phones to sync tasks, focus sessions, widgets, subjects, calendar &amp; settings everywhere.</p>
    <div class="feature-row"><strong>Google account sign-in</strong><div class="small muted">One-tap Google sign-in mapped cleanly to your FocusFlow workspace.</div></div>
    <div class="feature-row"><strong>Real-time phone + browser sync</strong><div class="small muted">Tasks, subtasks, sessions, calendar, goals, widgets, subjects, chapters, confidence stars &amp; presets sync automatically.</div></div>
    <div class="feature-row"><strong>Today's To-Do &amp; site shield</strong><div class="small muted">Dictate daily tasks, catch previous-day items left out, and shield distracting websites in Chrome.</div></div>
    <button id="googleSignIn" class="btn primary full">Continue with Google</button>
    <button id="continueLocal" class="btn ghost full" style="margin-top:8px">Continue without signing in</button>
    <p class="tiny muted" style="margin-top:10px">You can switch to Google sign-in anytime from the profile badge or Settings.</p>
    <p class="tiny danger-text" id="authError"></p>
  </div>`;

  $("#googleSignIn").addEventListener("click", async () => {
    const btn = $("#googleSignIn");
    btn.disabled = true;
    btn.textContent = "Connecting to Google…";
    try {
      auth = await signInWithGoogle();
      workspaceShell.classList.remove("hidden");
      authGate.classList.add("hidden");
      try {
        await syncCloud({ quiet: true });
        toast("Signed in & workspace synced.");
      } catch (syncError) {
        toast(`Signed in. Cloud sync needs attention: ${syncError.message}`);
      }
      render();
    } catch (error) {
      $("#authError").textContent = error.message;
      btn.disabled = false;
      btn.textContent = "Continue with Google";
    }
  });

  $("#continueLocal").addEventListener("click", async () => {
    workspaceShell.classList.remove("hidden");
    authGate.classList.add("hidden");
    render();
    await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
  });
}

function renderHome() {
  const session = activeSession();
  const stats = computeStats(workspace);
  const today = todayKey(workspace.settings.timezone);
  const todos = workspace.tasks.filter(t => (t.scheduledDateKey === today || !t.scheduledDateKey) && t.status !== "DONE");
  const done = workspace.tasks.filter(t => t.scheduledDateKey === today && t.status === "DONE");
  const carry = workspace.tasks.filter(t => t.status !== "DONE" && !t.carryoverDismissed && t.scheduledDateKey && t.scheduledDateKey < today);
  const quote = ["Small steps, repeated daily, build momentum.", "Start with the next task, not the whole mountain.", "Consistency makes difficult work feel manageable."][Number(today.slice(-2)) % 3];
  const widgets = workspace.widgets.filter(w => w.enabled !== false).slice(0, 8);
  const recent = workspace.sessions.filter(s => s.status !== "ACTIVE").slice(0, 2);
  const hourNow = Number(new Intl.DateTimeFormat("en-IN", { timeZone: workspace.settings.timezone, hour: "2-digit", hourCycle: "h23" }).format(new Date()));
  const greeting = hourNow < 12 ? "Good morning" : hourNow < 17 ? "Good afternoon" : "Good evening";

  return `${pageHead(greeting, new Date().toLocaleDateString("en-IN", { timeZone: workspace.settings.timezone, weekday: "long", day: "numeric", month: "long" }), `<button class="pill" data-action="sync-now" title="Sync now">${esc(auth?.email || "LOCAL")}</button>`)}
    ${session ? activeTimerCard(session, true) : `<div class="card"><div class="row between"><div><p class="eyebrow">READY WHEN YOU ARE</p><div class="card-title">Make this study block count.</div><p class="section-note">Start a timed session, go open-ended, or describe your plan below.</p></div><div class="brand-mark small">F</div></div><div class="row wrap">${button("start-25", `${ICONS.play} Start Focus 25`, "btn primary")} ${button("start-open", "Open focus", "btn")}</div></div>`}
    <div class="grid-2">${metric(formatMinutes(stats.todayFocusMinutes), "FOCUSED TODAY")}${metric(String(done.length), "DONE TODAY")}${metric(String(todos.length), "LEFT TODAY")}${metric(`${stats.streakDays}d`, "STUDY STREAK")}</div>
    <div class="card">
      <div class="card-title"><span>Quick Study Start</span><span class="pill">${activeProvider() ? esc(activeProvider().name) : "AI + LOCAL"}</span></div>
      <p class="section-note">Dictate or type your study plan. FocusFlow extracts subjects, chapters and times when stated.</p>
      <div class="field"><textarea id="quickPlan" class="textarea" placeholder="e.g. Solve 20 Physics PYQs on Thermodynamics and revise calculus for 45 minutes"></textarea></div>
      <div class="row wrap">
        <button class="btn ghost" data-action="voice" data-target="quickPlan">${ICONS.mic} Dictate</button>
        <button class="btn" data-action="extract-plan">Preview tasks</button>
        <button class="btn primary" data-action="quick-start">${ICONS.play} Start focus</button>
      </div>
      <div id="planPreview"></div>
    </div>
    ${carry.length ? `<div class="card carryover-card"><div class="card-title"><span class="danger-text">Left unfinished from earlier</span><span class="pill bad">${carry.length}</span></div><div class="list">${carry.slice(0, 4).map(t => carryoverItemHtml(t)).join("")}</div></div>` : ""}
    <div class="card">
      <div class="card-title"><span>Today's To-Do</span><span class="pill">${done.length}/${done.length + todos.length}</span></div>
      <div class="progress"><span style="width:${done.length + todos.length ? Math.round((done.length / (done.length + todos.length)) * 100) : 0}%"></span></div>
      ${[...todos, ...done].length ? `<div class="list">${[...todos, ...done].slice(0, 6).map(t => taskRow(t)).join("")}</div>` : emptyState("Nothing planned for today yet. Dictate or add a task.")}
      <div class="row between" style="margin-top:10px">${button("add-task", "+ Add task", "btn")} ${button("go-tasks", "All tasks & Dictate →", "btn ghost")}</div>
    </div>
    <div class="card">
      <div class="card-title"><span>Your shortcuts</span><span class="muted tiny">SYNCED WIDGETS</span></div>
      <div class="grid-2">${widgets.map(w => `<button class="subject-chip accent-${esc(w.accent || "INDIGO")} ${w.size === "LARGE" ? "wide" : ""}" data-action="run-widget" data-id="${esc(w.id)}"><strong>${esc(w.title)}</strong><div class="tiny muted">${esc((w.kind || "TIMER").replaceAll("_", " "))}${w.minutes && w.mode !== "OPEN_ENDED" ? ` · ${esc(w.minutes)}m` : ""}${w.presetTasks?.length ? ` · ${w.presetTasks.length} tasks` : ""}</div></button>`).join("")}</div>
      <div class="row" style="margin-top:10px">${button("go-widgets", "Customize widgets", "btn ghost")}</div>
    </div>
    ${recent.length ? `<div class="card"><div class="card-title"><span>Recent sessions</span>${button("go-history", "History →", "btn ghost sm")}</div><div class="list">${recent.map(s => {
      const t = computeSession(s, s.endedAt || Date.now());
      return `<div class="list-item"><div class="grow"><strong>${esc(s.label)}</strong><small>${formatMinutes(Math.round(t.focusElapsedMs / 60000))} · ${esc(s.status)}</small></div><button class="btn sm ghost" data-action="session-summary" data-id="${esc(s.id)}">Reflection</button></div>`;
    }).join("")}</div></div>` : ""}
    <div class="card soft"><div class="card-title">Daily focus note</div><p class="small muted">“${esc(quote)}”</p></div>`;
}

function renderFocus() {
  const session = activeSession();
  if (!session) {
    const presets = workspace.presets;
    return `${pageHead("Focus", "Choose a session mode, load a saved preset, or prepare tasks.")}
      <div class="grid-2">
        <div class="card"><p class="eyebrow">TIMED</p><div class="metric-value">25:00</div><p class="section-note">Focused block with strict shield.</p>${button("start-25", "Start Focus 25", "btn primary full")}</div>
        <div class="card"><p class="eyebrow">OPEN-ENDED</p><div class="metric-value">∞</div><p class="section-note">Count elapsed focus freely.</p>${button("start-open", "Start open focus", "btn full")}</div>
      </div>
      <div class="card">
        <div class="card-title">Custom session</div>
        <div class="field"><label class="field-label">Session label</label><input id="sessionLabel" class="input" placeholder="e.g. Physics revision" value="Study session"></div>
        <div class="grid-2">
          <div class="field"><label class="field-label">Mode</label><select id="sessionMode" class="select"><option value="TIMED">Timed</option><option value="OPEN_ENDED">Open-ended</option></select></div>
          <div class="field"><label class="field-label">Duration (minutes)</label><input id="sessionMinutes" class="input" type="number" min="1" max="720" value="45"></div>
        </div>
        <label class="row small"><input id="sessionStrict" class="check" type="checkbox" ${workspace.settings.strictDefault ? "checked" : ""}> Strict website shield</label>
        <div class="field" style="margin-top:12px"><label class="field-label">Session tasks (one per line)</label><textarea id="sessionTasksInput" class="textarea" placeholder="Revise notes&#10;Solve 20 PYQs"></textarea></div>
        ${button("start-custom", `${ICONS.play} Start session`, "btn primary full")}
      </div>
      <div class="card">
        <div class="card-title"><span>Saved presets</span> ${button("save-preset", "+ Save current", "btn ghost sm")}</div>
        ${presets.length ? `<div class="list">${presets.map(p => `<div class="list-item"><div class="grow"><strong>${esc(p.name)}</strong><small>${esc(p.mode)}${p.minutes ? ` · ${esc(p.minutes)}m` : ""}${p.tasks?.length ? ` · ${p.tasks.length} tasks` : ""}</small></div><div class="row"><button class="btn sm primary" data-action="load-preset" data-id="${esc(p.id)}">Use</button><button class="icon-btn" title="Delete preset" data-action="delete-preset" data-id="${esc(p.id)}">×</button></div></div>`).join("")}</div>` : emptyState("Save a session setup to reuse it across devices.")}
      </div>`;
  }
  const time = computeSession(session);
  const tasks = workspace.sessionTasks.filter(t => t.sessionId === session.id);
  const completed = tasks.filter(t => t.completed).length;
  const breaks = computeEarnedBreaks(completed, session.shortBreaksUsed, session.longBreaksUsed, workspace.settings);
  return `${pageHead("Stay in the zone", "Session state syncs cleanly across devices when completed.")}${activeTimerCard(session)}
    <div class="grid-2">${metric(`${completed}/${tasks.length}`, "SESSION TASKS")}${metric(formatMinutes(Math.floor(time.breakElapsedMs / 60000)), "BREAK TIME")}</div>
    <div class="card">
      <div class="card-title"><span>Session checklist</span><span class="pill">${completed} complete</span></div>
      ${tasks.length ? `<div class="list">${tasks.map(t => taskRow(t, { session: true })).join("")}</div>` : emptyState("Add tasks to track progress and earn breaks.")}
      <div class="row" style="margin-top:10px">${button("add-session-task", "+ Add task", "btn ghost")}</div>
    </div>
    <div class="card">
      <div class="card-title">Earned breaks</div>
      <p class="section-note">Every ${workspace.settings.defaultShortTasks} task(s) earns a ${workspace.settings.defaultShortMinutes}m short break; every ${workspace.settings.defaultLongTasks} task(s) earns a ${workspace.settings.defaultLongMinutes}m long break.</p>
      <div class="grid-2">${metric(String(breaks.shortAvailable), `${workspace.settings.defaultShortMinutes} MIN SHORT`)}${metric(String(breaks.longAvailable), `${workspace.settings.defaultLongMinutes} MIN LONG`)}</div>
      <div class="row wrap" style="margin-top:10px">${button("start-short-break", `Short break (${workspace.settings.defaultShortMinutes}m)`, "btn good")} ${button("start-long-break", `Long break (${workspace.settings.defaultLongMinutes}m)`, "btn good")}</div>
      ${time.isOnBreak ? `<div style="margin-top:8px">${button("end-break", "End break now", "btn full")}</div>` : ""}
    </div>`;
}

function renderTasks() {
  const today = todayKey(workspace.settings.timezone);
  const list = workspace.tasks.filter(t => activeTaskView === "all" || t.scheduledDateKey === today || (!t.scheduledDateKey && activeTaskView === "today"));
  const pending = list.filter(t => t.status !== "DONE");
  const done = list.filter(t => t.status === "DONE");
  const carry = workspace.tasks.filter(t => t.status !== "DONE" && !t.carryoverDismissed && t.scheduledDateKey && t.scheduledDateKey < today);

  return `${pageHead("Tasks", "Dictate today's to-dos, track leftover tasks, and launch 1-tap focus.", button("add-task", "+ New task", "btn primary"))}
    <div class="card">
      <div class="card-title"><span>Dictate Today's To-Do</span><span class="pill">OPTIONAL TIME</span></div>
      <p class="section-note">Tell FocusFlow what you want to do today. Time is estimated only when mentioned; otherwise tasks stay untimed until you set one.</p>
      <div class="field"><textarea id="todayTodoInput" class="textarea" placeholder="e.g. Revise NCERT Organic Chemistry; solve 20 Electrostatics numericals for 40 min; read English notes"></textarea></div>
      <div class="row wrap">
        <button class="btn ghost" data-action="voice" data-target="todayTodoInput">${ICONS.mic} Dictate</button>
        <button class="btn primary" data-action="extract-today-todos">${ICONS.spark} Add to Today's list</button>
      </div>
    </div>
    ${carry.length ? `<div class="card carryover-card"><div class="card-title"><span class="danger-text">You left these out</span><span class="pill bad">${carry.length}</span></div><p class="section-note">Previous-day tasks remain highlighted in red until ticked off or dismissed.</p><div class="list">${carry.map(t => carryoverItemHtml(t)).join("")}</div></div>` : ""}
    <div class="row" style="margin-bottom:10px">
      <button class="nav-item ${activeTaskView === "today" ? "active" : ""}" data-action="task-view" data-view="today">Today</button>
      <button class="nav-item ${activeTaskView === "all" ? "active" : ""}" data-action="task-view" data-view="all">All tasks (${workspace.tasks.length})</button>
    </div>
    <div class="grid-2">${metric(String(pending.length), "PENDING")}${metric(String(done.length), "DONE")}</div>
    <div class="card"><div class="card-title">To do</div>${pending.length ? `<div class="list">${pending.map(t => taskRow(t)).join("")}</div>` : emptyState("You are clear. Dictate or add a task when ready.")}</div>
    <div class="card"><div class="card-title">Completed</div>${done.length ? `<div class="list">${done.map(t => taskRow(t)).join("")}</div>` : emptyState("Completed tasks will appear here.")}</div>`;
}

function renderCalendar() {
  const cells = buildMonth(monthCursor, workspace.settings.timezone);
  const monthLabel = monthCursor.toLocaleDateString("en-IN", { month: "long", year: "numeric", timeZone: workspace.settings.timezone });
  const events = workspace.calendarEvents
    .filter(e => dateKey(new Date(e.startDateTime)) === selectedDate)
    .sort((a, b) => a.startDateTime - b.startDateTime);
  const hasManualHoliday = events.some(e => e.eventType === "HOLIDAY");
  const suggested = suggestedSchoolPwEvents(selectedDate, workspace.calendarEvents);
  const selectedHoliday = indianHoliday(selectedDate);
  const goals = workspace.studyGoals.filter(g => g.status === "ACTIVE");

  const dayPanel = calendarDetailsOpen ? `<div class="card">
    <div class="card-title">
      <span>${esc(dateFromKey(selectedDate).toLocaleDateString("en-IN", { weekday: "long", day: "numeric", month: "long", timeZone: workspace.settings.timezone }))}</span>
      <div class="row">
        ${selectedHoliday ? `<span class="pill warn">${esc(selectedHoliday)}</span>` : ""}
        <button class="btn sm ghost" data-action="toggle-off-day" data-date="${esc(selectedDate)}">${hasManualHoliday ? "Restore Day" : "Mark Off Day"}</button>
      </div>
    </div>
    ${events.length ? `<div class="list">${events.map(e => `<div class="list-item"><div class="grow"><strong>${esc(e.title)}</strong><small>${new Date(e.startDateTime).toLocaleTimeString("en-IN", { timeZone: workspace.settings.timezone, hour: "2-digit", minute: "2-digit" })} · ${esc(e.durationMinutes || 0)}m · ${esc(e.eventType)}</small></div><div class="row task-actions">${e.eventType !== "HOLIDAY" ? `<button class="btn sm good" title="Focus this block" data-action="focus-event" data-id="${esc(e.id)}">${ICONS.play}</button><button class="btn sm ghost" title="Reschedule +1 day" data-action="reschedule-event" data-id="${esc(e.id)}">+1d</button>` : ""}<button class="icon-btn" data-action="edit-event" data-id="${esc(e.id)}">${ICONS.edit}</button><button class="icon-btn" data-action="delete-event" data-id="${esc(e.id)}">×</button></div></div>`).join("")}</div>` : emptyState("No personal events on this date.")}
    ${suggested.length ? `<div class="divider"></div><p class="eyebrow">SCHOOL &amp; PW TIMETABLE (+1H / 45M REST BUFFER)</p>${suggested.map(e => `<div class="list-item"><div class="grow"><strong>${esc(e.title)}</strong><small>${new Date(e.startDateTime).toLocaleTimeString("en-IN", { timeZone: workspace.settings.timezone, hour: "2-digit", minute: "2-digit" })} – ${new Date(e.endDateTime).toLocaleTimeString("en-IN", { timeZone: workspace.settings.timezone, hour: "2-digit", minute: "2-digit" })}</small></div><span class="pill">${e.eventType === "SCHOOL_CLASS" ? "SCHOOL" : "PW"}</span></div>`).join("")}` : ""}
    <div class="row between" style="margin-top:10px">
      ${button("add-event", "+ Add event", "btn")}
      ${button("collapse-calendar-day", "Full calendar ↑", "btn ghost sm")}
    </div>
  </div>` : "";

  return `${pageHead("Study calendar", calendarDetailsOpen ? "Tap the selected date again to return to the full calendar." : "Tap any date to view or edit plans for that day.")}
    <div class="card">
      <div class="row between">
        <button class="icon-btn" data-action="month-prev" aria-label="Previous month">←</button>
        <strong>${esc(monthLabel)}</strong>
        <button class="icon-btn" data-action="month-next" aria-label="Next month">→</button>
      </div>
      <div class="calendar-grid ${calendarDetailsOpen ? "" : "full-mode"}" style="margin-top:8px">
        <span class="calendar-weekday">S</span><span class="calendar-weekday">M</span><span class="calendar-weekday">T</span><span class="calendar-weekday">W</span><span class="calendar-weekday">T</span><span class="calendar-weekday">F</span><span class="calendar-weekday">S</span>
        ${cells.map(day => {
          const dayEvs = workspace.calendarEvents.filter(e => dateKey(new Date(e.startDateTime)) === day.key);
          const hasHoliday = day.holiday || dayEvs.some(e => e.eventType === "HOLIDAY");
          const hasStudy = dayEvs.some(e => e.eventType !== "HOLIDAY");
          return `<button class="calendar-day ${day.inMonth ? "" : "dim"} ${day.isToday ? "today" : ""} ${calendarDetailsOpen && selectedDate === day.key ? "selected" : ""} ${hasHoliday ? "holiday-cell" : ""}" data-action="select-date" data-date="${day.key}">${day.day}${hasStudy ? `<span class="dot"></span>` : ""}${hasHoliday ? `<span class="holiday">${esc(day.holiday || "Off")}</span>` : ""}</button>`;
        }).join("")}
      </div>
      <div class="row between" style="margin-top:10px">
        <span class="tiny muted">● Study event · Tap selected date again to expand</span>
        ${button("today-date", "Today", "btn ghost sm")}
      </div>
    </div>
    ${dayPanel}
    <div class="card">
      <div class="card-title">AI Study Planner &amp; Holiday Override</div>
      <p class="section-note">Schedules goals after School's 1h buffer and PW's 45m rest buffer (21:15+ IST). Supports "Friday is off", "tomorrow is off", or "complete 140 Physics PYQs in 7 days".</p>
      <div class="field"><textarea id="calendarPlan" class="textarea" placeholder="e.g. Complete 140 Physics PYQs in 7 days. Tomorrow is off."></textarea></div>
      <div class="row wrap">
        <button class="btn ghost" data-action="voice" data-target="calendarPlan">${ICONS.mic} Dictate</button>
        ${button("plan-calendar", "Generate plan", "btn primary")}
      </div>
      <div id="calendarPlanPreview"></div>
    </div>
    <div class="card">
      <div class="card-title">Active study goals</div>
      ${goals.length ? goals.map(g => `<div class="list-item"><div class="grow"><strong>${esc(g.title)}</strong><small>${esc(g.completedTarget)}/${esc(g.totalTarget)} ${esc(g.unit)} · ${esc(g.dailyTarget)}/day</small><div class="progress"><span style="width:${Math.min(100, Math.round((g.completedTarget / g.totalTarget) * 100))}%"></span></div></div><button class="icon-btn" title="Log progress" data-action="update-goal" data-id="${esc(g.id)}">+</button><button class="icon-btn" title="Delete goal" data-action="delete-goal" data-id="${esc(g.id)}">×</button></div>`).join("") : emptyState("No active goals yet.")}
    </div>`;
}

function renderStats() {
  const stats = computeStats(workspace);
  const series = statsRange === "weekly" ? stats.weeklyBuckets : statsRange === "monthly" ? stats.dailyMinutes.slice(-30) : stats.weekDays;
  const max = Math.max(1, ...series.map(x => x[1]));
  const bars = series.map(([label, mins]) => `<div class="chart-col"><div class="chart-bar" style="height:${Math.max(3, (mins / max) * 74)}px" title="${esc(label)}: ${esc(mins)} min"></div><span class="chart-label">${esc(String(label).slice(-5))}</span></div>`).join("");

  const subjectTotals = new Map();
  for (const session of workspace.sessions.filter(s => s.status === "COMPLETED")) {
    const linked = workspace.sessionTasks.filter(t => t.sessionId === session.id && t.completed);
    const minutes = Math.max(0, Math.round(((session.endedAt || Date.now()) - session.startedAt - (session.breakMsCompleted || 0)) / 60000));
    const names = new Set(linked.map(t => t.subjectId).filter(Boolean));
    for (const id of names) subjectTotals.set(id, (subjectTotals.get(id) || 0) + minutes / Math.max(1, names.size));
  }
  const maxSubj = Math.max(1, ...subjectTotals.values());

  return `${pageHead("Your progress", "Time trends, subject balance, and chapter confidence ratings.")}
    <div class="grid-2">${metric(formatMinutes(stats.totalFocusMinutes), "LIFETIME FOCUS")}${metric(formatMinutes(stats.todayFocusMinutes), "TODAY")}${metric(formatMinutes(stats.weekFocusMinutes), "LAST 7 DAYS")}${metric(`${stats.streakDays}d`, "STREAK DAYS")}</div>
    <div class="card">
      <div class="card-title">
        <span>Focus trend</span>
        <div class="chip-row">
          <button class="chip-btn ${statsRange === "daily" ? "active" : ""}" data-action="stats-range" data-range="daily">7D</button>
          <button class="chip-btn ${statsRange === "weekly" ? "active" : ""}" data-action="stats-range" data-range="weekly">4W</button>
          <button class="chip-btn ${statsRange === "monthly" ? "active" : ""}" data-action="stats-range" data-range="monthly">30D</button>
        </div>
      </div>
      ${series.some(x => x[1] > 0) ? `<div class="chart">${bars}</div>` : emptyState("Complete a focus session to see your trend chart.")}
    </div>
    <div class="card">
      <div class="card-title">Task completion</div>
      <div class="grid-2">${metric(String(stats.completedTasks), "COMPLETED")}${metric(String(stats.pendingTasks), "PENDING")}</div>
      <div class="progress"><span style="width:${stats.completedTasks + stats.pendingTasks ? (stats.completedTasks / (stats.completedTasks + stats.pendingTasks)) * 100 : 0}%"></span></div>
    </div>
    <div class="card">
      <div class="card-title">Time by subject</div>
      ${[...subjectTotals.entries()].length ? [...subjectTotals.entries()].sort((a, b) => b[1] - a[1]).map(([id, mins]) => `<div class="row between small" style="margin:9px 0"><strong>${esc(workspace.subjects.find(s => s.id === id)?.name || "Other")}</strong><span class="muted">${formatMinutes(Math.round(mins))}</span></div><div class="bar-track"><span style="width:${Math.min(100, (mins / maxSubj) * 100)}%"></span></div>`).join("") : emptyState("Attach subject-linked tasks to sessions to see the subject breakdown.")}
    </div>
    <div class="card">
      <div class="card-title">Chapter progress &amp; confidence</div>
      ${workspace.subjects.filter(s => workspace.chapters[s.id]?.length).map(s => `<div class="divider"></div><strong>${esc(s.name)}</strong>${workspace.chapters[s.id].map(ch => {
        const related = workspace.tasks.filter(t => t.chapter === ch);
        return `<div class="row between small" style="margin-top:8px"><span>${esc(ch)}</span><div class="row">${renderStars(s.id, ch)}<span class="muted tiny">${related.filter(t => t.status === "DONE").length}/${related.length}</span></div></div>`;
      }).join("")}`).join("")}
    </div>`;
}

function renderShield() {
  const session = activeSession();
  return `${pageHead("App & website shield", "Browser websites are shielded while a strict focus session runs.")}
    <div class="card">
      <div class="row between"><div><div class="card-title">Shield status</div><p class="section-note">${session ? "Focus session active." : "Rules are armed for your next strict session."} Chrome shield rules sync separately from Android app packages.</p></div><span class="pill ${session?.strictMode ? "good" : "warn"}">${session?.strictMode ? "ACTIVE" : "STANDBY"}</span></div>
      <div class="divider"></div>
      <label class="row between"><span><strong>Block all non-essential websites</strong><small class="muted tiny" style="display:block">Only allowlist domains stay reachable.</small></span><input class="toggle" type="checkbox" data-setting="blockAllExceptAllowed" ${workspace.settings.blockAllExceptAllowed ? "checked" : ""}></label>
      <div class="divider"></div>
      <label class="row between"><span><strong>Skip YouTube Home feed</strong><small class="muted tiny" style="display:block">Redirects Home to Subscriptions during focus.</small></span><input class="toggle" type="checkbox" data-setting="skipYoutubeHomeFeed" ${workspace.settings.skipYoutubeHomeFeed ? "checked" : ""}></label>
      <div class="divider"></div>
      <div class="field"><label class="field-label">YouTube Shorts policy</label><select id="shortsMode" class="select"><option value="OFF" ${workspace.settings.blockYoutubeShorts === "OFF" ? "selected" : ""}>Off</option><option value="DURING_SESSIONS" ${workspace.settings.blockYoutubeShorts === "DURING_SESSIONS" ? "selected" : ""}>During focus sessions</option><option value="ALWAYS" ${workspace.settings.blockYoutubeShorts === "ALWAYS" ? "selected" : ""}>Always</option></select></div>
      <div class="field"><label class="row between"><span><strong>Daily YouTube Shorts limit</strong><small class="muted tiny" style="display:block">Counts Shorts viewed and blocks Shorts when the shared daily cap is used.</small></span><input class="toggle" type="checkbox" data-setting="shortsDailyLimitEnabled" ${workspace.settings.shortsDailyLimitEnabled ? "checked" : ""}></label><label class="field-label">Shorts per day</label><input id="shortsDailyLimit" class="input" type="number" min="1" max="500" value="${Math.max(1, Number(workspace.settings.shortsDailyLimit || 20))}"></div>
      <div class="divider"></div>
      <div class="field"><label class="field-label">Website/app groups (JSON)</label><small class="muted tiny">Each group has id, name, dailyLimitMinutes, and hosts. Domains in one group share one daily allowance.</small><textarea id="appLimitGroupsJson" class="input" rows="7" spellcheck="false">${esc(JSON.stringify(workspace.settings.appLimitGroups || [], null, 2))}</textarea><button class="btn primary full" data-action="save-app-limit-groups">Save groups</button></div>
      <label class="row between"><span><strong>Keep blocked sites blocked during breaks</strong><small class="muted tiny" style="display:block">Enforce site blocklist even during earned breaks.</small></span><input class="toggle" type="checkbox" data-setting="blockSitesDuringBreaks" ${workspace.settings.blockSitesDuringBreaks ? "checked" : ""}></label>
      <div class="divider"></div>
      <label class="row between"><span><strong>Block YouTube completely</strong><small class="muted tiny" style="display:block">Block all YouTube pages during focus.</small></span><input class="toggle" type="checkbox" data-setting="blockYoutubeSite" ${workspace.settings.blockYoutubeSite ? "checked" : ""}></label>
      <div style="margin-top:8px"><label class="row between"><span><strong>Keep YouTube blocked during breaks</strong><small class="muted tiny" style="display:block">Synced across Android &amp; Chrome.</small></span><input class="toggle" type="checkbox" data-setting="blockYoutubeSiteDuringBreaks" ${workspace.settings.blockYoutubeSiteDuringBreaks ? "checked" : ""}></label></div>
      <div class="divider"></div>
      <button class="btn primary full" data-action="enable-site-access">Enable browser website access</button>
    </div>
    <div class="card">
      <div class="card-title">Blocked websites</div>
      <div class="field"><div class="row"><input id="blockedDomain" class="input" placeholder="instagram.com"><button class="btn" data-action="add-blocked-site">Add</button></div></div>
      ${workspace.blockedSites.length ? workspace.blockedSites.map(site => `<div class="list-item"><div class="grow"><strong>${esc(site.domain)}</strong><small>Blocked during focus ${site.blockedDuringBreak ? "and breaks" : "only"}</small></div><button class="icon-btn" title="Toggle break block" data-action="toggle-break-site" data-id="${esc(site.id)}">${site.blockedDuringBreak ? "☑" : "□"}</button><button class="icon-btn" title="Remove" data-action="remove-site" data-id="${esc(site.id)}" data-list="blockedSites">×</button></div>`).join("") : emptyState("No blocked websites yet.")}
    </div>
    <div class="card">
      <div class="card-title">Allowed study websites</div>
      <div class="field"><div class="row"><input id="allowedDomain" class="input" placeholder="khanacademy.org"><button class="btn" data-action="add-allowed-site">Add</button></div></div>
      ${workspace.allowedSites.length ? workspace.allowedSites.map(site => `<div class="list-item"><div class="grow"><strong>${esc(site.domain)}</strong><small>Always allowed during focus</small></div><button class="icon-btn" title="Remove" data-action="remove-site" data-id="${esc(site.id)}" data-list="allowedSites">×</button></div>`).join("") : emptyState("No allowlisted websites yet.")}
    </div>`;
}

function renderSettings() {
  const provider = activeProvider();
  return `${pageHead("Settings", "Appearance, breaks, AI providers, and Google-account cloud sync.")}
    <div class="card">
      <div class="card-title">Google account &amp; multi-device sync</div>
      ${auth ? `<p class="small muted">Signed in as <strong>${esc(auth.email || "Google account")}</strong>. Every phone and Chrome signed in with this email shares tasks, sessions, widgets, subjects, chapters, confidence ratings, calendar, goals &amp; settings in real time.</p><div class="row wrap">${button("sync-now", `${ICONS.sync} Sync now`, "btn primary")} ${button("sign-out", "Sign out", "btn ghost")}</div>` : `<p class="small muted">Sign in with Google to sync your entire FocusFlow workspace with all your Android phones.</p>${button("connect-google", "Continue with Google", "btn primary")}`}
    </div>
    <div class="card">
      <div class="card-title">Appearance &amp; focus</div>
      <div class="field"><label class="field-label">Theme</label><select id="themeSelect" class="select"><option value="dark" ${workspace.settings.theme === "dark" ? "selected" : ""}>Dark</option><option value="light" ${workspace.settings.theme === "light" ? "selected" : ""}>Light</option><option value="system" ${workspace.settings.theme === "system" ? "selected" : ""}>System</option></select></div>
      <label class="row between"><span><strong>Strict shield by default</strong><small class="tiny muted" style="display:block">New focus sessions start with strict website shielding.</small></span><input class="toggle" type="checkbox" data-setting="strictDefault" ${workspace.settings.strictDefault ? "checked" : ""}></label>
    </div>
    <div class="card">
      <div class="card-title">Earned study breaks</div>
      <label class="row between"><span><strong>Enable earned breaks</strong><small class="tiny muted" style="display:block">Earn breaks by finishing session tasks.</small></span><input class="toggle" type="checkbox" data-setting="earnedBreaksEnabled" ${workspace.settings.earnedBreaksEnabled !== false ? "checked" : ""}></label>
      <div class="grid-2" style="margin-top:12px">
        <div class="field"><label class="field-label">Tasks for short break</label><input id="shortTasks" class="input" type="number" min="1" max="20" value="${esc(workspace.settings.defaultShortTasks)}"></div>
        <div class="field"><label class="field-label">Short break minutes</label><input id="shortMinutes" class="input" type="number" min="1" max="60" value="${esc(workspace.settings.defaultShortMinutes)}"></div>
        <div class="field"><label class="field-label">Tasks for long break</label><input id="longTasks" class="input" type="number" min="1" max="30" value="${esc(workspace.settings.defaultLongTasks)}"></div>
        <div class="field"><label class="field-label">Long break minutes</label><input id="longMinutes" class="input" type="number" min="1" max="90" value="${esc(workspace.settings.defaultLongMinutes)}"></div>
      </div>
      <button class="btn" data-action="save-breaks">Save break rules</button>
    </div>
    <div class="card">
      <div class="card-title">AI &amp; voice planner</div>
      <div class="field"><label class="field-label">Active planner</label><select id="activeAiProvider" class="select"><option value="LOCAL" ${!provider ? "selected" : ""}>FocusFlow local planner</option>${workspace.aiProviders.map(item => `<option value="${esc(item.id)}" ${provider?.id === item.id ? "selected" : ""}>${esc(item.name)}</option>`).join("")}</select></div>
      <label class="row between"><span><strong>Auto-generate session reflection</strong><small class="tiny muted" style="display:block">Save a summary after each finished session.</small></span><input class="toggle" type="checkbox" data-setting="autoSummaryEnabled" ${workspace.settings.autoSummaryEnabled !== false ? "checked" : ""}></label>
      <div class="divider"></div>
      ${button("manage-ai", "Configure AI provider (FreeLLMAPI / Gemini / OpenAI)", "btn full")}
    </div>
    <div class="card">
      <div class="card-title">Backup &amp; restore</div>
      <p class="section-note">Export or restore the full workspace JSON backup.</p>
      <div class="row wrap">${button("export-backup", "Export backup", "btn")} ${button("import-backup", "Import backup", "btn ghost")}</div>
      <input id="backupFile" type="file" accept="application/json,.json" class="hidden">
    </div>`;
}

function renderSubjects() {
  return `${pageHead("Subjects & chapters", "Synced subjects, Class 11 chapter catalogue & confidence ratings.", button("add-subject", "+ Subject", "btn primary"))}
    ${workspace.subjects.map(s => `<div class="card">
      <div class="row between">
        <strong>${esc(s.name)}</strong>
        <div class="row">
          ${button("add-chapter", "+ Chapter", "btn ghost sm", `data-id="${esc(s.id)}"`)}
          ${!s.builtIn ? `<button class="icon-btn" title="Rename subject" data-action="rename-subject" data-id="${esc(s.id)}">${ICONS.edit}</button><button class="icon-btn" title="Delete subject" data-action="delete-subject" data-id="${esc(s.id)}">×</button>` : ""}
        </div>
      </div>
      ${(workspace.chapters[s.id] || []).length ? `<div class="list" style="margin-top:8px">${workspace.chapters[s.id].map(ch => `<div class="list-item"><div class="grow"><strong>${esc(ch)}</strong></div>${renderStars(s.id, ch)}<button class="icon-btn" title="Rename chapter" data-action="rename-chapter" data-subject="${esc(s.id)}" data-chapter="${esc(ch)}">${ICONS.edit}</button><button class="icon-btn" title="Remove chapter" data-action="remove-chapter" data-subject="${esc(s.id)}" data-chapter="${esc(ch)}">×</button></div>`).join("")}</div>` : emptyState("No chapters added yet.")}
    </div>`).join("")}`;
}

function renderWidgets() {
  return `${pageHead("Widgets & shortcuts", "Customize dashboard cards synced across your phones & Chrome.", `<div class="row">${button("reset-widgets", "Reset", "btn ghost sm")} ${button("add-widget", "+ Widget", "btn primary sm")}</div>`)}
    <div class="card"><div class="list">${workspace.widgets.map((w, idx) => `<div class="list-item accent-${esc(w.accent || "INDIGO")}" style="border-left-width:3px">
      <div class="grow">
        <strong>${esc(w.title)}</strong>
        <small>${esc(w.kind)} · ${esc(w.size || "SMALL")}${w.minutes && w.mode !== "OPEN_ENDED" ? ` · ${esc(w.minutes)}m` : ""}${w.presetTasks?.length ? ` · ${w.presetTasks.length} preset tasks` : ""}</small>
      </div>
      <div class="row task-actions">
        ${idx > 0 ? `<button class="icon-btn" title="Move up" data-action="move-widget" data-dir="up" data-id="${esc(w.id)}">↑</button>` : ""}
        ${idx < workspace.widgets.length - 1 ? `<button class="icon-btn" title="Move down" data-action="move-widget" data-dir="down" data-id="${esc(w.id)}">↓</button>` : ""}
        <input class="toggle" type="checkbox" data-action="toggle-widget" data-id="${esc(w.id)}" ${w.enabled !== false ? "checked" : ""} aria-label="Toggle ${esc(w.title)}">
        <button class="icon-btn" title="Edit widget" data-action="edit-widget" data-id="${esc(w.id)}">${ICONS.edit}</button>
        <button class="icon-btn" title="Delete widget" data-action="delete-widget" data-id="${esc(w.id)}">×</button>
      </div>
    </div>`).join("")}</div></div>`;
}

function renderHistory() {
  const sessions = workspace.sessions.filter(s => s.status !== "ACTIVE").slice().sort((a, b) => (b.startedAt || 0) - (a.startedAt || 0));
  return `${pageHead("Session history", "Review completed and abandoned focus sessions.")}${sessions.length ? sessions.map(s => {
    const time = computeSession(s, s.endedAt || Date.now());
    const tasks = workspace.sessionTasks.filter(t => t.sessionId === s.id);
    return `<div class="card"><div class="row between"><strong>${esc(s.label)}</strong><span class="pill ${s.status === "COMPLETED" ? "good" : "warn"}">${esc(s.status)}</span></div><p class="small muted">${new Date(s.startedAt).toLocaleString("en-IN", { timeZone: workspace.settings.timezone, dateStyle: "medium", timeStyle: "short" })} · ${formatMinutes(Math.round(time.focusElapsedMs / 60000))} focused · ${tasks.filter(t => t.completed).length}/${tasks.length} tasks</p><div class="row">${button("session-summary", "View reflection", "btn ghost sm", `data-id="${esc(s.id)}"`)}<button class="icon-btn" title="Delete session" data-action="delete-session" data-id="${esc(s.id)}">×</button></div></div>`;
  }).join("") : emptyState("Completed sessions will appear here.")}`;
}

function render() {
  if (!workspace) return;
  document.body.classList.toggle("light", workspace.settings.theme === "light" || (workspace.settings.theme === "system" && matchMedia("(prefers-color-scheme: light)").matches));
  workspaceShell.classList.remove("hidden");
  authGate.classList.add("hidden");
  $$(".nav-item[data-page], .bottom-bar button[data-page]").forEach(el => el.classList.toggle("active", el.dataset.page === page));
  $("#profileBtn").textContent = (auth?.displayName || auth?.email || "G").trim().charAt(0).toUpperCase();
  const dot = $("#syncDot");
  dot.classList.toggle("local", !auth);
  dot.classList.toggle("syncing", Boolean(syncInFlight));
  dot.title = auth ? `Signed in as ${auth.email}` : "Local workspace";
  const pages = {
    home: renderHome, focus: renderFocus, tasks: renderTasks, calendar: renderCalendar,
    stats: renderStats, shield: renderShield, settings: renderSettings, subjects: renderSubjects,
    widgets: renderWidgets, history: renderHistory
  };
  main.innerHTML = (pages[page] || renderHome)();
}

function showModal(title, body, onSave, saveLabel = "Save", { danger = false } = {}) {
  modalRoot.innerHTML = `<div class="modal-backdrop" data-action="dismiss-modal"><div class="modal" role="dialog" aria-modal="true"><h2>${esc(title)}</h2>${body}<div class="modal-actions"><button class="btn ghost" data-action="dismiss-modal">Cancel</button><button class="btn ${danger ? "danger" : "primary"}" id="modalSave">${esc(saveLabel)}</button></div></div></div>`;
  $(".modal", modalRoot).addEventListener("click", e => e.stopPropagation());
  $("#modalSave", modalRoot).addEventListener("click", async () => {
    try { await onSave(modalRoot); modalRoot.innerHTML = ""; render(); }
    catch (error) { toast(error.message); }
  });
}

function modalInput(id, label, placeholder = "", type = "text", value = "") {
  return `<div class="field"><label class="field-label" for="${esc(id)}">${esc(label)}</label><input id="${esc(id)}" class="input" type="${esc(type)}" placeholder="${esc(placeholder)}" value="${esc(value)}"></div>`;
}

async function persist({ sync = true } = {}) {
  await saveWorkspace(workspace);
  if (sync && auth?.uid) queueCloudSync();
}

function queueCloudSync() {
  if (!auth?.uid) return;
  clearTimeout(syncDebounceTimer);
  syncDebounceTimer = setTimeout(() => {
    void syncCloud({ quiet: true }).catch(() => {});
  }, 1500);
}

async function syncCloud({ quiet = false } = {}) {
  if (!auth?.uid) throw new Error("Sign in with Google to sync your workspace.");
  if (syncInFlight) return false;
  syncInFlight = true;
  const dot = $("#syncDot");
  dot?.classList.add("syncing");
  try {
    const user = { uid: auth.uid, email: auth.email, displayName: auth.displayName, photoUrl: auth.photoUrl };
    await ensureUserProfile(user);
    const cloud = await pullAndroidWorkspace(auth.uid);
    mergeAndroidSnapshot(workspace, cloud);
    await saveWorkspace(workspace);
    await pushAndroidWorkspace(auth.uid, workspace, cloud);
    workspace.lastSyncAt = Date.now();
    await saveWorkspace(workspace);
    if (!quiet) toast("FocusFlow cloud sync complete across all devices.");
    if (!modalRoot.innerHTML) render();
    return true;
  } finally {
    syncInFlight = false;
    dot?.classList.remove("syncing");
  }
}

async function requestWebsitePermissions() {
  const granted = await chrome.permissions.request({ origins: ["http://*/*", "https://*/*"] });
  if (!granted) throw new Error("Chrome website access was not granted.");
  toast("Website access enabled.");
}

function startVoice(targetId) {
  const Speech = window.SpeechRecognition || window.webkitSpeechRecognition;
  if (!Speech) { toast("Speech recognition is unavailable here; please type your plan."); return; }
  if (speechRecognition) { speechRecognition.stop(); speechRecognition = null; }
  const input = document.getElementById(targetId);
  if (!input) return;
  speechRecognition = new Speech();
  speechRecognition.lang = "en-IN";
  speechRecognition.interimResults = true;
  speechRecognition.continuous = false;
  speechRecognition.onresult = event => { input.value = Array.from(event.results).map(x => x[0].transcript).join(" "); };
  speechRecognition.onerror = event => toast(`Voice input: ${event.error || "unavailable"}`);
  speechRecognition.onend = () => { speechRecognition = null; };
  speechRecognition.start();
  toast("Listening… speak your study tasks.");
}

async function addTaskFromForm(root = document) {
  const title = $("#newTaskTitle", root)?.value.trim();
  if (!title) throw new Error("Enter a task title.");
  const subjectId = $("#newTaskSubject", root)?.value || null;
  const chapter = $("#newTaskChapter", root)?.value || null;
  const minutesValue = $("#newTaskMinutes", root)?.value;
  const localId = workspace.nextTaskLocalId || 2000000000;
  workspace.nextTaskLocalId = localId + 1;
  const task = {
    id: makeId("task"),
    localId,
    title,
    subjectId,
    chapter: chapter || null,
    estimatedMinutes: minutesValue ? Math.max(1, Math.min(600, Number(minutesValue))) : null,
    status: "PENDING",
    origin: "MANUAL",
    scheduledDateKey: todayKey(workspace.settings.timezone),
    carryoverDismissed: false,
    completedAt: null,
    createdAt: Date.now(),
    subtasks: String($("#newTaskSubtasks", root)?.value || "")
      .split(/\n+/).map(v => v.trim()).filter(Boolean)
      .map(v => ({ id: makeId("subtask"), title: v, completed: false }))
  };
  workspace.tasks.unshift(task);
  await persist();
}

function openAddTask() {
  const subjectOptions = workspace.subjects.map(s => `<option value="${esc(s.id)}">${esc(s.name)}</option>`).join("");
  showModal("Create a task", `${modalInput("newTaskTitle", "Task title", "e.g. Solve 30 Physics PYQs")}<div class="field"><label class="field-label">Subject</label><select id="newTaskSubject" class="select"><option value="">None</option>${subjectOptions}</select></div><div class="field"><label class="field-label">Chapter</label><select id="newTaskChapter" class="select"><option value="">Any chapter</option></select></div>${modalInput("newTaskMinutes", "Estimated minutes (optional)", "Leave blank for untimed", "number")}<div class="field"><label class="field-label">Subtasks (one per line)</label><textarea id="newTaskSubtasks" class="textarea" placeholder="Read examples&#10;Solve practice set"></textarea></div>`,
    async root => { await addTaskFromForm(root); toast("Task added to today's list."); });
  const subjectSelect = $("#newTaskSubject", modalRoot);
  const chapterSelect = $("#newTaskChapter", modalRoot);
  subjectSelect.addEventListener("change", () => {
    const chapters = workspace.chapters[subjectSelect.value] || [];
    chapterSelect.innerHTML = `<option value="">Any chapter</option>${chapters.map(c => `<option>${esc(c)}</option>`).join("")}`;
  });
}

function openEditTask(task) {
  const subjectOptions = workspace.subjects.map(s => `<option value="${esc(s.id)}" ${task.subjectId === s.id ? "selected" : ""}>${esc(s.name)}</option>`).join("");
  const subtasks = (task.subtasks || []).map(item => typeof item === "string" ? item : item.title).join("\n");
  showModal("Edit study task", `${modalInput("editTaskTitle", "Task title", "", "text", task.title)}<div class="field"><label class="field-label">Subject</label><select id="editTaskSubject" class="select"><option value="">None</option>${subjectOptions}</select></div><div class="field"><label class="field-label">Chapter</label><select id="editTaskChapter" class="select"><option value="">Any chapter</option></select></div>${modalInput("editTaskMinutes", "Estimated minutes (optional)", "Leave blank for untimed", "number", task.estimatedMinutes ?? "")}<div class="field"><label class="field-label">Subtasks (one per line)</label><textarea id="editTaskSubtasks" class="textarea">${esc(subtasks)}</textarea></div>`, async root => {
    const title = $("#editTaskTitle", root).value.trim();
    if (!title) throw new Error("Enter a task title.");
    task.title = title;
    task.subjectId = $("#editTaskSubject", root).value || null;
    task.chapter = $("#editTaskChapter", root).value || null;
    const minutesValue = $("#editTaskMinutes", root).value;
    task.estimatedMinutes = minutesValue ? Math.max(1, Math.min(600, Number(minutesValue))) : null;
    const prevByTitle = new Map((task.subtasks || []).map(s => [String(typeof s === "string" ? s : s.title).toLowerCase(), Boolean(typeof s === "object" && s.completed)]));
    task.subtasks = $("#editTaskSubtasks", root).value.split(/\n+/).map(v => v.trim()).filter(Boolean)
      .map(v => ({ id: makeId("subtask"), title: v, completed: Boolean(prevByTitle.get(v.toLowerCase())) }));
    await persist();
  });
  const subjectSelect = $("#editTaskSubject", modalRoot);
  const chapterSelect = $("#editTaskChapter", modalRoot);
  const populate = () => {
    const chapters = workspace.chapters[subjectSelect.value] || [];
    chapterSelect.innerHTML = `<option value="">Any chapter</option>${chapters.map(c => `<option ${c === task.chapter ? "selected" : ""}>${esc(c)}</option>`).join("")}`;
  };
  populate();
  subjectSelect.addEventListener("change", populate);
}

async function startFocusForTask(task) {
  if (activeSession()) throw new Error("Finish the current session first.");
  if (task.estimatedMinutes && task.estimatedMinutes > 0) {
    await startNewSession({
      label: task.title,
      mode: "TIMED",
      minutes: task.estimatedMinutes,
      strictMode: workspace.settings.strictDefault,
      tasks: [{ id: makeId("stask"), sourceTaskId: task.id, title: task.title, subjectId: task.subjectId, chapter: task.chapter, estimatedMinutes: task.estimatedMinutes, completed: false }]
    });
    return;
  }
  showModal("Choose focus duration", `<p class="small muted">“${esc(task.title)}” does not have an estimated duration yet.</p>${modalInput("focusDurInput", "Focus duration (minutes)", "25", "number", "25")}<div class="field"><label class="field-label">Mode</label><select id="focusDurMode" class="select"><option value="TIMED">Timed block</option><option value="OPEN_ENDED">Open-ended</option></select></div>`, async root => {
    const mode = $("#focusDurMode", root).value;
    const mins = Math.max(1, Math.min(720, Number($("#focusDurInput", root).value || 25)));
    if (mode === "TIMED") task.estimatedMinutes = mins;
    await startNewSession({
      label: task.title,
      mode,
      minutes: mode === "TIMED" ? mins : null,
      strictMode: workspace.settings.strictDefault,
      tasks: [{ id: makeId("stask"), sourceTaskId: task.id, title: task.title, subjectId: task.subjectId, chapter: task.chapter, estimatedMinutes: mins, completed: false }]
    });
  }, "Start focus");
}

async function startNewSession(options = {}) {
  if (options.strictMode && options.mode === "OPEN_ENDED") { toast("Strict Focus needs a fixed timer. Turn Strict off or choose a timed session."); return; }
  if (activeSession()) throw new Error("Finish the current session first.");
  const session = await startFocus(workspace, options);
  await chrome.alarms.clear("focusflow-session-deadline");
  if (session.plannedDurationMinutes != null) {
    await chrome.alarms.create("focusflow-session-deadline", { when: session.startedAt + session.plannedDurationMinutes * 60000 });
  }
  page = "focus";
  try { await requestWebsitePermissions(); } catch { toast("Enable website access in Shield tab for browser site blocking."); }
  await persist();
  render();
  chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
  toast("Focus session started.");
}

async function finishActiveSession() {
  const session = activeSession();
  if (!session) return;
  if (session.strictMode && !computeSession(session, Date.now()).isTimedFinished) { toast("Strict Focus cannot end early. The timer must complete first."); return; }
  const pending = workspace.sessionTasks.filter(t => t.sessionId === session.id && !t.completed).length;
  const strictText = session.strictMode ? "Strict Focus timer has completed. You can now save the session." : "Choose how to record this focus session.";
  showModal("End focus session?", `<p class="small muted">${esc(strictText)}</p><p class="small">${pending} session task(s) remain incomplete.</p><div class="field"><label class="field-label">Outcome</label><select id="sessionOutcome" class="select"><option value="COMPLETED">Completed</option><option value="ABANDONED">Abandoned early</option></select></div>`,
    async root => {

      const outcome = $("#sessionOutcome", root)?.value === "ABANDONED" ? "ABANDONED" : "COMPLETED";
      await finishSession(workspace, session, outcome);
      await chrome.alarms.clear("focusflow-session-deadline");
      await chrome.alarms.clear("focusflow-break-deadline");
      page = "history";
      await persist();
      await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
      if (workspace.settings.autoSummaryEnabled) {
        try {
          const res = await generateSessionSummaryWithMeta(session, workspace.sessionTasks.filter(t => t.sessionId === session.id), activeProvider());
          session.summary = res.text;
          session.summaryProvider = res.providerUsed;
          await persist();
        } catch { /* ignore summary errors */ }
      }
      toast(outcome === "COMPLETED" ? "Session completed & saved." : "Session saved as abandoned.");
    }, "End session");
}

async function autoCompleteExpiredSession() {
  const session = activeSession();
  if (!session || session.pausedAt) return;
  const time = computeSession(session);
  if (session.breakEndsAt && !time.isOnBreak) {
    await endBreak(workspace, session);
    await persist();
    render();
    return;
  }
  if (!time.isTimedFinished) return;
  await finishSession(workspace, session, "COMPLETED");
  if (workspace.settings.autoSummaryEnabled) {
    try {
      const res = await generateSessionSummaryWithMeta(session, workspace.sessionTasks.filter(t => t.sessionId === session.id), activeProvider());
      session.summary = res.text;
      session.summaryProvider = res.providerUsed;
    } catch { /* ignore */ }
  }
  await persist();
  toast("Focus session complete!");
  render();
}

function tickLiveTimers() {
  const session = activeSession();
  if (!session || authGate.classList.contains("hidden") === false || modalRoot.innerHTML) return;
  const time = computeSession(session);
  if (time.isTimedFinished) {
    void autoCompleteExpiredSession();
    return;
  }
  const valueEl = $("[data-timer-value]", main);
  const labelEl = $("[data-timer-label]", main);
  const progressEl = $("[data-timer-progress]", main);
  if (!valueEl) return;
  const display = time.isOnBreak
    ? formatClock(time.breakRemainingMs)
    : time.remainingMs == null ? formatClock(time.focusElapsedMs) : formatClock(time.remainingMs);
  valueEl.textContent = display;
  if (labelEl) {
    labelEl.textContent = time.isOnBreak ? "BREAK TIME REMAINING" : session.mode === "OPEN_ENDED" ? "FOCUS TIME ELAPSED" : "TIME REMAINING";
  }
  if (progressEl && time.plannedMs) {
    progressEl.style.width = `${Math.min(100, Math.round((time.focusElapsedMs / time.plannedMs) * 100))}%`;
  }
}

async function planCalendar() {
  const raw = $("#calendarPlan")?.value.trim();
  if (!raw) throw new Error("Describe a goal or a day off first.");
  const intent = parsePlanInstructions(raw, workspace.settings.timezone);
  if (intent.rescheduleTomorrow && !intent.workload) {
    const today = todayKey(workspace.settings.timezone);
    const tomorrow = addDaysKey(today, 1);
    const tomorrowStart = dateAtTime(tomorrow, 21, 15).getTime();
    let moved = 0;
    for (const ev of workspace.calendarEvents) {
      if (dateKey(new Date(ev.startDateTime)) === today && ev.eventType === "STUDY") {
        ev.startDateTime = tomorrowStart + moved * 50 * 60000;
        ev.endDateTime = ev.startDateTime + (ev.durationMinutes || 45) * 60000;
        ev.status = "RESCHEDULED";
        moved++;
      }
    }
    await persist();
    render();
    toast(`Moved ${moved} today study block(s) to tomorrow.`);
    return;
  }
  if (intent.offDays.length) {
    for (const key of intent.offDays) {
      const removed = workspace.calendarEvents.filter(e => dateKey(new Date(e.startDateTime)) === key && (e.eventType === "SCHOOL_CLASS" || e.eventType === "PW_CLASS" || e.eventType === "STUDY"));
      for (const item of removed) {
        if (auth?.uid && item.localId) void deleteDocument(`users/${auth.uid}/calendarEvents/event_${item.localId}`).catch(() => {});
      }
      workspace.calendarEvents = workspace.calendarEvents.filter(e => dateKey(new Date(e.startDateTime)) !== key);
      const localId = workspace.nextEventLocalId || 2000000000;
      workspace.nextEventLocalId = localId + 1;
      const start = dateAtTime(key, 0, 0).getTime();
      workspace.calendarEvents.push({ id: makeId("event"), localId, title: "Personal day off", description: raw, eventType: "HOLIDAY", startDateTime: start, endDateTime: start + 86400000, durationMinutes: 1440, status: "PENDING" });
    }
  }
  if (intent.workload) {
    const start = todayKey(workspace.settings.timezone);
    const goal = {
      id: makeId("goal"), localId: workspace.nextGoalLocalId || 2000000000,
      title: `${intent.workload.totalTarget} ${intent.workload.unit}`,
      totalTarget: intent.workload.totalTarget, completedTarget: 0, unit: intent.workload.unit,
      startDate: Date.now(), endDate: Date.now() + intent.workload.days * 86400000,
      dailyTarget: Math.ceil(intent.workload.totalTarget / intent.workload.days),
      estimatedTotalMinutes: intent.workload.totalTarget * 2, status: "ACTIVE"
    };
    workspace.nextGoalLocalId = goal.localId + 1;
    workspace.studyGoals.push(goal);
    const plan = distributeGoal(goal, start, intent.offDays, workspace.calendarEvents);
    for (const event of plan.slice(0, intent.workload.days)) {
      event.localId = workspace.nextEventLocalId || 2000000000;
      workspace.nextEventLocalId = event.localId + 1;
      workspace.calendarEvents.push(event);
    }
  }
  await persist();
  render();
  toast("Calendar plan saved across your devices.");
}

async function extractQuickPlan(startImmediately = false) {
  const raw = $("#quickPlan")?.value.trim();
  if (!raw) throw new Error("Describe what you want to study.");
  const provider = activeProvider();
  let result;
  try { result = await extractStudyTasks(raw, workspace, provider, { daily: false }); }
  catch (error) { result = { tasks: parseStudyPlan(raw, workspace, { daily: false }), providerUsed: "Local parser (AI fallback)", warning: error.message }; }
  if (!result.tasks.length) throw new Error("I could not find a task in that plan.");
  const preview = $("#planPreview");
  if (preview) {
    preview.innerHTML = `<div class="divider"></div><p class="eyebrow">TASK PREVIEW · ${esc(result.providerUsed)}</p>${result.warning ? `<p class="tiny muted">${esc(result.warning)}</p>` : ""}<div class="list">${result.tasks.map(t => `<div class="list-item"><div class="grow"><strong>${esc(t.title)}</strong><small>${esc(t.subjectId ? workspace.subjects.find(s => s.id === t.subjectId)?.name : "No subject")}${t.chapter ? ` · ${esc(t.chapter)}` : ""} · ${t.estimatedMinutes ? `${t.estimatedMinutes}m` : "Untimed"}</small></div></div>`).join("")}</div>`;
  }
  if (startImmediately) {
    const total = result.tasks.reduce((sum, t) => sum + (t.estimatedMinutes || 0), 0);
    const tasks = result.tasks.map(t => ({ ...t, sourceTaskId: null }));
    await startNewSession({ label: result.tasks[0]?.title || "Smart plan session", mode: "TIMED", minutes: total || 25, strictMode: workspace.settings.strictDefault, tasks });
  }
}

async function extractTodayTodosFromBox() {
  const raw = $("#todayTodoInput")?.value.trim();
  if (!raw) throw new Error("Dictate or type what you want to do today.");
  const provider = activeProvider();
  let result;
  try { result = await extractStudyTasks(raw, workspace, provider, { daily: true }); }
  catch { result = { tasks: parseStudyPlan(raw, workspace, { daily: true }), providerUsed: "Local parser" }; }
  if (!result.tasks.length) throw new Error("No tasks could be extracted. Try separating items with commas or 'and'.");
  const today = todayKey(workspace.settings.timezone);
  for (const item of result.tasks) {
    const localId = workspace.nextTaskLocalId || 2000000000;
    workspace.nextTaskLocalId = localId + 1;
    workspace.tasks.unshift({
      ...item,
      localId,
      scheduledDateKey: today,
      carryoverDismissed: false,
      completedAt: null,
      createdAt: Date.now(),
      subtasks: item.subtasks || []
    });
  }
  $("#todayTodoInput").value = "";
  await persist();
  render();
  toast(`Added ${result.tasks.length} task(s) to Today (${result.providerUsed}).`);
}

function addCalendarEvent() {
  showModal("Add calendar event", `${modalInput("eventTitle", "Event title", "e.g. Chemistry revision")}${modalInput("eventStart", "Start time", "21:15", "time", "21:15")}${modalInput("eventDuration", "Duration (minutes)", "45", "number", "45")}<div class="field"><label class="field-label">Event type</label><select id="eventType" class="select"><option value="STUDY">Study</option><option value="REVISION">Revision</option><option value="OTHER">Other</option></select></div>`, async root => {
    const title = $("#eventTitle", root).value.trim();
    if (!title) throw new Error("Enter an event title.");
    const [hour, minute] = $("#eventStart", root).value.split(":").map(Number);
    const date = dateAtTime(selectedDate, Number.isFinite(hour) ? hour : 21, Number.isFinite(minute) ? minute : 15);
    const mins = Math.max(1, Math.min(1440, Number($("#eventDuration", root).value || 45)));
    const localId = workspace.nextEventLocalId || 2000000000;
    workspace.nextEventLocalId = localId + 1;
    workspace.calendarEvents.push({
      id: makeId("event"), localId, title, eventType: $("#eventType", root).value,
      startDateTime: date.getTime(), endDateTime: date.getTime() + mins * 60000,
      durationMinutes: mins, status: "PENDING", description: ""
    });
    await persist();
    toast("Calendar event added.");
  });
}

function editCalendarEvent(event) {
  const start = new Date(event.startDateTime);
  const time = new Intl.DateTimeFormat("en-GB", { timeZone: workspace.settings.timezone, hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(start);
  const types = ["STUDY", "PW_CLASS", "SCHOOL_CLASS", "HOLIDAY", "REVISION", "BREAK", "OTHER"];
  showModal("Edit calendar event", `${modalInput("editEventTitle", "Event title", "", "text", event.title)}${modalInput("editEventDate", "Date", "", "date", dateKey(start))}${modalInput("editEventStart", "Start time", "21:15", "time", time)}${modalInput("editEventDuration", "Duration (minutes)", "45", "number", String(event.durationMinutes || 45))}<div class="field"><label class="field-label">Event type</label><select id="editEventType" class="select">${types.map(t => `<option value="${t}" ${event.eventType === t ? "selected" : ""}>${t.replaceAll("_", " ")}</option>`).join("")}</select></div><div class="field"><label class="field-label">Description</label><textarea id="editEventDescription" class="textarea">${esc(event.description || "")}</textarea></div>`, async root => {
    const title = $("#editEventTitle", root).value.trim();
    const key = $("#editEventDate", root).value;
    if (!title || !/^\d{4}-\d{2}-\d{2}$/.test(key)) throw new Error("Enter a valid title and date.");
    const [hour, minute] = $("#editEventStart", root).value.split(":").map(Number);
    const duration = Math.max(1, Math.min(1440, Number($("#editEventDuration", root).value || 45)));
    const startAt = dateAtTime(key, Number.isFinite(hour) ? hour : 9, Number.isFinite(minute) ? minute : 0).getTime();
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

function openWidgetModal(widget = null) {
  const isNew = !widget;
  const w = widget || { title: "", kind: "TIMER", action: "START_SESSION", icon: "TIMER", accent: "INDIGO", size: "SMALL", mode: "TIMED", minutes: 25, strict: true, subjectId: "", progressRange: "DAYS", presetTasks: [] };
  const types = ["TIMER", "OPEN_ENDED", "SUBJECT", "PROGRESS", "SMART_PLAN", "CALENDAR", "QUOTE"];
  const accents = ["INDIGO", "TEAL", "AMBER", "ROSE", "GREEN", "SLATE"];
  const presetText = (w.presetTasks || []).map(pt => `${pt.title} | ${pt.estimatedMinutes || 25}`).join("\n");
  showModal(isNew ? "Add dashboard widget" : "Edit widget", `
    ${modalInput("wTitle", "Title", "e.g. Organic Chemistry 45", "text", w.title)}
    <div class="grid-2">
      <div class="field"><label class="field-label">Type</label><select id="wType" class="select">${types.map(t => `<option value="${t}" ${w.kind === t ? "selected" : ""}>${t.replaceAll("_", " ")}</option>`).join("")}</select></div>
      <div class="field"><label class="field-label">Accent</label><select id="wAccent" class="select">${accents.map(a => `<option value="${a}" ${w.accent === a ? "selected" : ""}>${a}</option>`).join("")}</select></div>
      <div class="field"><label class="field-label">Size</label><select id="wSize" class="select"><option value="SMALL" ${w.size !== "LARGE" ? "selected" : ""}>Compact</option><option value="LARGE" ${w.size === "LARGE" ? "selected" : ""}>Wide card</option></select></div>
      <div class="field"><label class="field-label">Mode</label><select id="wMode" class="select"><option value="TIMED" ${w.mode !== "OPEN_ENDED" ? "selected" : ""}>Timed</option><option value="OPEN_ENDED" ${w.mode === "OPEN_ENDED" ? "selected" : ""}>Open-ended</option></select></div>
    </div>
    <div class="grid-2">
      ${modalInput("wMinutes", "Duration (min)", "25", "number", w.minutes ?? 25)}
      <div class="field"><label class="field-label">Subject</label><select id="wSubject" class="select"><option value="">None</option>${workspace.subjects.map(s => `<option value="${esc(s.id)}" ${w.subjectId === s.id ? "selected" : ""}>${esc(s.name)}</option>`).join("")}</select></div>
    </div>
    <label class="row small" style="margin-bottom:10px"><input id="wStrict" class="check" type="checkbox" ${w.strict !== false ? "checked" : ""}> Strict shield mode</label>
    <div class="field"><label class="field-label">Preset session tasks (Title | minutes per line)</label><textarea id="wPresetTasks" class="textarea" placeholder="Revise GOC | 25&#10;Solve MS Chouhan | 30">${esc(presetText)}</textarea></div>
  `, async root => {
    const title = $("#wTitle", root).value.trim();
    if (!title) throw new Error("Enter a widget title.");
    const kind = $("#wType", root).value;
    const mode = kind === "OPEN_ENDED" ? "OPEN_ENDED" : $("#wMode", root).value;
    const presetTasks = $("#wPresetTasks", root).value.split(/\n+/).map(line => line.trim()).filter(Boolean).map(line => {
      const [tTitle, tMin] = line.split("|").map(x => x.trim());
      return { title: tTitle, estimatedMinutes: Math.max(1, Math.min(600, Number(tMin || 25))) };
    });
    const nextFields = {
      title,
      kind,
      action: kind === "PROGRESS" ? "OPEN_STATISTICS" : kind === "CALENDAR" ? "OPEN_CALENDAR" : kind === "SMART_PLAN" ? "OPEN_AI_SETUP" : "START_SESSION",
      accent: $("#wAccent", root).value,
      size: $("#wSize", root).value,
      mode,
      minutes: mode === "OPEN_ENDED" ? null : Math.max(1, Math.min(720, Number($("#wMinutes", root).value || 25))),
      subjectId: $("#wSubject", root).value || null,
      strict: Boolean($("#wStrict", root).checked),
      presetTasks
    };
    if (isNew) {
      const localId = workspace.nextWidgetLocalId || 2000000020;
      workspace.nextWidgetLocalId = localId + 1;
      workspace.widgets.push({ id: makeId("widget"), localId, icon: "TIMER", progressRange: "DAYS", sortOrder: workspace.widgets.length, enabled: true, ...nextFields });
    } else {
      Object.assign(w, nextFields);
    }
    await persist();
    toast(isNew ? "Widget created." : "Widget updated.");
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
  const options = Object.entries(defaults).map(([value, cfg]) => `<option value="${value}" ${selectedType === value ? "selected" : ""}>${esc(cfg.name)}</option>`).join("");
  const savedUrl = provider?.baseUrl || defaults[selectedType].url;
  const savedModel = provider?.model || defaults[selectedType].model;
  showModal("AI provider settings", `
    <p class="section-note">Keys remain in local Chrome storage and are never pushed to Firestore. Select a FreeLLMAPI routing preset or your own model ID.</p>
    <div class="field"><label class="field-label">Provider type</label><select id="providerType" class="select">${options}</select></div>
    ${modalInput("providerName", "Display name", "My AI", "text", provider?.name || defaults[selectedType].name)}
    ${modalInput("providerUrl", "Base URL", "https://.../v1", "url", savedUrl)}
    ${modalInput("providerModel", "Model / routing mode", "auto", "text", savedModel)}
    <div id="routingPresets" class="chip-row ${selectedType === "FREE_LLM_API" ? "" : "hidden"}" style="margin:-4px 0 10px">${FREE_LLM_API_ROUTING_MODES.map(m => `<button type="button" class="chip-btn" data-routing="${m}">${m}</button>`).join("")}</div>
    ${modalInput("providerKey", "API key (optional for FreeLLMAPI)", "Paste key", "password", provider?.apiKey || "")}
    <div class="row wrap"><button type="button" id="testProviderButton" class="btn ghost">Test connection</button><span id="providerTestResult" class="tiny muted"></span></div>`,
    async root => {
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
      if (!p.baseUrl) throw new Error("Enter a base URL.");
      if (["OPENAI", "OPENROUTER", "GEMINI"].includes(type) && !p.apiKey) throw new Error("Enter the API key required by this provider.");
      await requestProviderPermission(p.baseUrl);
      const idx = workspace.aiProviders.findIndex(item => item.id === p.id);
      if (idx >= 0) workspace.aiProviders[idx] = p; else workspace.aiProviders.push(p);
      workspace.activeProviderId = p.id;
      await persist({ sync: false });
      toast("AI provider saved.");
    }, "Save provider");

  $("#providerType", modalRoot).addEventListener("change", event => {
    const choice = defaults[event.target.value];
    $("#providerName", modalRoot).value = choice.name;
    $("#providerUrl", modalRoot).value = choice.url;
    $("#providerModel", modalRoot).value = choice.model;
    $("#routingPresets", modalRoot).classList.toggle("hidden", event.target.value !== "FREE_LLM_API");
  });
  $$("[data-routing]", modalRoot).forEach(btn => btn.addEventListener("click", () => { $("#providerModel", modalRoot).value = btn.dataset.routing; }));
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
      result.textContent = `Connected · ${models.slice(0, 4).join(", ")}`;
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
  let providerUsed = session.summaryProvider || "";
  try {
    if (!summary) {
      const res = await generateSessionSummaryWithMeta(session, tasks, activeProvider());
      summary = res.text;
      providerUsed = res.providerUsed;
    }
  } catch (error) { summary = `Summary unavailable: ${error.message}`; }
  showModal("Session reflection", `<div class="card soft"><p class="small">${esc(summary)}</p></div><p class="tiny muted">${tasks.filter(t => t.completed).length}/${tasks.length} tasks done · ${formatMinutes(Math.round(((session.endedAt || Date.now()) - session.startedAt - (session.breakMsCompleted || 0)) / 60000))} focus${providerUsed ? ` · via ${esc(providerUsed)}` : ""}</p>`,
    async () => { session.summary = summary; session.summaryProvider = providerUsed; await persist(); }, "Save reflection");
}

async function handleClick(action, el) {
  switch (action) {
    case "go-tasks": page = "tasks"; render(); break;
    case "go-widgets": page = "widgets"; render(); break;
    case "go-subjects": page = "subjects"; render(); break;
    case "go-history": page = "history"; render(); break;
    case "open-focus": page = "focus"; render(); break;
    case "start-25": await startNewSession({ label: "Focus 25", mode: "TIMED", minutes: 25, strictMode: workspace.settings.strictDefault }); break;
    case "start-open": await startNewSession({ label: "Open focus", mode: "OPEN_ENDED", strictMode: workspace.settings.strictDefault }); break;
    case "start-custom": {
      const label = $("#sessionLabel")?.value.trim() || "Custom session";
      const mode = $("#sessionMode")?.value || "TIMED";
      const minutes = Math.max(1, Number($("#sessionMinutes")?.value || 25));
      const strict = Boolean($("#sessionStrict")?.checked);
      const tasks = ($("#sessionTasksInput")?.value || "").split(/\n+/).map(s => s.trim()).filter(Boolean).map(title => ({ id: makeId("stask"), title, estimatedMinutes: 25, completed: false, subjectId: null, chapter: null }));
      await startNewSession({ label, mode, minutes, strictMode: strict, tasks });
      break;
    }
    case "edit-session-duration": {
      const s = activeSession();
      if (!s || s.mode !== "TIMED") break;
      showModal("Adjust duration", modalInput("adjustMins", "Planned duration (minutes)", "25", "number", String(s.plannedDurationMinutes || 25)), async root => {
        s.plannedDurationMinutes = Math.max(1, Math.min(720, Number($("#adjustMins", root).value || 25)));
        await persist();
        await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
      });
      break;
    }
    case "add-task": openAddTask(); break;
    case "edit-task": { const task = workspace.tasks.find(item => item.id === el.dataset.id); if (task) openEditTask(task); break; }
    case "quick-time": {
      const task = workspace.tasks.find(item => item.id === el.dataset.id);
      if (!task) break;
      showModal("Set task duration", modalInput("qTaskMins", "Minutes (leave blank for untimed)", "25", "number", task.estimatedMinutes ?? ""), async root => {
        const raw = $("#qTaskMins", root).value.trim();
        task.estimatedMinutes = raw ? Math.max(1, Math.min(600, Number(raw))) : null;
        await persist();
      });
      break;
    }
    case "focus-task": {
      const task = workspace.tasks.find(item => item.id === el.dataset.id);
      if (task) await startFocusForTask(task);
      break;
    }
    case "delete-task": {
      const task = workspace.tasks.find(item => item.id === el.dataset.id);
      if (task) showModal("Delete task?", `<p class="small muted">${esc(task.title)}</p>`, async () => {
        if (auth?.uid && task.localId) await deleteDocument(`users/${auth.uid}/studyTasks/task_${task.localId}`).catch(() => {});
        workspace.tasks = workspace.tasks.filter(item => item.id !== task.id);
        await persist();
      }, "Delete task", { danger: true });
      break;
    }
    case "add-session-task": {
      const session = activeSession(); if (!session) break;
      showModal("Add session task", modalInput("sessionTaskTitle", "Task title", "e.g. Review formula sheet"), async root => {
        const title = $("#sessionTaskTitle", root).value.trim();
        if (!title) throw new Error("Enter a task title.");
        workspace.sessionTasks.push({ id: makeId("sessiontask"), sessionId: session.id, title, estimatedMinutes: 25, completed: false, subjectId: null, chapter: null, createdAt: Date.now() });
        await persist();
      });
      break;
    }
    case "delete-session-task": {
      workspace.sessionTasks = workspace.sessionTasks.filter(t => t.id !== el.dataset.id);
      await persist();
      render();
      break;
    }
    case "toggle-task": {
      const t = workspace.tasks.find(x => x.id === el.dataset.id);
      if (t) { t.status = t.status === "DONE" ? "PENDING" : "DONE"; t.completedAt = t.status === "DONE" ? Date.now() : null; await persist(); render(); }
      break;
    }
    case "toggle-session-task": { const s = activeSession(); if (s) { await toggleTask(workspace, s.id, el.dataset.id); await persist(); render(); } break; }
    case "pause-session": {
      const s = activeSession(); if (!s) break;
      if (s.pausedAt) {
        const delta = Date.now() - s.pausedAt;
        s.startedAt += delta;
        if (s.breakStartedAt) s.breakStartedAt += delta;
        if (s.breakEndsAt) s.breakEndsAt += delta;
        s.pausedAt = null;
        toast("Focus resumed.");
      } else { s.pausedAt = Date.now(); toast("Focus paused."); }
      await persist();
      await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
      render();
      break;
    }
    case "start-short-break": case "start-long-break": {
      const s = activeSession(); if (!s) break;
      await startBreak(workspace, s, action.includes("long") ? "LONG" : "SHORT");
      await chrome.alarms.create("focusflow-break-deadline", { when: s.breakEndsAt });
      await chrome.alarms.clear("focusflow-session-deadline");
      await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
      await persist();
      render();
      toast("Break started.");
      break;
    }
    case "end-break": {
      const s = activeSession();
      if (s) {
        await endBreak(workspace, s);
        await chrome.alarms.clear("focusflow-break-deadline");
        await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
        await persist();
        render();
        toast("Focus resumed.");
      }
      break;
    }
    case "end-session": await finishActiveSession(); break;
    case "delete-session": {
      const s = workspace.sessions.find(x => x.id === el.dataset.id);
      if (!s) break;
      if (auth?.uid && s.localId) await deleteDocument(`users/${auth.uid}/focusSessions/session_${s.localId}`).catch(() => {});
      workspace.sessions = workspace.sessions.filter(x => x.id !== s.id);
      workspace.sessionTasks = workspace.sessionTasks.filter(t => t.sessionId !== s.id);
      await persist();
      render();
      break;
    }
    case "task-view": activeTaskView = el.dataset.view; render(); break;
    case "carry-task": { const t = workspace.tasks.find(x => x.id === el.dataset.id); if (t) { t.scheduledDateKey = todayKey(workspace.settings.timezone); t.carryoverDismissed = false; await persist(); render(); } break; }
    case "dismiss-carryover": { const t = workspace.tasks.find(x => x.id === el.dataset.id); if (t) { t.carryoverDismissed = true; await persist(); render(); } break; }
    case "voice": startVoice(el.dataset.target); break;
    case "extract-plan": await extractQuickPlan(false); break;
    case "quick-start": await extractQuickPlan(true); break;
    case "extract-today-todos": await extractTodayTodosFromBox(); break;
    case "select-date": {
      if (calendarDetailsOpen && selectedDate === el.dataset.date) calendarDetailsOpen = false;
      else { selectedDate = el.dataset.date; calendarDetailsOpen = true; }
      render();
      break;
    }
    case "collapse-calendar-day": calendarDetailsOpen = false; render(); break;
    case "toggle-off-day": {
      const key = el.dataset.date || selectedDate;
      const holidays = workspace.calendarEvents.filter(e => e.eventType === "HOLIDAY" && dateKey(new Date(e.startDateTime)) === key);
      if (holidays.length) {
        for (const h of holidays) {
          if (auth?.uid && h.localId) void deleteDocument(`users/${auth.uid}/calendarEvents/event_${h.localId}`).catch(() => {});
        }
        workspace.calendarEvents = workspace.calendarEvents.filter(e => !(e.eventType === "HOLIDAY" && dateKey(new Date(e.startDateTime)) === key));
        toast("Off day restored.");
      } else {
        const localId = workspace.nextEventLocalId || 2000000000;
        workspace.nextEventLocalId = localId + 1;
        const start = dateAtTime(key, 0, 0).getTime();
        workspace.calendarEvents.push({ id: makeId("event"), localId, title: "Personal day off", description: "Marked off in calendar", eventType: "HOLIDAY", startDateTime: start, endDateTime: start + 86400000, durationMinutes: 1440, status: "PENDING" });
        toast("Marked as Off Day.");
      }
      await persist();
      render();
      break;
    }
    case "month-prev": monthCursor.setUTCMonth(monthCursor.getUTCMonth() - 1); render(); break;
    case "month-next": monthCursor.setUTCMonth(monthCursor.getUTCMonth() + 1); render(); break;
    case "today-date": selectedDate = todayKey(workspace.settings.timezone); monthCursor = dateFromKey(selectedDate); calendarDetailsOpen = true; render(); break;
    case "add-event": addCalendarEvent(); break;
    case "edit-event": { const event = workspace.calendarEvents.find(item => item.id === el.dataset.id); if (event) editCalendarEvent(event); break; }
    case "reschedule-event": {
      const ev = workspace.calendarEvents.find(item => item.id === el.dataset.id);
      if (!ev) break;
      const nextKey = addDaysKey(dateKey(new Date(ev.startDateTime)), 1);
      const start = dateAtTime(nextKey, 21, 15).getTime();
      ev.startDateTime = start;
      ev.endDateTime = start + (ev.durationMinutes || 45) * 60000;
      ev.status = "RESCHEDULED";
      selectedDate = nextKey;
      monthCursor = dateFromKey(nextKey);
      await persist();
      render();
      toast("Moved +1 day.");
      break;
    }
    case "focus-event": {
      const ev = workspace.calendarEvents.find(item => item.id === el.dataset.id);
      if (ev) await startNewSession({ label: ev.title, mode: "TIMED", minutes: ev.durationMinutes || 45, strictMode: workspace.settings.strictDefault });
      break;
    }
    case "delete-event": {
      const event = workspace.calendarEvents.find(item => item.id === el.dataset.id);
      if (event?.localId && auth?.uid) await deleteDocument(`users/${auth.uid}/calendarEvents/event_${event.localId}`).catch(() => {});
      workspace.calendarEvents = workspace.calendarEvents.filter(e => e.id !== el.dataset.id);
      await persist();
      render();
      break;
    }
    case "plan-calendar": await planCalendar(); break;
    case "update-goal": {
      const g = workspace.studyGoals.find(x => x.id === el.dataset.id);
      if (g) showModal("Update goal progress", modalInput("goalCompleted", "Completed amount", "0", "number", String(g.completedTarget)), async root => {
        g.completedTarget = Math.min(g.totalTarget, Math.max(0, Number($("#goalCompleted", root).value || 0)));
        if (g.completedTarget >= g.totalTarget) g.status = "COMPLETED";
        await persist();
      });
      break;
    }
    case "delete-goal": {
      const g = workspace.studyGoals.find(x => x.id === el.dataset.id);
      if (!g) break;
      if (auth?.uid && g.localId) await deleteDocument(`users/${auth.uid}/studyGoals/goal_${g.localId}`).catch(() => {});
      workspace.studyGoals = workspace.studyGoals.filter(x => x.id !== g.id);
      await persist();
      render();
      break;
    }
    case "stats-range": statsRange = el.dataset.range || "daily"; render(); break;
    case "rate-chapter": {
      setChapterConfidenceValue(workspace, el.dataset.subject, el.dataset.chapter, Number(el.dataset.stars));
      await persist();
      render();
      break;
    }
    case "enable-site-access": await requestWebsitePermissions(); break;
    case "add-blocked-site": case "add-allowed-site": {
      const field = action === "add-blocked-site" ? "blockedDomain" : "allowedDomain";
      const domain = hostFromUrl(`https://${$("#" + field)?.value.trim() || ""}`) || $("#" + field)?.value.trim().toLowerCase().replace(/^www\./, "");
      if (!domain) throw new Error("Enter a valid domain.");
      const list = action === "add-blocked-site" ? workspace.blockedSites : workspace.allowedSites;
      if (!list.some(x => x.domain === domain)) list.push({ id: makeId("site"), domain, blockedDuringBreak: false });
      await persist();
      render();
      toast("Website rule saved.");
      break;
    }
    case "remove-site": {
      const listName = el.dataset.list;
      const site = workspace[listName]?.find(x => x.id === el.dataset.id);
      if (site && auth?.uid) {
        const ruleType = listName === "allowedSites" ? "ALLOWED" : "BLOCKED";
        await deleteDocument(`users/${auth.uid}/shieldRules/${shieldDocId(ruleType, site.domain)}`).catch(() => {});
      }
      workspace[listName] = workspace[listName].filter(x => x.id !== el.dataset.id);
      await persist();
      render();
      break;
    }
    case "toggle-break-site": { const site = workspace.blockedSites.find(x => x.id === el.dataset.id); if (site) { site.blockedDuringBreak = !site.blockedDuringBreak; await persist(); render(); } break; }
    case "manage-ai": manageAiProviders(); break;
    case "sync-now": {
      if (!auth) { renderAuth(); break; }
      try { await syncCloud(); } catch (e) { toast(e.message); }
      break;
    }
    case "connect-google": renderAuth(); break;
    case "sign-out": await signOut(); auth = null; render(); toast("Signed out. Local workspace kept intact."); break;
    case "export-backup": {
      const blob = new Blob([JSON.stringify(workspace, null, 2)], { type: "application/json" });
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a");
      a.href = url;
      a.download = `focusflow-backup-${todayKey()}.json`;
      a.click();
      URL.revokeObjectURL(url);
      toast("Backup exported.");
      break;
    }
    case "import-backup": $("#backupFile")?.click(); break;
    case "add-subject": showModal("Add subject", modalInput("subjectName", "Subject name", "e.g. Computer Science"), async root => {
      const name = $("#subjectName", root).value.trim();
      if (!name) throw new Error("Enter a subject name.");
      const localId = workspace.nextSubjectLocalId || 2000000020;
      workspace.nextSubjectLocalId = localId + 1;
      const id = makeId("subject");
      workspace.subjects.push({ id, localId, name, color: "#8b83ff", builtIn: false, sortOrder: workspace.subjects.length });
      workspace.chapters[id] = [];
      await persist();
    }); break;
    case "rename-subject": {
      const subj = workspace.subjects.find(s => s.id === el.dataset.id);
      if (!subj || subj.builtIn) break;
      showModal("Rename subject", modalInput("renameSubj", "Subject name", "", "text", subj.name), async root => {
        const next = $("#renameSubj", root).value.trim();
        if (!next) throw new Error("Enter a subject name.");
        subj.name = next;
        await persist();
      });
      break;
    }
    case "delete-subject": {
      const subj = workspace.subjects.find(s => s.id === el.dataset.id);
      if (!subj || subj.builtIn) break;
      showModal("Delete custom subject?", `<p class="small muted">${esc(subj.name)} and its chapters will be removed.</p>`, async () => {
        for (const ch of (workspace.chapters[subj.id] || [])) {
          const mKey = chapterStorageKey(subj.id, ch);
          const chId = workspace.chapterMeta?.[mKey]?.localId;
          if (auth?.uid && chId) await deleteDocument(`users/${auth.uid}/chapters/chap_${chId}`).catch(() => {});
          delete workspace.chapterMeta?.[mKey];
        }
        if (auth?.uid && subj.localId) await deleteDocument(`users/${auth.uid}/subjects/subj_${subj.localId}`).catch(() => {});
        delete workspace.chapters[subj.id];
        workspace.subjects = workspace.subjects.filter(s => s.id !== subj.id);
        await persist();
      }, "Delete subject", { danger: true });
      break;
    }
    case "add-chapter": {
      const id = el.dataset.id;
      showModal("Add chapter", modalInput("chapterName", "Chapter name", "e.g. Thermodynamics"), async root => {
        const name = $("#chapterName", root).value.trim();
        if (!name) throw new Error("Enter a chapter name.");
        workspace.chapters[id] ||= [];
        if (!workspace.chapters[id].includes(name)) {
          workspace.chapters[id].push(name);
          const localId = workspace.nextChapterLocalId || 2000000100;
          workspace.nextChapterLocalId = localId + 1;
          workspace.chapterMeta ||= {};
          workspace.chapterMeta[chapterStorageKey(id, name)] = { localId, sortOrder: workspace.chapters[id].length - 1 };
        }
        await persist();
      });
      break;
    }
    case "rename-chapter": {
      const sid = el.dataset.subject, oldName = el.dataset.chapter;
      showModal("Rename chapter", modalInput("renameChap", "Chapter name", "", "text", oldName), async root => {
        const next = $("#renameChap", root).value.trim();
        if (!next) throw new Error("Enter a chapter name.");
        workspace.chapters[sid] = (workspace.chapters[sid] || []).map(c => c === oldName ? next : c);
        const oldKey = chapterStorageKey(sid, oldName);
        const nextKey = chapterStorageKey(sid, next);
        if (workspace.chapterMeta?.[oldKey]) {
          workspace.chapterMeta[nextKey] = workspace.chapterMeta[oldKey];
          delete workspace.chapterMeta[oldKey];
        }
        if (workspace.chapterConfidence?.[oldKey] != null) {
          workspace.chapterConfidence[nextKey] = workspace.chapterConfidence[oldKey];
          delete workspace.chapterConfidence[oldKey];
        }
        await persist();
      });
      break;
    }
    case "remove-chapter": {
      const id = el.dataset.subject, ch = el.dataset.chapter;
      const mKey = chapterStorageKey(id, ch);
      const chId = workspace.chapterMeta?.[mKey]?.localId;
      if (auth?.uid && chId) await deleteDocument(`users/${auth.uid}/chapters/chap_${chId}`).catch(() => {});
      delete workspace.chapterMeta?.[mKey];
      workspace.chapters[id] = (workspace.chapters[id] || []).filter(x => x !== ch);
      await persist();
      render();
      break;
    }
    case "save-preset": {
      showModal("Save session preset", modalInput("presetName", "Preset name", "e.g. Physics practice"), async root => {
        const name = $("#presetName", root).value.trim();
        if (!name) throw new Error("Enter a preset name.");
        const localId = workspace.nextPresetLocalId || 2000000000;
        workspace.nextPresetLocalId = localId + 1;
        const mode = $("#sessionMode")?.value || "TIMED";
        const mins = mode === "OPEN_ENDED" ? null : Math.max(1, Number($("#sessionMinutes")?.value || 25));
        const strictMode = $("#sessionStrict") ? Boolean($("#sessionStrict").checked) : workspace.settings.strictDefault;
        const tasks = ($("#sessionTasksInput")?.value || "").split(/\n+/).map(s => s.trim()).filter(Boolean).map(title => ({ title, estimatedMinutes: 25 }));
        workspace.presets.push({ id: makeId("preset"), localId, name, mode, minutes: mins, strictMode, subjectIds: [], tasks });
        await persist();
      });
      break;
    }
    case "load-preset": {
      const p = workspace.presets.find(x => x.id === el.dataset.id);
      if (p) await startNewSession({ label: p.name, mode: p.mode, minutes: p.minutes, strictMode: p.strictMode, tasks: p.tasks || [] });
      break;
    }
    case "delete-preset": {
      const p = workspace.presets.find(x => x.id === el.dataset.id);
      if (!p) break;
      if (auth?.uid && p.localId) await deleteDocument(`users/${auth.uid}/presets/preset_${p.localId}`).catch(() => {});
      workspace.presets = workspace.presets.filter(x => x.id !== p.id);
      await persist();
      render();
      break;
    }
    case "add-widget": openWidgetModal(null); break;
    case "edit-widget": { const w = workspace.widgets.find(x => x.id === el.dataset.id); if (w) openWidgetModal(w); break; }
    case "move-widget": {
      const idx = workspace.widgets.findIndex(w => w.id === el.dataset.id);
      const swap = el.dataset.dir === "up" ? idx - 1 : idx + 1;
      if (idx < 0 || swap < 0 || swap >= workspace.widgets.length) break;
      [workspace.widgets[idx], workspace.widgets[swap]] = [workspace.widgets[swap], workspace.widgets[idx]];
      workspace.widgets.forEach((w, i) => { w.sortOrder = i; });
      await persist();
      render();
      break;
    }
    case "delete-widget": {
      const w = workspace.widgets.find(x => x.id === el.dataset.id);
      if (!w) break;
      if (auth?.uid && w.localId) await deleteDocument(`users/${auth.uid}/dashboardWidgets/widget_${w.localId}`).catch(() => {});
      workspace.widgets = workspace.widgets.filter(x => x.id !== w.id);
      await persist();
      render();
      break;
    }
    case "reset-widgets": {
      if (auth?.uid) {
        for (const w of workspace.widgets) {
          if (w.localId) await deleteDocument(`users/${auth.uid}/dashboardWidgets/widget_${w.localId}`).catch(() => {});
        }
      }
      workspace.widgets = structuredClone(DEFAULT_WIDGETS);
      await persist();
      render();
      toast("Widgets reset to defaults.");
      break;
    }
    case "run-widget": {
      const w = workspace.widgets.find(x => x.id === el.dataset.id);
      if (!w) break;
      if (w.kind === "PROGRESS" || w.action === "OPEN_STATISTICS") { page = "stats"; render(); }
      else if (w.kind === "CALENDAR" || w.action === "OPEN_CALENDAR") { page = "calendar"; render(); }
      else if (w.kind === "SMART_PLAN" || w.action === "OPEN_AI_SETUP") { page = "home"; render(); $("#quickPlan")?.focus(); }
      else {
        const tasks = (w.presetTasks || []).map(pt => ({ id: makeId("stask"), title: pt.title, estimatedMinutes: pt.estimatedMinutes || 25, subjectId: w.subjectId || null, chapter: null, completed: false }));
        await startNewSession({ label: w.title, mode: w.mode || "TIMED", minutes: w.minutes || 25, strictMode: w.strict !== false, tasks });
      }
      break;
    }
    case "session-summary": await sessionSummary(el.dataset.id); break;
    case "dismiss-modal": modalRoot.innerHTML = ""; break;
    default: break;
  }
}

main.addEventListener("click", async event => {
  const actionEl = event.target.closest("[data-action]");
  if (!actionEl || actionEl.matches("input[type=checkbox]")) return;
  try { await handleClick(actionEl.dataset.action, actionEl); }
  catch (error) { toast(error.message || "Something went wrong."); }
});

workspaceShell.addEventListener("click", event => {
  const pageButton = event.target.closest("[data-page]");
  if (pageButton) { page = pageButton.dataset.page; render(); }
});

modalRoot.addEventListener("click", event => {
  if (event.target.closest("[data-action='dismiss-modal']") || event.target.matches(".modal-backdrop")) modalRoot.innerHTML = "";
});

main.addEventListener("change", async event => {
  const target = event.target;
  if (target.matches("[data-action='toggle-task']")) {
    const task = workspace.tasks.find(t => t.id === target.dataset.id);
    if (task) { task.status = target.checked ? "DONE" : "PENDING"; task.completedAt = target.checked ? Date.now() : null; await persist(); render(); }
  }
  if (target.matches("[data-action='toggle-session-task']")) {
    const s = activeSession();
    if (s) { await toggleTask(workspace, s.id, target.dataset.id); await persist(); render(); }
  }
  if (target.matches("[data-action='toggle-subtask']")) {
    const task = workspace.tasks.find(item => item.id === target.dataset.id);
    const sub = task?.subtasks?.find(item => (typeof item === "string" ? item : item.id) === target.dataset.subtaskId);
    if (sub && typeof sub === "object") { sub.completed = target.checked; await persist(); render(); }
  }
  if (target.matches("[data-setting]")) {
    workspace.settings[target.dataset.setting] = target.type === "checkbox" ? target.checked : target.value;
    if (target.dataset.setting === "shortsDailyLimitEnabled") workspace.settings.digitalLimitsConfigUpdatedAt = Date.now();
    await persist();
    render();
  }
  if (target.matches("[data-action='toggle-widget']")) {
    const w = workspace.widgets.find(x => x.id === target.dataset.id);
    if (w) { w.enabled = target.checked; await persist(); render(); }
  }
  if (target.id === "shortsMode") { workspace.settings.blockYoutubeShorts = target.value; await persist(); render(); }
  if (target.id === "shortsDailyLimit") { workspace.settings.shortsDailyLimit = Math.max(1, Math.min(500, Number(target.value || 20))); workspace.settings.digitalLimitsConfigUpdatedAt = Date.now(); await persist(); render(); }
  if (target.id === "themeSelect") { workspace.settings.theme = target.value; await persist(); render(); }
  if (target.id === "activeAiProvider") { workspace.activeProviderId = target.value || "LOCAL"; await persist({ sync: false }); render(); }
  if (target.id === "backupFile" && target.files?.[0]) {
    try {
      const parsed = JSON.parse(await target.files[0].text());
      if (!parsed.schemaVersion || !Array.isArray(parsed.tasks) || !Array.isArray(parsed.subjects)) throw new Error("Not a valid FocusFlow backup.");
      workspace = parsed;
      await persist();
      render();
      toast("Backup restored.");
    } catch (error) { toast(error.message); }
    finally { target.value = ""; }
  }
});

app.addEventListener("click", async event => {
  const actionEl = event.target.closest("[data-action]");
  if (actionEl?.dataset.action === "save-app-limit-groups") {
    try {
      const parsed = JSON.parse($("#appLimitGroupsJson").value || "[]");
      if (!Array.isArray(parsed) || parsed.length > 30) throw new Error("Enter a JSON array of up to 30 groups.");
      const previousGroups = [...(workspace.settings.appLimitGroups || [])];
      const nextGroups = parsed.map((g, i) => {
        const id = String(g.id || makeId("webgroup")).slice(0, 80);
        const previous = previousGroups.find(item => item.id === id);
        return {
          id,
          name: String(g.name || `Website group ${i + 1}`).slice(0, 60),
          dailyLimitMinutes: Math.max(1, Math.min(1440, Number(g.dailyLimitMinutes || 60))),
          packages: Array.isArray(previous?.packages) ? previous.packages : [],
          hosts: Array.isArray(g.hosts) ? [...new Set(g.hosts.map(h => String(h).trim().toLowerCase().replace(/^https?:\/\//, "").split("/")[0]).filter(Boolean))].slice(0, 100) : []
        };
      });

      // An exhausted group is immutable until the India-local midnight reset.
      // This prevents raising a daily cap, deleting a group, or moving its sites
      // into a fresh group to obtain another allowance.
      const day = todayKey(workspace.settings.timezone || "Asia/Kolkata");
      const localUsage = workspace.settings.appLimitUsageByDay?.[day] || {};
      const otherUsage = workspace.settings.cloudOtherAppLimitUsageByDay?.[day] || {};
      const lockedGroups = previousGroups.filter(group => {
        const limit = Math.max(1, Number(group.dailyLimitMinutes || 60));
        const used = Math.max(0, Number(localUsage[group.id] || 0)) + Math.max(0, Number(otherUsage[group.id] || 0));
        return used >= limit;
      });
      for (const locked of lockedGroups) {
        const proposed = nextGroups.find(group => group.id === locked.id);
        const normalize = values => [...new Set((values || []).map(value => String(value).trim().toLowerCase()))].sort();
        const unchanged = proposed &&
          proposed.name === locked.name &&
          proposed.dailyLimitMinutes === Math.max(1, Number(locked.dailyLimitMinutes || 60)) &&
          JSON.stringify(normalize(proposed.hosts)) === JSON.stringify(normalize(locked.hosts)) &&
          JSON.stringify(normalize(proposed.packages)) === JSON.stringify(normalize(locked.packages));
        if (!unchanged) throw new Error(`“${locked.name || "This app group"}” has used its daily allowance and is locked until midnight (IST).`);
        const lockedHosts = new Set(normalize(locked.hosts));
        const movedHost = nextGroups.find(group => group.id !== locked.id && normalize(group.hosts).some(host => lockedHosts.has(host)));
        if (movedHost) throw new Error(`Sites in “${locked.name}” cannot be moved to another group until midnight (IST).`);
      }

      workspace.settings.appLimitGroups = nextGroups;
      workspace.settings.digitalLimitsConfigUpdatedAt = Date.now();
      await persist();
      render();
      toast("Website group limits saved and synced.");
    } catch (error) { toast(error.message || "Invalid group JSON."); }
    return;
  }

  if (actionEl?.dataset.action === "save-breaks") {
    workspace.settings.defaultShortTasks = Math.max(1, Number($("#shortTasks").value || 1));
    workspace.settings.defaultShortMinutes = Math.max(1, Number($("#shortMinutes").value || 5));
    workspace.settings.defaultLongTasks = Math.max(1, Number($("#longTasks").value || 3));
    workspace.settings.defaultLongMinutes = Math.max(1, Number($("#longMinutes").value || 15));
    await persist();
    toast("Break rules saved across devices.");
  }
});

$("#profileBtn").addEventListener("click", () => {
  if (auth) { page = "settings"; render(); }
  else renderAuth();
});

chrome.storage.onChanged.addListener((changes, area) => {
  if (area === "local" && changes[STORE_KEY] && page !== "settings" && !modalRoot.innerHTML) {
    void loadWorkspace().then(next => { workspace = next; tickLiveTimers(); });
  }
});

async function init() {
  workspace = await loadWorkspace();
  auth = await getAuthState();
  if (!auth) {
    renderAuth();
    await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
    return;
  }
  try {
    workspaceShell.classList.remove("hidden");
    await syncCloud({ quiet: true });
  } catch (error) {
    toast(`Cloud sync note: ${error.message}`);
  }
  render();
  await chrome.runtime.sendMessage({ type: "REFRESH_ALARMS" }).catch(() => {});
}

setInterval(tickLiveTimers, 1000);
setInterval(() => {
  if (auth?.uid && !syncInFlight && !modalRoot.innerHTML && authGate.classList.contains("hidden")) {
    void syncCloud({ quiet: true }).catch(() => {});
  }
}, 30000);
void init();
