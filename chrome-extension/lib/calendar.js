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
  const [, , month, day] = String(key || "").match(/^(\d{4})-(\d{2})-(\d{2})$/) || [];
  if (!month) return null;
  return DATED[key] || FIXED[`${month}-${day}`] || null;
}

export function dateFromKey(key) {
  const [y, m, d] = key.split("-").map(Number);
  return new Date(Date.UTC(y, m - 1, d, 6, 30, 0, 0)); // noon Asia/Kolkata
}

export function dateAtTime(key, hour = 9, minute = 0) {
  const [year, month, day] = key.split("-").map(Number);
  return new Date(Date.UTC(year, month - 1, day, hour, minute) - 330 * 60000);
}

export function dateKey(date) {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: "Asia/Kolkata", year: "numeric", month: "2-digit", day: "2-digit"
  }).formatToParts(date);
  const values = Object.fromEntries(parts.map(p => [p.type, p.value]));
  return `${values.year}-${values.month}-${values.day}`;
}

export function addDaysKey(key, delta) {
  const d = dateFromKey(key);
  d.setUTCDate(d.getUTCDate() + delta);
  return dateKey(d);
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

export function suggestedSchoolPwEvents(key, existingEvents = []) {
  const holidayEvent = existingEvents.some(e => e.eventType === "HOLIDAY" && dateKey(new Date(e.startDateTime)) === key);
  if (holidayEvent) return [];
  const date = dateFromKey(key);
  const weekday = date.getUTCDay(); // 0 Sunday in Asia/Kolkata noon representation
  const holiday = indianHoliday(key);
  if (weekday === 0 || holiday) return [];
  const result = [];
  if (weekday >= 1 && weekday <= 5) {
    result.push({
      id: `school_${key}`,
      title: "School",
      eventType: "SCHOOL_CLASS",
      startDateTime: dateAtTime(key, 7, 0).getTime(),
      endDateTime: dateAtTime(key, 15, 0).getTime(),
      durationMinutes: 480,
      generated: true
    });
  }
  if (weekday >= 1 && weekday <= 6) {
    result.push(
      {
        id: `pw_1_${key}`,
        title: "PW Class 1",
        eventType: "PW_CLASS",
        startDateTime: dateAtTime(key, 16, 0).getTime(),
        endDateTime: dateAtTime(key, 18, 0).getTime(),
        durationMinutes: 120,
        generated: true
      },
      {
        id: `pw_2_${key}`,
        title: "PW Class 2",
        eventType: "PW_CLASS",
        startDateTime: dateAtTime(key, 18, 15).getTime(),
        endDateTime: dateAtTime(key, 20, 30).getTime(),
        durationMinutes: 135,
        generated: true
      }
    );
  }
  return result;
}

/**
 * Returns true if the requested slot [startMs, endMs] violates Android's scheduling buffers:
 * - School/PW classes have a 60-minute buffer around classes; specifically PW ends at 20:30 with a
 *   45-minute rest buffer (earliest post-PW start = 21:15).
 * - Avoids overlapping any personal event on that day as well.
 */
export function isSlotConflict(key, startMs, endMs, existingEvents = []) {
  const classEvents = existingEvents.filter(e =>
    dateKey(new Date(e.startDateTime)) === key && (e.eventType === "SCHOOL_CLASS" || e.eventType === "PW_CLASS")
  );
  const classes = classEvents.length ? classEvents : suggestedSchoolPwEvents(key, existingEvents);

  for (const cls of classes) {
    const preBuffer = 60 * 60000;
    const postBuffer = cls.eventType === "PW_CLASS" ? 45 * 60000 : 60 * 60000;
    if (startMs < cls.endDateTime + postBuffer && endMs > cls.startDateTime - preBuffer) {
      return true;
    }
  }
  for (const ev of existingEvents) {
    if (dateKey(new Date(ev.startDateTime)) !== key || ev.eventType === "HOLIDAY") continue;
    if (startMs < ev.endDateTime && endMs > ev.startDateTime) return true;
  }
  return false;
}

export function findFreeStudySlot(key, durationMinutes = 45, existingEvents = []) {
  // Prefer after PW 45-min rest buffer (21:15), then mornings/afternoons if that date has no school/PW.
  const classes = suggestedSchoolPwEvents(key, existingEvents);
  const candidateStarts = classes.length
    ? [[21, 15], [22, 0], [5, 0]]
    : [[10, 0], [11, 30], [15, 0], [17, 0], [21, 15]];
  for (const [hour, minute] of candidateStarts) {
    const start = dateAtTime(key, hour, minute).getTime();
    const end = start + durationMinutes * 60000;
    if (!isSlotConflict(key, start, end, existingEvents)) {
      return { start, end };
    }
  }
  const fallbackStart = dateAtTime(key, 21, 15).getTime();
  return { start: fallbackStart, end: fallbackStart + durationMinutes * 60000 };
}

export function distributeGoal(goal, startDate, daysOff = [], existingEvents = []) {
  const off = new Set(daysOff);
  const holidayDates = new Set(
    existingEvents.filter(e => e.eventType === "HOLIDAY").map(e => dateKey(new Date(e.startDateTime)))
  );
  const candidates = [];
  const cursor = dateFromKey(startDate);
  while (candidates.length < 90 && candidates.length + off.size < 120) {
    const key = dateKey(cursor);
    if (!off.has(key) && !holidayDates.has(key) && cursor.getUTCDay() !== 0 && !indianHoliday(key)) {
      candidates.push(key);
    }
    cursor.setUTCDate(cursor.getUTCDate() + 1);
    if (cursor.getTime() > dateFromKey(startDate).getTime() + 370 * 86400000) break;
  }
  const daily = Math.max(1, Number(goal.dailyTarget || Math.ceil(Number(goal.totalTarget || 1) / Math.max(1, candidates.length))));
  let remaining = Math.max(0, Number(goal.totalTarget || 1) - Number(goal.completedTarget || 0));
  const plan = [];
  for (const key of candidates) {
    if (remaining <= 0) break;
    const count = Math.min(daily, remaining);
    remaining -= count;
    // PW classes finish at 20:30 followed by a 45-minute rest buffer (earliest slot = 21:15 IST).
    const slot = findFreeStudySlot(key, 45, [...existingEvents, ...plan]);
    plan.push({
      id: makeId("event"),
      title: `${goal.title}: ${count} ${goal.unit || "questions"}`,
      eventType: "STUDY",
      startDateTime: slot.start,
      endDateTime: slot.end,
      durationMinutes: 45,
      status: "PENDING",
      description: "",
      goalId: goal.id
    });
  }
  return plan;
}

export function parsePlanInstructions(text, timeZone = "Asia/Kolkata") {
  const raw = String(text || "");
  const offDays = new Set();
  const offDayNames = { sunday: 0, monday: 1, tuesday: 2, wednesday: 3, thursday: 4, friday: 5, saturday: 6 };
  const today = todayKey(timeZone);
  const isOff = /\b(?:off|holiday|day off|no class|rest day|free day)\b/i.test(raw);
  if (isOff) {
    if (/\btoday\b/i.test(raw)) offDays.add(today);
    if (/\btomorrow\b/i.test(raw)) offDays.add(addDaysKey(today, 1));
    const weekdayMatch = raw.match(/\b(sunday|monday|tuesday|wednesday|thursday|friday|saturday)\b/i);
    if (weekdayMatch) {
      const target = offDayNames[weekdayMatch[1].toLowerCase()];
      const start = dateFromKey(today);
      for (let i = 0; i < 14; i++) {
        const d = new Date(start);
        d.setUTCDate(start.getUTCDate() + i);
        if (d.getUTCDay() === target) offDays.add(dateKey(d));
      }
    }
    const ordinalMatch = raw.match(/\bon\s+(?:the\s+)?(\d{1,2})(?:st|nd|rd|th)?\b/i);
    if (ordinalMatch) {
      const targetDay = Number(ordinalMatch[1]);
      if (targetDay >= 1 && targetDay <= 31) {
        const [y, m, dNow] = today.split("-").map(Number);
        const targetMonth = targetDay < dNow ? m + 1 : m;
        const year = targetMonth > 12 ? y + 1 : y;
        const month = targetMonth > 12 ? 1 : targetMonth;
        offDays.add(`${year}-${String(month).padStart(2, "0")}-${String(targetDay).padStart(2, "0")}`);
      }
    }
  }
  const workload = raw.match(/(?:complete|finish|solve|do)\s+(\d+)\s+([a-z ]+?)\s+in\s+(\d+)\s+days?/i);
  const rescheduleTomorrow = /\b(?:reschedule|move|shift|postpone)\b.*\btomorrow\b/i.test(raw);
  return {
    offDays: [...offDays],
    rescheduleTomorrow,
    workload: workload ? { totalTarget: Number(workload[1]), unit: workload[2].trim(), days: Number(workload[3]) } : null
  };
}
