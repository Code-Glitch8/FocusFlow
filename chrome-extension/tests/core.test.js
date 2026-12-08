import test from 'node:test';
import assert from 'node:assert/strict';
import { todayKey } from '../lib/store.js';
import { parseStudyPlan, computeSession, computeEarnedBreaks, computeStats } from '../lib/domain.js';
import { dateAtTime, dateFromKey, dateKey, buildMonth, indianHoliday, suggestedSchoolPwEvents, distributeGoal } from '../lib/calendar.js';
import { isWebsiteBlocked, domainMatches } from '../lib/shield.js';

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

test('school and PW timetable is generated in IST', () => {
  const monday = suggestedSchoolPwEvents('2026-12-07');
  assert.equal(monday.length, 2);
  assert.equal(istTime(monday[0].startDateTime), '07:00');
  assert.equal(istTime(monday[0].endDateTime), '15:00');
  assert.equal(istTime(monday[1].startDateTime), '16:00');
  assert.equal(istTime(monday[1].endDateTime), '20:30');
  assert.deepEqual(suggestedSchoolPwEvents('2026-12-06'), []);
});

test('goal distribution skips Sundays and schedules after the PW rest buffer', () => {
  const plan = distributeGoal({ title: 'Physics PYQs', totalTarget: 30, completedTarget: 0, dailyTarget: 15, unit: 'PYQs' }, '2026-12-07');
  assert.equal(plan.length, 2);
  assert.ok(plan.every(event => istTime(event.startDateTime) === '21:30'));
  assert.deepEqual(plan.map(event => dateKey(new Date(event.startDateTime))), ['2026-12-07', '2026-12-08']);
});

test('local study plan parser grounds subject, chapter and stated duration', () => {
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

test('statistics report completed focus time and a qualifying day streak', () => {
  const now = dateAtTime('2026-12-08', 12, 0);
  const workspace = {
    settings: { timezone: 'Asia/Kolkata' },
    sessions: [
      { id: 'a', status: 'COMPLETED', startedAt: dateAtTime('2026-12-07', 8, 0).getTime(), endedAt: dateAtTime('2026-12-07', 9, 15).getTime(), breakMsCompleted: 0 },
      { id: 'b', status: 'COMPLETED', startedAt: dateAtTime('2026-12-08', 8, 0).getTime(), endedAt: dateAtTime('2026-12-08', 9, 0).getTime(), breakMsCompleted: 0 }
    ], tasks: []
  };
  const stats = computeStats(workspace, now);
  assert.equal(stats.todayFocusMinutes, 60);
  assert.equal(stats.totalFocusMinutes, 135);
  assert.equal(stats.streakDays, 2);
});
