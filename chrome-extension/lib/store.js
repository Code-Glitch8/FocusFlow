export const STORE_KEY = "focusflowWorkspaceV1";
export const AUTH_KEY = "focusflowAuthV1";

export const DEFAULT_SUBJECTS = [
  { id: "math", localId: 1, name: "Mathematics", color: "#8b83ff", builtIn: true, sortOrder: 0 },
  { id: "physics", localId: 2, name: "Physics", color: "#38bdf8", builtIn: true, sortOrder: 1 },
  { id: "chemistry", localId: 3, name: "Chemistry", color: "#4ade80", builtIn: true, sortOrder: 2 },
  { id: "biology", localId: 4, name: "Biology", color: "#fbbf24", builtIn: true, sortOrder: 3 },
  { id: "other", localId: 5, name: "Other", color: "#f472b6", builtIn: true, sortOrder: 4 }
];

export const DEFAULT_CHAPTERS = {
  math: [
    "Sets", "Relations and Functions", "Trigonometric Functions",
    "Complex Numbers and Quadratic Equations", "Linear Inequalities",
    "Permutations and Combinations", "Binomial Theorem", "Sequences and Series",
    "Straight Lines", "Conic Sections", "Introduction to Three Dimensional Geometry",
    "Limits and Derivatives", "Statistics", "Probability"
  ],
  physics: [
    "Units and Measurements", "Motion in a Straight Line", "Motion in a Plane",
    "Laws of Motion", "Work, Energy and Power", "System of Particles and Rotational Motion",
    "Gravitation", "Mechanical Properties of Solids", "Mechanical Properties of Fluids",
    "Thermal Properties of Matter", "Thermodynamics", "Kinetic Theory",
    "Oscillations", "Waves"
  ],
  chemistry: [
    "Some Basic Concepts of Chemistry", "Structure of Atom",
    "Classification of Elements and Periodicity in Properties",
    "Chemical Bonding and Molecular Structure", "Thermodynamics", "Equilibrium",
    "Redox Reactions", "Organic Chemistry: Some Basic Principles and Techniques",
    "Hydrocarbons"
  ]
};

export const DEFAULT_WIDGETS = [
  { id: "w-focus25", localId: 2000000001, title: "Focus 25", kind: "TIMER", action: "START_SESSION", icon: "TIMER", accent: "INDIGO", size: "SMALL", mode: "TIMED", minutes: 25, strict: true, progressRange: "DAYS", sortOrder: 0, enabled: true, presetTasks: [] },
  { id: "w-open", localId: 2000000002, title: "Open focus", kind: "OPEN_ENDED", action: "START_SESSION", icon: "PLAY", accent: "TEAL", size: "SMALL", mode: "OPEN_ENDED", minutes: null, strict: true, progressRange: "DAYS", sortOrder: 1, enabled: true, presetTasks: [] },
  { id: "w-math", localId: 2000000003, title: "Mathematics", kind: "SUBJECT", action: "START_SESSION", icon: "CALCULATE", accent: "AMBER", size: "SMALL", mode: "TIMED", subjectId: "math", minutes: 60, strict: true, progressRange: "DAYS", sortOrder: 2, enabled: true, presetTasks: [] },
  { id: "w-physics", localId: 2000000004, title: "Physics", kind: "SUBJECT", action: "START_SESSION", icon: "SCIENCE", accent: "ROSE", size: "SMALL", mode: "TIMED", subjectId: "physics", minutes: 60, strict: true, progressRange: "DAYS", sortOrder: 3, enabled: true, presetTasks: [] },
  { id: "w-progress", localId: 2000000005, title: "Study progress", kind: "PROGRESS", action: "OPEN_STATISTICS", icon: "TROPHY", accent: "TEAL", size: "LARGE", mode: "TIMED", minutes: 25, strict: true, progressRange: "DAYS", sortOrder: 4, enabled: true, presetTasks: [] },
  { id: "w-plan", localId: 2000000006, title: "Smart Plan Studio", kind: "SMART_PLAN", action: "OPEN_AI_SETUP", icon: "EDIT", accent: "INDIGO", size: "LARGE", mode: "TIMED", minutes: 30, strict: true, progressRange: "DAYS", sortOrder: 5, enabled: true, presetTasks: [] },
  { id: "w-calendar", localId: 2000000007, title: "Study Calendar", kind: "CALENDAR", action: "OPEN_CALENDAR", icon: "CALENDAR", accent: "GREEN", size: "LARGE", mode: "TIMED", minutes: 30, strict: true, progressRange: "DAYS", sortOrder: 6, enabled: true, presetTasks: [] }
];

export const DEFAULT_WORKSPACE = {
  schemaVersion: 2,
  // Browser local IDs start at 2_000_000_000 so they do not collide with Android Room auto-increments.
  nextTaskLocalId: 2000000000,
  nextSessionLocalId: 2000000000,
  nextEventLocalId: 2000000000,
  nextGoalLocalId: 2000000000,
  nextWidgetLocalId: 2000000020,
  nextPresetLocalId: 2000000000,
  nextSubjectLocalId: 2000000020,
  nextChapterLocalId: 2000000100,
  settings: {
    theme: "dark",
    strictDefault: true,
    skipYoutubeHomeFeed: false,
    blockYoutubeShorts: "DURING_SESSIONS",
    blockYoutubeSite: false,
    blockYoutubeSiteDuringBreaks: false,
    shortsDailyLimitEnabled: false,
    shortsDailyLimit: 20,
    shortsDailyCount: 0,
    shortsCountDay: "",
    cloudOtherShortsCount: 0,
    appLimitGroups: [],
    appLimitUsageByDay: {},
    cloudOtherAppLimitUsageByDay: {},
    digitalLimitsDeviceId: "",
    blockSitesDuringBreaks: false,
    blockAllExceptAllowed: false,
    voiceOfflineOnly: false,
    autoSummaryEnabled: true,
    assistantBubbleEnabled: true,
    autoLaunchSnapGpt: false,
    snapGptPackage: "com.snapgpt.assistant",
    defaultShortTasks: 1,
    defaultShortMinutes: 5,
    defaultLongTasks: 3,
    defaultLongMinutes: 15,
    earnedBreaksEnabled: true,
    timezone: "Asia/Kolkata"
  },
  subjects: DEFAULT_SUBJECTS,
  chapters: DEFAULT_CHAPTERS,
  chapterConfidence: {},
  chapterMeta: {},
  tasks: [],
  sessions: [],
  sessionTasks: [],
  calendarEvents: [],
  studyGoals: [],
  presets: [],
  blockedSites: [],
  allowedSites: [],
  customSites: [],
  widgets: DEFAULT_WIDGETS,
  activeSessionId: null,
  aiProviders: [],
  activeProviderId: "LOCAL",
  syncedCloudIds: {
    subjects: [],
    chapters: [],
    tasks: [],
    sessions: [],
    events: [],
    goals: [],
    widgets: [],
    presets: [],
    shieldRules: []
  },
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
  const result = (await mutator(workspace)) || workspace;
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

export function chapterStorageKey(subjectId, chapterName) {
  return `${String(subjectId || "")}::${String(chapterName || "").trim().toLowerCase()}`;
}
