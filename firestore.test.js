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

  // Valid create
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).set({
      userId: ALICE_UID,
      displayName: "Alice",
      email: "alice@example.com",
      createdAt: created,
      updatedAt: created,
    })
  );

  // Valid partial update
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).update({
      displayName: "Alice K.",
      lastSyncedAt: ts(500),
      updatedAt: ts(500),
    })
  );

  // Reject future timestamp (> request.time)
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).update({
      updatedAt: new Date(Date.now() + 60000),
    })
  );

  // Reject immutable createdAt modification
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).update({
      createdAt: ts(100),
      updatedAt: ts(100),
    })
  );

  // Reject shadow/ghost field injection or @DocumentId 'id' field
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

  // Cross-user isolation: Bob cannot read or overwrite Alice's profile
  await assertFails(bobDb.collection("users").doc(ALICE_UID).get());
  await assertFails(
    bobDb.collection("users").doc(ALICE_UID).update({
      displayName: "Hijacked",
      updatedAt: ts(100),
    })
  );
});

test("StudyTasks subcollection validates Kotlin payload shape, partial status updates, and cross-user isolation", async () => {
  const aliceDb = testEnv.authenticatedContext(ALICE_UID).firestore();
  const bobDb = testEnv.authenticatedContext(BOB_UID).firestore();
  const created = ts(5000);

  // Empty list succeeds for owner (does not reference existing() in allow list)
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").get()
  );

  // Create mirrored Kotlin CloudStudyTask payload (timed daily task)
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").set({
      localId: 1,
      title: "Solve Electrostatics PYQs",
      subjectName: "Physics",
      estimatedMinutes: 45,
      scheduledDateKey: "2026-12-04",
      carryoverDismissed: false,
      status: "PENDING",
      origin: "MANUAL",
      createdAt: created,
      updatedAt: created,
    })
  );

  // Create untimed daily To-Do (no estimatedMinutes key)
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

  // Dismiss carryover ("You left this out")
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_untimed").update({
      carryoverDismissed: true,
      updatedAt: ts(200),
    })
  );

  // Add optional duration to untimed task + mark done on timed task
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
      updatedAt: ts(150),
    })
  );

  // Reject explicit null estimatedMinutes (Kotlin uses FieldValue.delete() or omits null keys)
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").update({
      estimatedMinutes: null,
      updatedAt: ts(100),
    })
  );

  // Reject invalid enum, out-of-range duration, or @DocumentId 'id'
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

  // Cross-user read/list/delete fails
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("studyTasks").get());
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("studyTasks").doc("task_1").delete());
});

test("FocusSessions enforce lifecycle transition lock and valid fields", async () => {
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
      createdAt: created,
      updatedAt: created,
    })
  );

  // Transition ACTIVE -> COMPLETED
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("focusSessions").doc("session_1").update({
      status: "COMPLETED",
      endedAtMs: Date.now() - 1000,
      breakMsCompleted: 300000,
      updatedAt: ts(300),
    })
  );

  // Terminal state lock: COMPLETED cannot revert to ACTIVE
  await assertFails(
    aliceDb.collection("users").doc(ALICE_UID).collection("focusSessions").doc("session_1").update({
      status: "ACTIVE",
      updatedAt: ts(100),
    })
  );

  // Editing summary label on COMPLETED session succeeds without mutating status
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("focusSessions").doc("session_1").update({
      label: "Physics Electrostatics Review",
      updatedAt: ts(50),
    })
  );
});

test("CalendarEvents, StudyGoals, and Preferences enforce schema bounds and ownership", async () => {
  const aliceDb = testEnv.authenticatedContext(ALICE_UID).firestore();
  const bobDb = testEnv.authenticatedContext(BOB_UID).firestore();
  const created = ts(5000);
  const start = Date.now();

  // CalendarEvent create & reschedule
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

  // StudyGoal create & progress update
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

  // Preferences create & update
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("preferences").doc("workspace").set({
      themeMode: "DARK",
      strictDefault: true,
      assistantBubbleEnabled: true,
      autoSummaryEnabled: true,
      voiceOfflineOnly: false,
      blockYoutubeShorts: "DURING_SESSIONS",
      wifiSyncCode: "FF-4821",
      createdAt: created,
      updatedAt: created,
    })
  );
  await assertSucceeds(
    aliceDb.collection("users").doc(ALICE_UID).collection("preferences").doc("workspace").update({
      themeMode: "LIGHT",
      strictDefault: false,
      updatedAt: ts(100),
    })
  );

  // Cross-user isolation on calendarEvents & preferences
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("calendarEvents").get());
  await assertFails(bobDb.collection("users").doc(ALICE_UID).collection("preferences").doc("workspace").get());
});
