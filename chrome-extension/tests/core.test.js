import test from 'node:test';
import assert from 'node:assert/strict';
import { DEFAULT_WORKSPACE, todayKey, chapterStorageKey } from '../lib/store.js';
import { parseStudyPlan, computeSession, computeEarnedBreaks, computeStats, setChapterConfidenceValue, getChapterConfidence } from '../lib/domain.js';
import { dateAtTime, dateFromKey, dateKey, buildMonth, indianHoliday, suggestedSchoolPwEvents, distributeGoal, parsePlanInstructions } from '../lib/calendar.js';
import { isWebsiteBlocked, domainMatches } from '../lib/shield.js';
import {
  mergeAndroidSnapshot, buildStudyTaskDoc, buildFocusSessionDoc, buildWidgetDoc,
  buildSubjectDoc, buildChapterDoc, buildPresetDoc, buildShieldRuleDoc, buildPreferencesDoc
} from '../lib/firestore.js';

const istTime = (ms) => new Intl.DateTimeFormat('en-GB', {
  timeZone: 'Asia/Kolkata', hour: '2-digit', minute: '2-digit', hourCycle: 'h23'
}).format(new Date(ms));

test('calendar date helpers preserve Asia/Kolkata wall-clock time', () => {
  assert.equal(istTime(dateAtTime('2026-12-06', 7, 0).getTime()), '07:00');
  assert.equal(dateKey(dateFromKey('2026-12-06')), '2026-12-06');
  assert.equal(todayKey('Asia/Kolkata', dateAtTime('2026-12-06', 23, 59)), '2026-12-06');
});

test('month grid always returns 42 days and marks current requested month', () => {
  const cells = buildMonth(dateAtTime('2026-12-06', 12, 0));
  assert.equal(cells.length, 42);
  assert.ok(cells.some(day => day.key === '2026-12-06' && day.inMonth));
});

test('Indian holiday catalogue includes fixed and year-specific holidays', () => {
  assert.equal(indianHoliday('2026-08-15'), 'Independence Day');
  assert.equal(indianHoliday('2026-11-08'), 'Diwali');
  assert.equal(indianHoliday('2026-12-06'), null);
});

test('school and both PW lecture blocks are generated in IST', () => {
  const monday = suggestedSchoolPwEvents('2026-12-07');
  assert.equal(monday.length, 3);
  assert.equal(istTime(monday[0].startDateTime), '07:00');
  assert.equal(istTime(monday[0].endDateTime), '15:00');
  assert.equal(monday[1].title, 'PW Class 1');
  assert.equal(istTime(monday[1].startDateTime), '16:00');
  assert.equal(istTime(monday[1].endDateTime), '18:00');
  assert.equal(monday[2].title, 'PW Class 2');
  assert.equal(istTime(monday[2].startDateTime), '18:15');
  assert.equal(istTime(monday[2].endDateTime), '20:30');
  assert.deepEqual(suggestedSchoolPwEvents('2026-12-06'), []);
});

test('goal distribution skips Sundays and schedules after the 45-minute PW rest buffer (21:15)', () => {
  const plan = distributeGoal({ title: 'Physics PYQs', totalTarget: 30, completedTarget: 0, dailyTarget: 15, unit: 'PYQs' }, '2026-12-07');
  assert.equal(plan.length, 2);
  assert.ok(plan.every(event => istTime(event.startDateTime) === '21:15'));
  assert.deepEqual(plan.map(event => dateKey(new Date(event.startDateTime))), ['2026-12-07', '2026-12-08']);
});

test('calendar plan instruction parser handles tomorrow off, weekday off, and workloads', () => {
  const intent = parsePlanInstructions('Complete 140 Physics PYQs in 7 days. Friday is off.');
  assert.equal(intent.workload?.totalTarget, 140);
  assert.equal(intent.workload?.days, 7);
  assert.ok(intent.offDays.length >= 1);
  const reschedule = parsePlanInstructions('Reschedule today to tomorrow');
  assert.equal(reschedule.rescheduleTomorrow, true);
});

test('local study plan parser supports timed focus plans and untimed daily to-dos', () => {
  const workspace = {
    settings: { timezone: 'Asia/Kolkata' },
    subjects: [{ id: 'math', name: 'Mathematics' }, { id: 'physics', name: 'Physics' }],
    chapters: {
      math: ['Sets'],
      physics: ['Thermodynamics', 'Waves']
    }
  };
  const tasks = parseStudyPlan('Solve 25 Physics PYQs for 45 minutes on Thermodynamics', workspace);
  assert.equal(tasks.length, 1);
  assert.equal(tasks[0].subjectId, 'physics');
  assert.equal(tasks[0].chapter, 'Thermodynamics');
  assert.equal(tasks[0].estimatedMinutes, 45);
  assert.ok(tasks[0].subtasks.length > 0);

  const daily = parseStudyPlan('Read organic notes; revise Waves for 30 min', workspace, { daily: true });
  assert.equal(daily.length, 2);
  assert.equal(daily[0].estimatedMinutes, null);
  assert.equal(daily[1].estimatedMinutes, 30);
});

test('earned-break milestones prioritise long breaks at overlapping milestones', () => {
  const result = computeEarnedBreaks(3, 0, 0, {
    earnedBreaksEnabled: true,
    defaultShortTasks: 1,
    defaultLongTasks: 3
  });
  assert.equal(result.shortEarned, 2);
  assert.equal(result.longEarned, 1);
  assert.equal(result.shortAvailable, 2);
  assert.equal(result.longAvailable, 1);
});

test('session clock subtracts completed and current break time', () => {
  const startedAt = 1_000_000;
  const session = {
    status: 'ACTIVE', startedAt, plannedDurationMinutes: 60,
    breakMsCompleted: 5 * 60_000,
    breakStartedAt: startedAt + 30 * 60_000,
    breakEndsAt: startedAt + 40 * 60_000
  };
  const snapshot = computeSession(session, startedAt + 35 * 60_000);
  assert.equal(snapshot.focusElapsedMs, 25 * 60_000);
  assert.equal(snapshot.breakElapsedMs, 10 * 60_000);
  assert.equal(snapshot.breakRemainingMs, 5 * 60_000);
});

test('website domain matching and strict shield rules are scoped to browser sites', () => {
  assert.equal(domainMatches('www.instagram.com', 'instagram.com'), true);
  const workspace = {
    settings: { blockYoutubeShorts: 'DURING_SESSIONS', blockYoutubeSite: false, blockYoutubeSiteDuringBreaks: false, blockAllExceptAllowed: false, blockSitesDuringBreaks: false },
    sessions: [{ id: 's1', status: 'ACTIVE', strictMode: true }], activeSessionId: 's1',
    blockedSites: [{ domain: 'instagram.com', blockedDuringBreak: false }], allowedSites: []
  };
  assert.equal(isWebsiteBlocked(workspace, 'https://www.instagram.com/reels/').blocked, true);
  assert.equal(isWebsiteBlocked(workspace, 'https://khanacademy.org/').blocked, false);
  workspace.sessions[0].strictMode = false;
  assert.equal(isWebsiteBlocked(workspace, 'https://www.instagram.com/').blocked, false);
  workspace.settings.blockYoutubeShorts = 'ALWAYS';
  assert.equal(isWebsiteBlocked(workspace, 'https://www.youtube.com/shorts/abc').blocked, true);
});

test('statistics report completed focus time, weekly buckets, and qualifying streak', () => {
  const now = dateAtTime('2026-12-08', 12, 0);
  const workspace = {
    settings: { timezone: 'Asia/Kolkata' },
    sessions: [
      { id: 'a', status: 'COMPLETED', startedAt: dateAtTime('2026-12-07', 8, 0).getTime(), endedAt: dateAtTime('2026-12-07', 9, 15).getTime(), breakMsCompleted: 0 },
      { id: 'b', status: 'COMPLETED', startedAt: dateAtTime('2026-12-08', 8, 0).getTime(), endedAt: dateAtTime('2026-12-08', 9, 0).getTime(), breakMsCompleted: 0 }
    ],
    tasks: []
  };
  const stats = computeStats(workspace, now);
  assert.equal(stats.todayFocusMinutes, 60);
  assert.equal(stats.totalFocusMinutes, 135);
  assert.equal(stats.streakDays, 2);
  assert.equal(stats.weekDays.length, 7);
  assert.equal(stats.weeklyBuckets.length, 4);
});

test('Firestore payload builders obey firestore.rules update & field constraints', () => {
  const ws = structuredClone(DEFAULT_WORKSPACE);
  const taskDoc = buildStudyTaskDoc({
    localId: 10, title: 'Optics', subjectId: 'physics', estimatedMinutes: 40,
    scheduledDateKey: '2026-12-08', status: 'DONE', completedAt: 9999, subtasks: [{ title: 'Sheet 1', completed: true }]
  }, ws, false);
  assert.equal(taskDoc.localId, 10);
  assert.equal(taskDoc.subtasks[0].done, true);

  const terminalSessionUpdate = buildFocusSessionDoc({ localId: 5, label: 'Edited', mode: 'TIMED', status: 'COMPLETED', plannedDurationMinutes: 30, breakMsCompleted: 0 }, ws, { status: 'COMPLETED' });
  assert.equal('status' in terminalSessionUpdate, false);

  const subjectUpdate = buildSubjectDoc({ localId: 2, name: 'Physics Adv', builtIn: false, sortOrder: 1 }, 1, true);
  assert.equal('builtIn' in subjectUpdate, false);
  assert.equal('localId' in subjectUpdate, false);

  const shieldUpdate = buildShieldRuleDoc('reddit.com', 'BLOCKED', true, true);
  assert.equal('identifier' in shieldUpdate, false);
  assert.equal(shieldUpdate.platform, 'CHROME');

  const prefs = buildPreferencesDoc(ws.settings);
  assert.equal(prefs.earnedBreaksEnabled, true);
  assert.equal(prefs.shortBreakMinutes, 5);
});

test('shared Android digital limits merge canonical groups and millisecond device counters', () => {
  const ws = structuredClone(DEFAULT_WORKSPACE);
  ws.settings.digitalLimitsDeviceId = 'chrome-device-1';
  mergeAndroidSnapshot(ws, {
    digitalLimitsConfig: {
      groupsJson: JSON.stringify([{
        id: 'entertainment',
        name: 'Entertainment',
        dailyLimitMs: 3 * 60 * 60_000,
        packages: ['com.google.android.youtube'],
        hosts: ['youtube.com', 'instagram.com']
      }]),
      shortsEnabled: true,
      shortsLimit: 30,
      updatedAtMs: 2000
    },
    digitalUsage: [
      {
        deviceId: 'android-device-1',
        usageJson: JSON.stringify({ entertainment: 90 * 60_000, shortsCount: 7 })
      },
      {
        deviceId: 'chrome-device-1',
        usageJson: JSON.stringify({ entertainment: 25 * 60_000, shortsCount: 2 })
      }
    ]
  });

  assert.equal(ws.settings.appLimitGroups.length, 1);
  assert.equal(ws.settings.appLimitGroups[0].dailyLimitMinutes, 180);
  assert.deepEqual(ws.settings.appLimitGroups[0].packages, ['com.google.android.youtube']);
  assert.deepEqual(ws.settings.appLimitGroups[0].hosts, ['youtube.com', 'instagram.com']);
  assert.equal(ws.settings.shortsDailyLimitEnabled, true);
  assert.equal(ws.settings.shortsDailyLimit, 30);
  assert.equal(ws.settings.cloudOtherAppLimitUsageByDay[todayKey('Asia/Kolkata')].entertainment, 90);
  assert.equal(ws.settings.cloudOtherShortsCount, 7);
  assert.equal(ws.settings.digitalLimitsConfigUpdatedAt, 2000);
});

test('newer local digital limit configuration is not overwritten by older cloud data', () => {
  const ws = structuredClone(DEFAULT_WORKSPACE);
  ws.settings.digitalLimitsConfigUpdatedAt = 5000;
  ws.settings.appLimitGroups = [{
    id: 'local',
    name: 'Local group',
    dailyLimitMinutes: 45,
    packages: [],
    hosts: ['example.com']
  }];
  mergeAndroidSnapshot(ws, {
    digitalLimitsConfig: {
      groupsJson: JSON.stringify([{ id: 'remote', name: 'Remote group', dailyLimitMs: 60 * 60_000, packages: [], hosts: [] }]),
      shortsEnabled: false,
      shortsLimit: 20,
      updatedAtMs: 4000
    },
    digitalUsage: []
  });
  assert.equal(ws.settings.appLimitGroups[0].id, 'local');
  assert.equal(ws.settings.digitalLimitsConfigUpdatedAt, 5000);
});

test('mergeAndroidSnapshot syncs widgets, subjects, chapters, tasks, presets, shield rules & deletes', () => {
  const ws = structuredClone(DEFAULT_WORKSPACE);
  setChapterConfidenceValue(ws, 'math', 'Sets', 4);
  assert.equal(getChapterConfidence(ws, 'math', 'Sets'), 4);

  mergeAndroidSnapshot(ws, {
    subjects: [
      { localId: 2, name: 'Physics', builtIn: true, sortOrder: 1 },
      { localId: 90, name: 'Computer Science', builtIn: false, sortOrder: 5 }
    ],
    chapters: [
      { localId: 500, subjectLocalId: 90, subjectName: 'Computer Science', name: 'Recursion', sortOrder: 0, confidence: 5 }
    ],
    tasks: [
      { localId: 77, title: 'Revise Recursion', subjectName: 'Computer Science', estimatedMinutes: 35, scheduledDateKey: '2026-12-08', status: 'PENDING', subtasks: [{ title: 'Trace stack', done: true }] }
    ],
    sessions: [
      { localId: 88, label: 'CS Block', mode: 'TIMED', status: 'COMPLETED', startedAtMs: 1000, endedAtMs: 61000, breakMsCompleted: 0, summaryText: 'Good focus', summaryProvider: 'Gemini', sessionTasks: [{ title: 'Recursion', completed: true }] }
    ],
    widgets: [
      { localId: 1, title: 'Focus 25', type: 'TIMER', action: 'START_SESSION', icon: 'TIMER', accent: 'INDIGO', size: 'SMALL', mode: 'TIMED', durationMinutes: 25, strictMode: true, progressRange: 'DAYS', sortOrder: 0 },
      { localId: 99, title: 'CS Deep Work', type: 'SUBJECT', action: 'START_SESSION', icon: 'BOOK', accent: 'TEAL', size: 'LARGE', mode: 'TIMED', durationMinutes: 90, strictMode: true, subjectName: 'Computer Science', progressRange: 'DAYS', sortOrder: 7, presetTasks: [{ title: 'Solve 5 DP problems', estimatedMinutes: 45 }] }
    ],
    presets: [
      { localId: 33, name: 'Evening Sprint', mode: 'TIMED', plannedDurationMinutes: 50, strictMode: true, subjectNames: ['Physics'], tasks: [{ title: 'PYQs', estimatedMinutes: 50 }] }
    ],
    shieldRules: [
      { documentId: 'android_b_com_instagram_android', identifier: 'com.instagram.android', ruleType: 'BLOCKED', platform: 'ANDROID', blockedDuringBreak: true },
      { documentId: 'chrome_b_instagram_com', identifier: 'instagram.com', ruleType: 'BLOCKED', platform: 'CHROME', blockedDuringBreak: true }
    ],
    preferences: {
      themeMode: 'LIGHT', strictDefault: true, autoSummaryEnabled: false, voiceOfflineOnly: true,
      blockYoutubeShorts: 'ALWAYS', earnedBreaksEnabled: true, tasksForShortBreak: 2, shortBreakMinutes: 10
    }
  });

  const cs = ws.subjects.find(s => s.name === 'Computer Science');
  assert.ok(cs);
  assert.ok(ws.chapters[cs.id].includes('Recursion'));
  assert.equal(getChapterConfidence(ws, cs.id, 'Recursion'), 5);
  assert.equal(ws.tasks.find(t => t.localId === 77)?.subtasks[0].completed, true);
  assert.equal(ws.sessions.find(s => s.localId === 88)?.summary, 'Good focus');
  assert.equal(ws.widgets.find(w => w.localId === 99)?.presetTasks.length, 1);
  assert.equal(ws.widgets.filter(w => w.title === 'Focus 25').length, 1);
  assert.equal(ws.presets.find(p => p.localId === 33)?.minutes, 50);
  assert.ok(ws.blockedSites.some(s => s.domain === 'instagram.com' && s.blockedDuringBreak));
  assert.ok(!ws.blockedSites.some(s => s.domain === 'com.instagram.android'));
  assert.equal(ws.settings.theme, 'light');
  assert.equal(ws.settings.defaultShortMinutes, 10);

  // Remote delete propagation removes previously synced widget 99 and task 77
  mergeAndroidSnapshot(ws, {
    tasks: [],
    widgets: [{ localId: 1, title: 'Focus 25', type: 'TIMER', action: 'START_SESSION', icon: 'TIMER', accent: 'INDIGO', size: 'SMALL', mode: 'TIMED', durationMinutes: 25, strictMode: true, progressRange: 'DAYS', sortOrder: 0 }]
  });
  assert.equal(ws.tasks.some(t => t.localId === 77), false);
  assert.equal(ws.widgets.some(w => w.localId === 99), false);
});
