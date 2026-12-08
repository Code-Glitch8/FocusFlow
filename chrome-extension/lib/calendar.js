import { makeId, todayKey } from "./store.js";

const FIXED = {
  "01-26": "Republic Day", "05-01": "Labour Day", "08-15": "Independence Day",
  "10-02": "Gandhi Jayanti", "12-25": "Christmas Day"
};
const DATED = {
  "2026-02-15": "Maha Shivaratri", "2026-03-04": "Holi", "2026-03-21": "Eid al-Fitr", "2026-03-26": "Rama Navami", "2026-03-31": "Mahavir Jayanti", "2026-04-03": "Good Friday", "2026-05-01": "Buddha Purnima", "2026-05-27": "Eid al-Adha", "2026-06-26": "Muharram", "2026-08-26": "Milad-un-Nabi", "2026-08-28": "Raksha Bandhan", "2026-09-04": "Janmashtami", "2026-10-20": "Dussehra", "2026-11-08": "Diwali", "2026-11-24": "Guru Nanak Jayanti",
  "2027-03-06": "Maha Shivaratri", "2027-03-10": "Eid al-Fitr", "2027-03-22": "Holi", "2027-03-26": "Good Friday", "2027-04-15": "Rama Navami", "2027-04-19": "Mahavir Jayanti", "2027-05-18": "Eid al-Adha", "2027-05-20": "Buddha Purnima", "2027-06-16": "Muharram", "2027-08-25": "Janmashtami", "2027-10-10": "Dussehra", "2027-10-29": "Diwali", "2027-11-14": "Guru Nanak Jayanti"
};

export function indianHoliday(key) {
  const [, , month, day] = key.match(/^(\d{4})-(\d{2})-(\d{2})$/) || [];
  if (!month) return null;
  return DATED[key] || FIXED[`${month}-${day}`] || null;
}

export function dateFromKey(key) {
  const [y,m,d] = key.split("-").map(Number);
  return new Date(Date.UTC(y, m - 1, d, 6, 30, 0, 0)); // noon Asia/Kolkata
}

export function dateAtTime(key, hour = 9, minute = 0) {
  const [year, month, day] = key.split("-").map(Number);
  // Convert a wall-clock time in Asia/Kolkata to its UTC epoch representation.
  return new Date(Date.UTC(year, month - 1, day, hour, minute) - 330 * 60000);
}

export function dateKey(date) {
  const parts = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kolkata", year: "numeric", month: "2-digit", day: "2-digit" }).formatToParts(date);
  const values = Object.fromEntries(parts.map(p => [p.type, p.value]));
  return `${values.year}-${values.month}-${values.day}`;
}

export function buildMonth(date = new Date(), timeZone = "Asia/Kolkata") {
  const parts = new Intl.DateTimeFormat("en-CA", { timeZone, year: "numeric", month: "2-digit", day: "2-digit" }).formatToParts(date);
  const values = Object.fromEntries(parts.map(p => [p.type, p.value]));
  const year = Number(values.year), monthIndex = Number(values.month) - 1;
  const first = new Date(Date.UTC(year, monthIndex, 1, 6, 30));
  const start = new Date(first);
  start.setUTCDate(1 - first.getUTCDay());
  return Array.from({ length: 42 }, (_, i) => {
    const day = new Date(start);
    day.setUTCDate(start.getUTCDate() + i);
    const key = dateKey(day);
    return { key, day: day.getUTCDate(), inMonth: day.getUTCMonth() === monthIndex, holiday: indianHoliday(key), isToday: key === todayKey(timeZone) };
  });
}

export function suggestedSchoolPwEvents(key) {
  const date = dateFromKey(key);
  const weekday = date.getUTCDay(); // 0 Sunday in Asia/Kolkata noon representation
  const holiday = indianHoliday(key);
  if (weekday === 0 || holiday) return [];
  const result = [];
  if (weekday >= 1 && weekday <= 5) {
    result.push({ id: `school_${key}`, title: "School", eventType: "SCHOOL_CLASS", startDateTime: date.getTime() + (7*60 - 12*60)*60000, endDateTime: date.getTime() + (15*60 - 12*60)*60000, durationMinutes: 480, generated: true });
  }
  if (weekday >= 1 && weekday <= 6) {
    result.push({ id: `pw_${key}`, title: "PW Live Class", eventType: "PW_CLASS", startDateTime: date.getTime() + 4*3600000, endDateTime: date.getTime() + 8*3600000 + 30*60000, durationMinutes: 270, generated: true });
  }
  return result;
}

export function distributeGoal(goal, startDate, daysOff = []) {
  const off = new Set(daysOff);
  const candidates = [];
  const cursor = dateFromKey(startDate);
  while (candidates.length < 90 && candidates.length + off.size < 120) {
    const key = dateKey(cursor);
    if (!off.has(key) && cursor.getUTCDay() !== 0 && !indianHoliday(key)) candidates.push(key);
    cursor.setUTCDate(cursor.getUTCDate() + 1);
    if (cursor.getTime() > dateFromKey(startDate).getTime() + 370*86400000) break;
  }
  const daily = Math.max(1, Number(goal.dailyTarget || Math.ceil(Number(goal.totalTarget || 1) / Math.max(1,candidates.length))));
  let remaining = Math.max(0, Number(goal.totalTarget || 1) - Number(goal.completedTarget || 0));
  const plan = [];
  for (const key of candidates) {
    if (remaining <= 0) break;
    const count = Math.min(daily, remaining);
    remaining -= count;
    // Android's PW timetable runs until 8:30 PM with a 45-minute rest buffer.
    // Place generated personal study blocks after that buffer rather than over a class.
    const start = dateAtTime(key, 21, 30).getTime();
    plan.push({ id: makeId("event"), title: `${goal.title}: ${count} ${goal.unit || "questions"}`, eventType: "STUDY", startDateTime: start, endDateTime: start + 45*60000, durationMinutes: 45, status: "PENDING", goalId: goal.id });
  }
  return plan;
}

export function parsePlanInstructions(text) {
  const offDays = [];
  const offDayNames = { sunday: 0, monday: 1, tuesday: 2, wednesday: 3, thursday: 4, friday: 5, saturday: 6 };
  const isOff = /\b(?:off|holiday|day off|no class|rest day)\b/i.test(text);
  if (isOff) {
    const weekdayMatch = text.match(/\b(sunday|monday|tuesday|wednesday|thursday|friday|saturday)\b/i);
    if (weekdayMatch) {
      const target = offDayNames[weekdayMatch[1].toLowerCase()];
      const start = dateFromKey(todayKey("Asia/Kolkata"));
      for (let i = 0; i < 14; i++) {
        const d = new Date(start);
        d.setUTCDate(start.getUTCDate() + i);
        if (d.getUTCDay() === target) offDays.push(dateKey(d));
      }
    }
  }
  const workload = text.match(/(?:complete|finish|solve|do)\s+(\d+)\s+([a-z ]+?)\s+in\s+(\d+)\s+days?/i);
  return { offDays, workload: workload ? { totalTarget: Number(workload[1]), unit: workload[2].trim(), days: Number(workload[3]) } : null };
}
