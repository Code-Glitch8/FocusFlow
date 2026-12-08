export const STORE_KEY = "focusflowWorkspaceV1";
export const AUTH_KEY = "focusflowAuthV1";

export const DEFAULT_SUBJECTS = [
  { id: "math", name: "Mathematics", color: "#8b83ff", builtIn: true },
  { id: "physics", name: "Physics", color: "#38bdf8", builtIn: true },
  { id: "chemistry", name: "Chemistry", color: "#4ade80", builtIn: true },
  { id: "biology", name: "Biology", color: "#fbbf24", builtIn: true },
  { id: "other", name: "Other", color: "#f472b6", builtIn: true }
];

export const DEFAULT_CHAPTERS = {
  math: ["Sets", "Relations and Functions", "Trigonometric Functions", "Complex Numbers and Quadratic Equations", "Linear Inequalities", "Permutations and Combinations", "Binomial Theorem", "Sequences and Series", "Straight Lines", "Conic Sections", "Introduction to Three Dimensional Geometry", "Limits and Derivatives", "Statistics", "Probability"],
  physics: ["Units and Measurements", "Motion in a Straight Line", "Motion in a Plane", "Laws of Motion", "Work, Energy and Power", "System of Particles and Rotational Motion", "Gravitation", "Mechanical Properties of Solids", "Mechanical Properties of Fluids", "Thermal Properties of Matter", "Thermodynamics", "Kinetic Theory", "Oscillations", "Waves"],
  chemistry: ["Some Basic Concepts of Chemistry", "Structure of Atom", "Classification of Elements and Periodicity in Properties", "Chemical Bonding and Molecular Structure", "Thermodynamics", "Equilibrium", "Redox Reactions", "Organic Chemistry: Some Basic Principles and Techniques", "Hydrocarbons"]
};

export const DEFAULT_WORKSPACE = {
  schemaVersion: 1,
  // Android sync uses positive 64-bit local IDs. Start this browser client in a
  // separate range so it will not collide with ordinary Room auto-increment IDs.
  nextTaskLocalId: 2000000000,
  nextSessionLocalId: 2000000000,
  nextEventLocalId: 2000000000,
  nextGoalLocalId: 2000000000,
  settings: {
    theme: "dark",
    strictDefault: true,
    skipYoutubeHomeFeed: false,
    blockYoutubeShorts: "DURING_SESSIONS",
    blockYoutubeSite: false,
    blockYoutubeSiteDuringBreaks: false,
    blockSitesDuringBreaks: false,
    blockAllExceptAllowed: false,
    voiceOfflineOnly: false,
    autoSummaryEnabled: true,
    defaultShortTasks: 1,
    defaultShortMinutes: 5,
    defaultLongTasks: 3,
    defaultLongMinutes: 15,
    earnedBreaksEnabled: true,
    timezone: "Asia/Kolkata"
  },
  subjects: DEFAULT_SUBJECTS,
  chapters: DEFAULT_CHAPTERS,
  tasks: [],
  sessions: [],
  sessionTasks: [],
  calendarEvents: [],
  studyGoals: [],
  presets: [],
  blockedSites: [],
  allowedSites: [],
  customSites: [],
  widgets: [
    { id: "w-focus25", title: "Focus 25", kind: "TIMER", mode: "TIMED", minutes: 25, strict: true, enabled: true },
    { id: "w-open", title: "Open focus", kind: "OPEN_ENDED", mode: "OPEN_ENDED", strict: true, enabled: true },
    { id: "w-math", title: "Mathematics", kind: "SUBJECT", subjectId: "math", minutes: 60, strict: true, enabled: true },
    { id: "w-physics", title: "Physics", kind: "SUBJECT", subjectId: "physics", minutes: 60, strict: true, enabled: true },
    { id: "w-progress", title: "Study progress", kind: "PROGRESS", enabled: true },
    { id: "w-plan", title: "Smart Plan Studio", kind: "SMART_PLAN", enabled: true },
    { id: "w-calendar", title: "Study Calendar", kind: "CALENDAR", enabled: true }
  ],
  activeSessionId: null,
  aiProviders: [],
  lastSyncAt: null
};

export async function loadWorkspace() {
  const values = await chrome.storage.local.get(STORE_KEY);
  const saved = values[STORE_KEY];
  if (!saved) {
    const fresh = structuredClone(DEFAULT_WORKSPACE);
    await saveWorkspace(fresh);
    return fresh;
  }
  return mergeDefaults(structuredClone(DEFAULT_WORKSPACE), saved);
}

function mergeDefaults(base, saved) {
  for (const [key, value] of Object.entries(saved || {})) {
    if (value && typeof value === "object" && !Array.isArray(value) && base[key] && typeof base[key] === "object" && !Array.isArray(base[key])) {
      base[key] = mergeDefaults(base[key], value);
    } else {
      base[key] = value;
    }
  }
  return base;
}

export async function saveWorkspace(workspace) {
  await chrome.storage.local.set({ [STORE_KEY]: workspace });
  return workspace;
}

export async function updateWorkspace(mutator) {
  const workspace = await loadWorkspace();
  const result = await mutator(workspace) || workspace;
  await saveWorkspace(result);
  return result;
}

export function makeId(prefix = "item") {
  return `${prefix}_${crypto.randomUUID()}`;
}

export function todayKey(timeZone = "Asia/Kolkata", date = new Date()) {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone,
    year: "numeric",
    month: "2-digit",
    day: "2-digit"
  }).formatToParts(date);
  const values = Object.fromEntries(parts.map(p => [p.type, p.value]));
  return `${values.year}-${values.month}-${values.day}`;
}
