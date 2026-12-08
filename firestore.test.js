const {
  initializeTestEnvironment,
  assertFails,
  assertSucceeds,
} = require("@firebase/rules-unit-testing");
const { test, before, after, beforeEach } = require("node:test");
const fs = require("node:fs");

let testEnv;
const PROJECT_ID = process.env.GCP_PROJECT || "demo-no-project";
const ALICE_UID = "alice_student_1";
const BOB_UID = "bob_student_2";

const [emulatorHost, emulatorPortStr] = (process.env.FIRESTORE_EMULATOR_HOST || "127.0.0.1:8085").split(":");
const emulatorPort = parseInt(emulatorPortStr, 10);

before(async () => {
  const rules = fs.readFileSync("./firestore.rules", "utf8");
  testEnv = await initializeTestEnvironment({
    projectId: PROJECT_ID,
    firestore: {
      rules,
      host: emulatorHost,
      port: emulatorPort,
    },
  });
});

after(async () => {
  if (testEnv) {
    await testEnv.cleanup();
  }
});

beforeEach(async () => {
  if (testEnv) {
    await testEnv.clearFirestore();
  }
});

function ts(offsetMs = 1000) {
  return new Date(Date.now() - offsetMs);
}

test("Unauthenticated users cannot read or write any FocusFlow collections", async () => {
  const unauthDb = testEnv.unauthenticatedContext().firestore();

  await assertFails(unauthDb.collection("users").doc(ALICE_UID).get());
  await assertFails(unauthDb.collection("users").doc(ALICE_UID).collection("studyTasks").get());
  await assertFails(unauthDb.collection("users").doc(ALICE_UID).collection("dashboardWidgets").get());
  await assertFails(unauthDb.collection("users").doc(ALICE_UID).collection("subjects").get());
  await assertFails(unauthDb.collection("users").doc(ALICE_UID).collection("chapters").get());
  await assertFails(unauthDb.collection("users").doc(ALICE_UID).collection("presets").get());
  await assertFails(unauthDb.collection("users").doc(ALICE_UID).collection("shieldRules").get());
  await assertFails(
    unauthDb.collection("users").doc(ALICE_UID).set({
      userId: ALICE_UID,
      displayName: "Hacker",
      createdAt: ts(),
      updatedAt: ts(),
    })
  );
});

test("User profile enforces owner isolation, timestamp upper bound, and rejects @DocumentId/ghost fields", async () => {
  const aliceDb = testEnv.authenticatedContext(ALICE_UID).firestore();
  const bobDb = testEnv.authenticatedContext(BOB_UID).firestore();
  const created = ts(5000);

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).set({
      userId: ALICE_UID,
      displayName: "Alice",
      email: "alice@example.com",
      createdAt: created,
      updatedAt: created,
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).update({
      displayName: "Alice K.",
      lastSyncedAt: ts(500),
      updatedAt: ts(500),
    })
  );

  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).update({
      updatedAt: new Date(Date.now() + 60000),
    })
  );

  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).update({
      createdAt: ts(100),
      updatedAt: ts(100),
    })
  );

  await assertFails(
    aliceDb.collection("users").doc("extra_profile").set({
      id: "extra_profile",
      userId: ALICE_UID,
      displayName: "Alice",
      createdAt: created,
      updatedAt: created,
    })
  );
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).update({
      isAdmin: true,
      updatedAt: ts(100),
    })
  );

  await assertFails(bobDb.collection("users").doc(ALICE_UID).get());
  await assertFails(
    bobDb.collection("users").doc(ALICE_UID).update({
      displayName: "Hijacked",
      updatedAt: ts(100),
    })
  );
});

test("StudyTasks subcollection validates Kotlin payload shape, subtasks, partial updates, and cross-user isolation", async () => {
  const aliceDb = testEnv.authenticatedContext(ALICE_UID).firestore();
  const bobDb = testEnv.authenticatedContext(BOB_UID).firestore();
  const created = ts(5000);

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").get()
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").set({
      localId: 1,
      title: "Solve Electrostatics PYQs",
      subjectName: "Physics",
      estimatedMinutes: 45,
      scheduledDateKey: "2026-12-04",
      carryoverDismissed: false,
      subtasks: [{ title: "Formula revision", done: false, sortOrder: 0 }],
      status: "PENDING",
      origin: "MANUAL",
      createdAt: created,
      updatedAt: created,
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_untimed").set({
      localId: 2,
      title: "Pack lab manual",
      subjectName: "",
      scheduledDateKey: "2026-12-03",
      carryoverDismissed: false,
      status: "PENDING",
      origin: "AI_VOICE",
      createdAt: created,
      updatedAt: created,
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_untimed").update({
      carryoverDismissed: true,
      updatedAt: ts(200),
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_untimed").update({
      title: "Pack lab manual",
      subjectName: "",
      estimatedMinutes: 35,
      scheduledDateKey: "2026-12-03",
      carryoverDismissed: true,
      status: "PENDING",
      origin: "AI_VOICE",
      updatedAt: ts(150),
    })
  );
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").update({
      status: "DONE",
      completedAtMs: Date.now() - 100,
      updatedAt: ts(150),
    })
  );

  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").update({
      estimatedMinutes: null,
      updatedAt: ts(100),
    })
  );

  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_bad").set({
      id: "task_bad",
      localId: 3,
      title: "Bad task",
      subjectName: "Math",
      estimatedMinutes: 30,
      status: "PENDING",
      origin: "MANUAL",
      createdAt: created,
      updatedAt: created,
    })
  );
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").update({
      status: "pending_lowercase",
      updatedAt: ts(100),
    })
  );
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").update({
      estimatedMinutes: 5000,
      updatedAt: ts(100),
    })
  );

  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("studyTasks").get());
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").delete());
});

test("FocusSessions enforce lifecycle transition lock, summary fields, and valid fields", async () => {
  const aliceDb = testEnv.authenticatedContext(ALICE_UID).firestore();
  const created = ts(5000);
  const startedAtMs = Date.now() - 1800000;

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("focusSessions").doc("session_1").set({
      localId: 1,
      label: "Physics Deep Work",
      mode: "TIMED",
      status: "ACTIVE",
      plannedDurationMinutes: 45,
      startedAtMs,
      breakMsCompleted: 0,
      strictMode: true,
      sessionTasks: [{ title: "Solve 20 PYQs", estimatedMinutes: 45, completed: false }],
      createdAt: created,
      updatedAt: created,
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("focusSessions").doc("session_1").update({
      status: "COMPLETED",
      endedAtMs: Date.now() - 1000,
      breakMsCompleted: 300000,
      summaryText: "Strong focus session on electrostatics.",
      summaryProvider: "FreeLLMAPI",
      updatedAt: ts(300),
    })
  );

  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("focusSessions").doc("session_1").update({
      status: "ACTIVE",
      updatedAt: ts(100),
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("focusSessions").doc("session_1").update({
      label: "Physics Electrostatics Review",
      summaryText: "Updated reflection text.",
      updatedAt: ts(50),
    })
  );
});

test("DashboardWidgets, Subjects, Chapters, Presets, and ShieldRules enforce validation & ownership", async () => {
  const aliceDb = testEnv.authenticatedContext(ALICE_UID).firestore();
  const bobDb = testEnv.authenticatedContext(BOB_UID).firestore();
  const created = ts(5000);

  // Dashboard Widget with presetTasks
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("dashboardWidgets").doc("widget_1").set({
      localId: 1,
      title: "Focus 25",
      type: "TIMER",
      action: "START_SESSION",
      icon: "TIMER",
      accent: "INDIGO",
      size: "SMALL",
      mode: "TIMED",
      durationMinutes: 25,
      strictMode: true,
      subjectName: "Physics",
      progressRange: "DAYS",
      sortOrder: 0,
      enabled: true,
      presetTasks: [{ title: "Warmup 10 PYQs", estimatedMinutes: 20 }],
      createdAt: created,
      updatedAt: created,
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("dashboardWidgets").doc("widget_1").update({
      title: "Deep Focus 45",
      durationMinutes: 45,
      sortOrder: 1,
      updatedAt: ts(100),
    })
  );

  // Invalid widget enum rejected
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("dashboardWidgets").doc("widget_bad").set({
      localId: 9,
      title: "Invalid",
      type: "UNKNOWN_TYPE",
      action: "START_SESSION",
      icon: "TIMER",
      accent: "INDIGO",
      size: "SMALL",
      mode: "TIMED",
      strictMode: true,
      progressRange: "DAYS",
      sortOrder: 0,
      createdAt: created,
      updatedAt: created,
    })
  );

  // Subject & Chapter
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("subjects").doc("subject_1").set({
      localId: 1,
      name: "Physics",
      builtIn: true,
      sortOrder: 1,
      createdAt: created,
      updatedAt: created,
    })
  );
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("chapters").doc("chapter_1").set({
      localId: 1,
      subjectLocalId: 1,
      subjectName: "Physics",
      name: "Thermodynamics",
      sortOrder: 0,
      confidence: 4,
      createdAt: created,
      updatedAt: created,
    })
  );

  // BuiltIn flag cannot be forged after create
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("subjects").doc("subject_1").update({
      builtIn: false,
      updatedAt: ts(100),
    })
  );

  // Out-of-range confidence fails
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("chapters").doc("chapter_1").update({
      confidence: 8,
      updatedAt: ts(100),
    })
  );

  // Preset & ShieldRule
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("presets").doc("preset_1").set({
      localId: 1,
      name: "Morning JEE Block",
      mode: "TIMED",
      plannedDurationMinutes: 60,
      strictMode: true,
      subjectNames: ["Physics", "Mathematics"],
      tasks: [{ title: "Solve 25 questions", estimatedMinutes: 45 }],
      createdAt: created,
      updatedAt: created,
    })
  );
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("shieldRules").doc("b_instagram_com").set({
      identifier: "instagram.com",
      label: "Instagram",
      category: "SOCIAL",
      ruleType: "BLOCKED",
      blockedDuringBreak: true,
      platform: "CHROME",
      createdAt: created,
      updatedAt: created,
    })
  );

  // Cross-user reads denied on all new collections
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("dashboardWidgets").get());
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("subjects").get());
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("chapters").get());
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("presets").get());
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("shieldRules").get());
});

test("CalendarEvents, StudyGoals, and Preferences enforce schema bounds and ownership", async () => {
  const aliceDb = testEnv.authenticatedContext(ALICE_UID).firestore();
  const bobDb = testEnv.authenticatedContext(BOB_UID).firestore();
  const created = ts(5000);
  const start = Date.now();

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("calendarEvents").doc("event_1").set({
      localId: 1,
      title: "Solve Organic PYQs",
      description: "Scheduled after 45m rest buffer",
      eventType: "STUDY",
      startDateTime: start,
      endDateTime: start + 3600000,
      durationMinutes: 60,
      status: "PENDING",
      createdAt: created,
      updatedAt: created,
    })
  );
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("calendarEvents").doc("event_1").update({
      startDateTime: start + 86400000,
      endDateTime: start + 86400000 + 3600000,
      status: "RESCHEDULED",
      updatedAt: ts(200),
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyGoals").doc("goal_1").set({
      localId: 1,
      title: "Complete 100 PYQs",
      totalTarget: 100,
      completedTarget: 20,
      unit: "PYQs",
      startDate: start,
      endDate: start + 7 * 86400000,
      dailyTarget: 15,
      estimatedTotalMinutes: 420,
      status: "ACTIVE",
      createdAt: created,
      updatedAt: created,
    })
  );

  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("preferences").doc("workspace").set({
      themeMode: "DARK",
      strictDefault: true,
      assistantBubbleEnabled: true,
      autoSummaryEnabled: true,
      voiceOfflineOnly: false,
      blockYoutubeShorts: "DURING_SESSIONS",
      earnedBreaksEnabled: true,
      tasksForShortBreak: 1,
      shortBreakMinutes: 5,
      tasksForLongBreak: 3,
      longBreakMinutes: 15,
      skipYoutubeHomeFeed: true,
      createdAt: created,
      updatedAt: created,
    })
  );
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("preferences").doc("workspace").update({
      themeMode: "LIGHT",
      strictDefault: false,
      shortBreakMinutes: 7,
      updatedAt: ts(100),
    })
  );

  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("calendarEvents").get());
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("preferences").doc("workspace").get());
});
