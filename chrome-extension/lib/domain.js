import { makeId, todayKey } from "./store.js";

const SUBJECT_KEYWORDS = {
  math: ["math", "maths", "mathematics", "algebra", "calculus", "geometry", "trigonometry", "quadratic", "probability", "binomial", "permutation", "sequence", "limit"],
  physics: ["physics", "kinematics", "gravitation", "optics", "mechanics", "rotational", "waves", "oscillation", "fluid", "motion", "newton", "energy"],
  chemistry: ["chemistry", "chem", "organic", "inorganic", "equilibrium", "redox", "hydrocarbon", "mole", "atom", "periodic", "bonding", "enthalpy"],
  biology: ["biology", "bio", "cell", "genetics", "anatomy", "botany", "zoology", "photosynthesis", "respiration", "enzyme"]
};

export function parseStudyPlan(raw, workspace, { daily = false } = {}) {
  const text = String(raw || "").trim();
  if (!text) return [];
  const chunks = text
    .replace(/\bthen\b/gi, ";")
    .replace(/\n+/g, ";")
    .replace(/;+/g, ";")
    .split(/;|\.(?=\s+[A-Z0-9])|\band\s+(?=(?:also|then|revise|review|solve|complete|finish|read|practice|study|call|email|write|prepare)\b)/i)
    .map(s => s.trim().replace(/^[,\s]+|[,\s]+$/g, ""))
    .filter(s => s.length >= 2);

  const seen = new Set();
  return chunks.flatMap(chunk => {
    const clean = chunk.replace(/^(?:i need to|i want to|need to|want to|also|then|and)\s+/i, "").trim();
    if (!clean) return [];
    const normalized = clean.toLowerCase();
    const subject = workspace.subjects.find(s => {
      const words = SUBJECT_KEYWORDS[s.id] || [s.name.toLowerCase()];
      return words.some(k => normalized.includes(k));
    });
    const chapterList = subject ? (workspace.chapters[subject.id] || []) : Object.values(workspace.chapters).flat();
    const chapter = chapterList.find(name => normalized.includes(name.toLowerCase())) || null;
    const explicitHours = [...clean.matchAll(/(\d+(?:\.\d+)?)\s*(?:hours?|hrs?|hr)\b/gi)].reduce((sum, m) => sum + Number(m[1]) * 60, 0);
    const explicitMins = [...clean.matchAll(/(\d+)\s*(?:minutes?|mins?|min)\b/gi)].reduce((sum, m) => sum + Number(m[1]), 0);
    const workload = clean.match(/(\d+)\s*(?:questions?|qs?|problems?|mcqs?|numericals?|sums?|exercises?|pyqs?|pages?|pgs?)\b/i);
    const minutes = explicitHours + explicitMins || (workload ? Math.max(10, Math.round(Number(workload[1]) * (/pages?/i.test(workload[0]) ? 3 : 2))) : null);
    const key = `${chapter || ""}:${normalized}`;
    if (seen.has(key)) return [];
    seen.add(key);
    const subtasks = minutes && minutes >= 45
      ? [{ id: makeId("sub"), title: `Work through: ${clean}` }, { id: makeId("sub"), title: "Review and check completed work" }]
      : [];
    return [{
      id: makeId(daily ? "todo" : "task"),
      title: clean.charAt(0).toUpperCase() + clean.slice(1),
      estimatedMinutes: daily ? (minutes || null) : (minutes || 25),
      subjectId: subject?.id || null,
      chapter,
      subtasks,
      status: "PENDING",
      origin: "AI_TEXT",
      createdAt: Date.now(),
      scheduledDateKey: todayKey(workspace.settings.timezone)
    }];
  });
}

export function computeSession(session, now = Date.now()) {
  const ref = session.status === "ACTIVE" ? (session.pausedAt || now) : (session.endedAt || now);
  const breakStart = session.breakStartedAt;
  const breakEnd = session.breakEndsAt;
  const currentBreak = breakStart && breakEnd ? Math.max(0, Math.min(ref, breakEnd) - breakStart) : 0;
  const breakElapsedMs = (session.breakMsCompleted || 0) + currentBreak;
  const isOnBreak = Boolean(breakStart && breakEnd && ref < breakEnd);
  const breakRemainingMs = isOnBreak ? Math.max(0, breakEnd - ref) : 0;
  const focusElapsedMs = Math.max(0, ref - session.startedAt - breakElapsedMs);
  const plannedMs = session.plannedDurationMinutes == null ? null : session.plannedDurationMinutes * 60000;
  return {
    focusElapsedMs,
    breakElapsedMs,
    plannedMs,
    remainingMs: plannedMs == null ? null : Math.max(0, plannedMs - focusElapsedMs),
    isOnBreak: Boolean(isOnBreak),
    breakRemainingMs,
    isTimedFinished: session.status === "ACTIVE" && plannedMs != null && focusElapsedMs >= plannedMs
  };
}

export function computeEarnedBreaks(completedTasks, shortUsed, longUsed, settings) {
  if (!settings.earnedBreaksEnabled) return { shortEarned: 0, longEarned: 0, shortAvailable: 0, longAvailable: 0 };
  let shortEarned = 0, longEarned = 0;
  const shortEvery = Math.max(0, Number(settings.defaultShortTasks || 1));
  const longEvery = Math.max(0, Number(settings.defaultLongTasks || 3));
  for (let i = 1; i <= Math.max(0, completedTasks); i++) {
    if (longEvery > 0 && i % longEvery === 0) longEarned++;
    else if (shortEvery > 0 && i % shortEvery === 0) shortEarned++;
  }
  return {
    shortEarned,
    longEarned,
    shortAvailable: Math.max(0, shortEarned - shortUsed),
    longAvailable: Math.max(0, longEarned - longUsed)
  };
}

export function formatClock(ms) {
  const seconds = Math.max(0, Math.floor(ms / 1000));
  const hours = Math.floor(seconds / 3600);
  const minutes = Math.floor((seconds % 3600) / 60);
  const rest = seconds % 60;
  return hours ? `${hours}:${String(minutes).padStart(2,"0")}:${String(rest).padStart(2,"0")}` : `${String(minutes).padStart(2,"0")}:${String(rest).padStart(2,"0")}`;
}

export function formatMinutes(total) {
  const value = Math.max(0, Math.floor(total || 0));
  const h = Math.floor(value / 60), m = value % 60;
  return h ? (m ? `${h}h ${m}m` : `${h}h`) : `${m}m`;
}

export function getSessionTasks(workspace, sessionId) {
  return workspace.sessionTasks.filter(task => task.sessionId === sessionId);
}

export function computeStats(workspace, now = new Date()) {
  const completed = workspace.sessions.filter(s => s.status === "COMPLETED");
  const focusByDay = new Map();
  let totalMs = 0;
  for (const session of completed) {
    const time = computeSession(session, now.getTime());
    totalMs += time.focusElapsedMs;
    const key = todayKey(workspace.settings.timezone, new Date(session.startedAt));
    focusByDay.set(key, (focusByDay.get(key) || 0) + time.focusElapsedMs);
  }
  const today = todayKey(workspace.settings.timezone, now);
  const todayMs = focusByDay.get(today) || 0;
  let streakDays = 0;
  const [year, month, day] = today.split("-").map(Number);
  const cursor = new Date(Date.UTC(year, month - 1, day, 6, 30)); // noon IST
  while (true) {
    const key = todayKey(workspace.settings.timezone, cursor);
    if ((focusByDay.get(key) || 0) < 60 * 60000) break;
    streakDays++;
    cursor.setUTCDate(cursor.getUTCDate() - 1);
  }
  const dailyMinutes = [...focusByDay.entries()].sort(([a],[b]) => a.localeCompare(b));
  return {
    totalFocusMinutes: Math.round(totalMs / 60000),
    todayFocusMinutes: Math.round(todayMs / 60000),
    totalSessions: completed.length,
    completedTasks: workspace.tasks.filter(t => t.status === "DONE").length,
    pendingTasks: workspace.tasks.filter(t => t.status !== "DONE").length,
    streakDays,
    dailyMinutes
  };
}
