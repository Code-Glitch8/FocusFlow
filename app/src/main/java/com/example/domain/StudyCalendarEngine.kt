package com.example.domain

import com.example.data.local.CalendarEventEntity
import com.example.data.local.RecurringClassEntity
import com.example.data.local.StudyGoalEntity
import java.util.Calendar
import java.util.Locale
import java.util.TimeZone

object StudyCalendarEngine {

    const val SCHOOL_START_DEFAULT_MINUTES = 7 * 60 // 7:00 AM
    const val SCHOOL_END_DEFAULT_MINUTES = 15 * 60 // 3:00 PM
    const val PW_CLASS_START_DEFAULT_MINUTES = 16 * 60 // 4:00 PM
    const val PW_CLASS_SECOND_START_DEFAULT_MINUTES = 17 * 60 + 45 // 5:45 PM
    const val PW_CLASS_THIRD_START_DEFAULT_MINUTES = 19 * 60 + 30 // 7:30 PM
    const val PW_CLASS_END_DEFAULT_MINUTES = 21 * 60 // 9:00 PM

    const val SCHOOL_PRE_BUFFER_MINUTES = 60 // 1h before school (6:00 AM - 7:00 AM)
    const val SCHOOL_POST_BUFFER_MINUTES = 60 // 1h after school (3:00 PM - 4:00 PM)
    const val PW_PRE_BUFFER_MINUTES = 60 // 1h before PW class (3:00 PM - 4:00 PM)
    const val PW_POST_REST_BUFFER_MINUTES = 45 // 45m rest & restart after PW ends at 9:00 PM (until 9:45 PM)

    const val EVENT_TYPE_STUDY = "STUDY"
    const val EVENT_TYPE_PW_CLASS = "PW_CLASS"
    const val EVENT_TYPE_SCHOOL_CLASS = "SCHOOL_CLASS"
    const val EVENT_TYPE_BUFFER = "BUFFER"
    const val EVENT_TYPE_HOLIDAY = "HOLIDAY"
    const val EVENT_TYPE_NATIONAL_HOLIDAY = "NATIONAL_HOLIDAY"
    const val EVENT_TYPE_WEEKLY_HOLIDAY = "WEEKLY_HOLIDAY"

    private val IST: TimeZone
        get() = TimeZone.getTimeZone("Asia/Kolkata")

    data class DayScheduleInfo(
        val dateKey: String,
        val dayStartMs: Long,
        val indianHolidayName: String?,
        val isSunday: Boolean,
        val isUserOffDay: Boolean,
        val isFreeHoliday: Boolean,
        val hasSchoolProtection: Boolean,
        val hasPwProtection: Boolean
    )

    data class DayCellMarker(
        val dateKey: String,
        val hasStudyTasks: Boolean,
        val studyTaskCount: Int,
        val isHolidayOrOff: Boolean,
        val isNationalHoliday: Boolean,
        val holidayLabel: String?,
        val hasProtection: Boolean
    )

    data class ParsedPlanScheduleIntent(
        val offDateKeys: Set<String>,
        val specificStartDateMs: Long?,
        val explicitDayCount: Int?,
        val isOffDayOnlyCommand: Boolean
    )

    // Fixed annual Indian National & Gazetted Holidays (month is 1-based)
    private val fixedIndianHolidays: Map<Pair<Int, Int>, String> = mapOf(
        (1 to 26) to "Republic Day",
        (5 to 1) to "Maharashtra / Labour Day",
        (8 to 15) to "Independence Day",
        (10 to 2) to "Gandhi Jayanti",
        (12 to 25) to "Christmas Day"
    )

    // Variable lunar/gazetted Indian holidays across 2025-2027 (Triple(year, month1Based, day))
    private val datedIndianHolidays: Map<Triple<Int, Int, Int>, String> = mapOf(
        // 2025
        Triple(2025, 2, 26) to "Maha Shivaratri",
        Triple(2025, 3, 14) to "Holi",
        Triple(2025, 3, 31) to "Eid al-Fitr",
        Triple(2025, 4, 6) to "Rama Navami",
        Triple(2025, 4, 10) to "Mahavir Jayanti",
        Triple(2025, 4, 18) to "Good Friday",
        Triple(2025, 5, 12) to "Buddha Purnima",
        Triple(2025, 6, 7) to "Eid al-Adha",
        Triple(2025, 7, 6) to "Muharram",
        Triple(2025, 8, 16) to "Janmashtami",
        Triple(2025, 9, 5) to "Milad-un-Nabi",
        Triple(2025, 10, 20) to "Diwali",
        Triple(2025, 11, 5) to "Guru Nanak Jayanti",
        // 2026
        Triple(2026, 2, 15) to "Maha Shivaratri",
        Triple(2026, 3, 4) to "Holi",
        Triple(2026, 3, 21) to "Eid al-Fitr",
        Triple(2026, 3, 26) to "Rama Navami",
        Triple(2026, 3, 31) to "Mahavir Jayanti",
        Triple(2026, 4, 3) to "Good Friday",
        Triple(2026, 5, 1) to "Buddha Purnima",
        Triple(2026, 5, 27) to "Eid al-Adha",
        Triple(2026, 6, 26) to "Muharram",
        Triple(2026, 8, 26) to "Milad-un-Nabi",
        Triple(2026, 8, 28) to "Raksha Bandhan",
        Triple(2026, 9, 4) to "Janmashtami",
        Triple(2026, 10, 20) to "Dussehra",
        Triple(2026, 11, 8) to "Diwali",
        Triple(2026, 11, 24) to "Guru Nanak Jayanti",
        // 2027
        Triple(2027, 3, 6) to "Maha Shivaratri",
        Triple(2027, 3, 10) to "Eid al-Fitr",
        Triple(2027, 3, 22) to "Holi",
        Triple(2027, 3, 26) to "Good Friday",
        Triple(2027, 4, 15) to "Rama Navami",
        Triple(2027, 4, 19) to "Mahavir Jayanti",
        Triple(2027, 5, 18) to "Eid al-Adha",
        Triple(2027, 5, 20) to "Buddha Purnima",
        Triple(2027, 6, 16) to "Muharram",
        Triple(2027, 8, 25) to "Janmashtami",
        Triple(2027, 10, 10) to "Dussehra",
        Triple(2027, 10, 29) to "Diwali",
        Triple(2027, 11, 14) to "Guru Nanak Jayanti"
    )

    fun getIndianHoliday(year: Int, month1Based: Int, dayOfMonth: Int): String? {
        val fixed = fixedIndianHolidays[month1Based to dayOfMonth]
        val dated = datedIndianHolidays[Triple(year, month1Based, dayOfMonth)]
        return when {
            fixed != null && dated != null && fixed != dated -> "$fixed / $dated"
            fixed != null -> fixed
            else -> dated
        }
    }

    fun getIndianHolidayForMillis(timeMs: Long): String? {
        val cal = Calendar.getInstance(IST).apply { timeInMillis = timeMs }
        return getIndianHoliday(
            year = cal.get(Calendar.YEAR),
            month1Based = cal.get(Calendar.MONTH) + 1,
            dayOfMonth = cal.get(Calendar.DAY_OF_MONTH)
        )
    }

    fun startOfDayMillis(timeMs: Long): Long {
        return Calendar.getInstance(IST).apply {
            timeInMillis = timeMs
            set(Calendar.HOUR_OF_DAY, 0)
            set(Calendar.MINUTE, 0)
            set(Calendar.SECOND, 0)
            set(Calendar.MILLISECOND, 0)
        }.timeInMillis
    }

    fun dateKey(timeMs: Long): String {
        val cal = Calendar.getInstance(IST).apply { timeInMillis = timeMs }
        return String.format(
            Locale.US,
            "%04d-%02d-%02d",
            cal.get(Calendar.YEAR),
            cal.get(Calendar.MONTH) + 1,
            cal.get(Calendar.DAY_OF_MONTH)
        )
    }

    fun inspectDay(
        dateMs: Long,
        events: List<CalendarEventEntity> = emptyList(),
        declaredOffDateKeys: Set<String> = emptySet()
    ): DayScheduleInfo {
        val dayStart = startOfDayMillis(dateMs)
        val dayEnd = dayStart + 86400000L
        val key = dateKey(dayStart)
        val cal = Calendar.getInstance(IST).apply { timeInMillis = dayStart }
        val dayOfWeek = cal.get(Calendar.DAY_OF_WEEK)

        val indianHoliday = getIndianHoliday(
            year = cal.get(Calendar.YEAR),
            month1Based = cal.get(Calendar.MONTH) + 1,
            dayOfMonth = cal.get(Calendar.DAY_OF_MONTH)
        )
        val isSunday = (dayOfWeek == Calendar.SUNDAY)
        val hasHolidayRecord = events.any {
            it.eventType == EVENT_TYPE_HOLIDAY && it.startDateTime in dayStart until dayEnd
        }
        val isUserOffDay = hasHolidayRecord || key in declaredOffDateKeys

        // Indian National Holidays and User Off-Days disable School & PW protection
        val isFreeHoliday = indianHoliday != null || isUserOffDay

        // School: Mon-Fri (except holidays & user off-days) 7:00 AM - 3:00 PM
        val isSchoolWeekday = dayOfWeek in setOf(
            Calendar.MONDAY,
            Calendar.TUESDAY,
            Calendar.WEDNESDAY,
            Calendar.THURSDAY,
            Calendar.FRIDAY
        )
        // PW Classes: Mon-Sat (except holidays & user off-days) 4:00 PM - 9:00 PM
        val isPwWeekday = dayOfWeek in setOf(
            Calendar.MONDAY,
            Calendar.TUESDAY,
            Calendar.WEDNESDAY,
            Calendar.THURSDAY,
            Calendar.FRIDAY,
            Calendar.SATURDAY
        )

        return DayScheduleInfo(
            dateKey = key,
            dayStartMs = dayStart,
            indianHolidayName = indianHoliday,
            isSunday = isSunday,
            isUserOffDay = isUserOffDay,
            isFreeHoliday = isFreeHoliday,
            hasSchoolProtection = !isFreeHoliday && isSchoolWeekday,
            hasPwProtection = !isFreeHoliday && isPwWeekday
        )
    }

    /**
     * Parses natural language holiday/off-day declarations and specific target dates from a study plan prompt.
     * Examples:
     * - "Friday is off and Saturday is a holiday"
     * - "Tomorrow is off, schedule Physics PYQs for 3 days"
     * - "On the 3rd I have to do 30 Physics PYQs"
     * - "Monday and Wednesday are holidays for me"
     */
    fun parseScheduleIntent(
        planText: String,
        nowMs: Long = System.currentTimeMillis()
    ): ParsedPlanScheduleIntent {
        val lower = planText.lowercase(Locale.US)
        val todayStart = startOfDayMillis(nowMs)
        val todayCal = Calendar.getInstance(IST).apply { timeInMillis = todayStart }

        val daysMatch = Regex("""(\d+)\s*(?:days?|d)\b""").find(lower)
        val weeksMatch = Regex("""(\d+)\s*(?:weeks?|wks?)\b""").find(lower)
        val explicitDays = when {
            daysMatch != null -> daysMatch.groupValues[1].toIntOrNull()?.coerceIn(1, 30)
            weeksMatch != null -> ((weeksMatch.groupValues[1].toIntOrNull() ?: 1) * 7).coerceIn(1, 30)
            else -> null
        }

        val offKeys = linkedSetOf<String>()
        val offKeywords = listOf(
            "off", "holiday", "holidays", "leave", "no school", "no class", "no classes",
            "free day", "chutti", "vacation", "break day"
        )
        val clauses = lower.split(Regex("""[,;\n]|\band\s+(?=tomorrow|today|monday|tuesday|wednesday|thursday|friday|saturday|sunday|on\s|\d)"""))

        val weekdayTokens = listOf(
            Calendar.MONDAY to listOf("monday", "mon"),
            Calendar.TUESDAY to listOf("tuesday", "tue", "tues"),
            Calendar.WEDNESDAY to listOf("wednesday", "wed"),
            Calendar.THURSDAY to listOf("thursday", "thu", "thur", "thurs"),
            Calendar.FRIDAY to listOf("friday", "fri"),
            Calendar.SATURDAY to listOf("saturday", "sat"),
            Calendar.SUNDAY to listOf("sunday", "sun")
        )

        val monthMap = mapOf(
            "jan" to 0, "january" to 0,
            "feb" to 1, "february" to 1,
            "mar" to 2, "march" to 2,
            "apr" to 3, "april" to 3,
            "may" to 4,
            "jun" to 5, "june" to 5,
            "jul" to 6, "july" to 6,
            "aug" to 7, "august" to 7,
            "sep" to 8, "sept" to 8, "september" to 8,
            "oct" to 9, "october" to 9,
            "nov" to 10, "november" to 10,
            "dec" to 11, "december" to 11
        )

        fun resolveDayOfMonth(dayNum: Int, explicitMonthIdx: Int?): Long? {
            if (dayNum !in 1..31) return null
            val targetCal = (todayCal.clone() as Calendar)
            if (explicitMonthIdx != null) {
                targetCal.set(Calendar.MONTH, explicitMonthIdx)
                val maxDay = targetCal.getActualMaximum(Calendar.DAY_OF_MONTH)
                targetCal.set(Calendar.DAY_OF_MONTH, dayNum.coerceAtMost(maxDay))
                if (targetCal.timeInMillis < todayStart - 30 * 86400000L) {
                    targetCal.add(Calendar.YEAR, 1)
                }
            } else {
                val maxCur = targetCal.getActualMaximum(Calendar.DAY_OF_MONTH)
                targetCal.set(Calendar.DAY_OF_MONTH, dayNum.coerceAtMost(maxCur))
                // If that day already passed earlier in the current month, advance to next month
                if (targetCal.timeInMillis < todayStart) {
                    targetCal.add(Calendar.MONTH, 1)
                    val maxNext = targetCal.getActualMaximum(Calendar.DAY_OF_MONTH)
                    targetCal.set(Calendar.DAY_OF_MONTH, dayNum.coerceAtMost(maxNext))
                }
            }
            return startOfDayMillis(targetCal.timeInMillis)
        }

        // First scan full text & individual clauses for off-day phrases
        val scanWindowDays = (explicitDays ?: 14).coerceAtLeast(14)
        for (clause in clauses) {
            val hasOffPhrase = offKeywords.any { kw ->
                Regex("""\b${Regex.escape(kw)}\b""").containsMatchIn(clause)
            }
            if (!hasOffPhrase) continue

            if (Regex("""\btoday\b""").containsMatchIn(clause)) {
                offKeys.add(dateKey(todayStart))
            }
            if (Regex("""\btomorrow\b""").containsMatchIn(clause)) {
                offKeys.add(dateKey(todayStart + 86400000L))
            }

            // Explicit weekdays mentioned in off-clause (apply across next 30 days)
            val matchedDaysOfWeek = weekdayTokens.filter { (_, tokens) ->
                tokens.any { t -> Regex("""\b$t\b""").containsMatchIn(clause) }
            }.map { it.first }.toSet()

            if (matchedDaysOfWeek.isNotEmpty()) {
                for (offset in 0..30) {
                    val ms = todayStart + offset * 86400000L
                    val c = Calendar.getInstance(IST).apply { timeInMillis = ms }
                    if (c.get(Calendar.DAY_OF_WEEK) in matchedDaysOfWeek) {
                        offKeys.add(dateKey(ms))
                    }
                }
            }

            // Explicit month + day in off-clause ("dec 5", "5 december", "2nd october")
            val monthDayRegex = Regex("""\b(\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?([a-z]{3,9})\b|\b([a-z]{3,9})\s+(\d{1,2})(?:st|nd|rd|th)?\b""")
            monthDayRegex.findAll(clause).forEach { m ->
                val d1 = m.groupValues[1].toIntOrNull()
                val m1 = monthMap[m.groupValues[2]]
                val m2 = monthMap[m.groupValues[3]]
                val d2 = m.groupValues[4].toIntOrNull()
                val d = d1 ?: d2
                val mo = m1 ?: m2
                if (d != null && mo != null) {
                    resolveDayOfMonth(d, mo)?.let { offKeys.add(dateKey(it)) }
                }
            }

            // Ordinal / numbered day ("on 4th", "15th is off", "5 is holiday")
            Regex("""\b(\d{1,2})(?:st|nd|rd|th)\b|\bon\s+(?:the\s+)?(\d{1,2})\b""").findAll(clause).forEach { m ->
                val d = (m.groupValues[1].ifBlank { m.groupValues[2] }).toIntOrNull()
                if (d != null) {
                    resolveDayOfMonth(d, null)?.let { offKeys.add(dateKey(it)) }
                }
            }

            // Case like "these days are off for me" / "these days are holiday" referencing weekdays mentioned earlier in text
            if (matchedDaysOfWeek.isEmpty() && offKeys.isEmpty() && clause.contains("these days")) {
                val allMatchedDays = weekdayTokens.filter { (_, tokens) ->
                    tokens.any { t -> Regex("""\b$t\b""").containsMatchIn(lower) }
                }.map { it.first }.toSet()
                for (offset in 0 until scanWindowDays) {
                    val ms = todayStart + offset * 86400000L
                    val c = Calendar.getInstance(IST).apply { timeInMillis = ms }
                    if (c.get(Calendar.DAY_OF_WEEK) in allMatchedDays) {
                        offKeys.add(dateKey(ms))
                    }
                }
            }
        }

        // Check specific target date for scheduling e.g. "on the 3rd I have to do PYQs", "on Dec 5", "tomorrow"
        var specificTargetStartMs: Long? = null
        val nonOffClauses = clauses.filterNot { c ->
            offKeywords.any { kw -> Regex("""\b${Regex.escape(kw)}\b""").containsMatchIn(c) }
        }.joinToString(" ")

        if (nonOffClauses.isNotBlank()) {
            val mdRegex = Regex("""\b(\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?([a-z]{3,9})\b|\b([a-z]{3,9})\s+(\d{1,2})(?:st|nd|rd|th)?\b""")
            val mdMatch = mdRegex.find(nonOffClauses)
            if (mdMatch != null) {
                val d = mdMatch.groupValues[1].toIntOrNull() ?: mdMatch.groupValues[4].toIntOrNull()
                val mo = monthMap[mdMatch.groupValues[2]] ?: monthMap[mdMatch.groupValues[3]]
                if (d != null && mo != null) {
                    specificTargetStartMs = resolveDayOfMonth(d, mo)
                }
            }
            if (specificTargetStartMs == null) {
                val ordMatch = Regex("""\bon\s+(?:the\s+)?(\d{1,2})(?:st|nd|rd|th)?\b|\b(\d{1,2})(?:st|nd|rd|th)\b""")
                    .find(nonOffClauses)
                val dayVal = ordMatch?.let { (it.groupValues[1].ifBlank { it.groupValues[2] }).toIntOrNull() }
                if (dayVal != null) {
                    specificTargetStartMs = resolveDayOfMonth(dayVal, null)
                }
            }
            if (specificTargetStartMs == null && Regex("""\btomorrow\b""").containsMatchIn(nonOffClauses)) {
                specificTargetStartMs = todayStart + 86400000L
            }
            if (specificTargetStartMs == null) {
                val targetWeekday = weekdayTokens.firstOrNull { (_, tokens) ->
                    tokens.any { t -> Regex("""\b$t\b""").containsMatchIn(nonOffClauses) }
                }?.first
                if (targetWeekday != null) {
                    for (offset in 0..7) {
                        val ms = todayStart + offset * 86400000L
                        val c = Calendar.getInstance(IST).apply { timeInMillis = ms }
                        if (c.get(Calendar.DAY_OF_WEEK) == targetWeekday) {
                            specificTargetStartMs = ms
                            break
                        }
                    }
                }
            }
        }

        val hasStudyAction = listOf(
            "pyq", "question", "study", "chapter", "revise", "revision", "solve", "practice",
            "math", "physics", "chem", "bio", "mock", "test", "read", "complete", "finish", "do "
        ).any { lower.contains(it) } || Regex("""\d+\s*(?:pyqs?|questions?|qs?|chapters?|hrs?|hours?|mins?|minutes?)""").containsMatchIn(lower)

        val isOffOnly = offKeys.isNotEmpty() && !hasStudyAction

        return ParsedPlanScheduleIntent(
            offDateKeys = offKeys,
            specificStartDateMs = specificTargetStartMs,
            explicitDayCount = explicitDays,
            isOffDayOnlyCommand = isOffOnly
        )
    }

    /**
     * Generates a distributed schedule of study events respecting:
     * - School (7:00 AM - 3:00 PM Mon-Fri) + 1h pre/post buffer (6:00 AM - 4:00 PM)
     * - Three PW Live Classes (4:00 PM, 5:45 PM and 7:30 PM; 90m each) + 1h pre-class buffer (3:00 PM - 4:00 PM) + 45m post-class rest (9:00 PM - 9:45 PM)
     * - Indian National Holidays & User Off-Days (completely free, no protection or buffers)
     * - Existing study events so tasks don't overlap.
     */
    fun distributeGoal(
        goal: StudyGoalEntity,
        recurringClasses: List<RecurringClassEntity>,
        existingEvents: List<CalendarEventEntity>,
        declaredOffDateKeys: Set<String> = emptySet()
    ): List<CalendarEventEntity> {
        val cal = Calendar.getInstance(IST).apply { timeInMillis = startOfDayMillis(goal.startDate) }
        val endStart = startOfDayMillis(goal.endDate)
        val totalDays = (((endStart - cal.timeInMillis) / 86400000L).let { diff ->
            if (diff <= 0L) 1L else diff
        }).coerceIn(1L, 60L).toInt()

        val dailyTarget = (goal.totalTarget / totalDays).coerceAtLeast(1)
        val dailyMinutes = (goal.estimatedTotalMinutes / totalDays).coerceIn(20, 360)

        val generatedEvents = mutableListOf<CalendarEventEntity>()
        var remainingTarget = goal.totalTarget

        for (dayIdx in 0 until totalDays) {
            val dayStart = cal.timeInMillis
            val dayEnd = dayStart + 86400000L
            val status = inspectDay(dayStart, existingEvents + generatedEvents, declaredOffDateKeys)
            val dayExisting = (existingEvents + generatedEvents).filter {
                it.startDateTime in dayStart until dayEnd
            }

            // Build occupied intervals from existing STUDY blocks + School/PW protections + buffers
            val occupied = mutableListOf<Pair<Long, Long>>()
            dayExisting.filter { it.eventType == EVENT_TYPE_STUDY }.forEach {
                occupied.add(it.startDateTime to it.endDateTime)
            }

            if (!status.isFreeHoliday) {
                if (status.hasSchoolProtection) {
                    val schoolBufStart = (SCHOOL_START_DEFAULT_MINUTES - SCHOOL_PRE_BUFFER_MINUTES).coerceAtLeast(0)
                    val schoolBufEnd = (SCHOOL_END_DEFAULT_MINUTES + SCHOOL_POST_BUFFER_MINUTES).coerceAtMost(24 * 60)
                    occupied.add(
                        (dayStart + schoolBufStart * 60000L) to (dayStart + schoolBufEnd * 60000L)
                    )
                }
                if (status.hasPwProtection) {
                    val dayOfWeek = Calendar.getInstance(IST).apply { timeInMillis = dayStart }.get(Calendar.DAY_OF_WEEK)
                    val isoDay = if (dayOfWeek == Calendar.SUNDAY) 7 else dayOfWeek - 1
                    val customActive = recurringClasses.filter {
                        it.enabled && it.daysOfWeek.split(",").mapNotNull { d -> d.trim().toIntOrNull() }.contains(isoDay)
                    }
                    if (customActive.isNotEmpty()) {
                        customActive.forEach { rc ->
                            val pre = (rc.startTimeMinutes - PW_PRE_BUFFER_MINUTES).coerceAtLeast(0)
                            val post = (rc.endTimeMinutes + PW_POST_REST_BUFFER_MINUTES).coerceAtMost(24 * 60)
                            occupied.add(
                                (dayStart + pre * 60000L) to (dayStart + post * 60000L)
                            )
                        }
                    } else {
                        val pwBufStart = (PW_CLASS_START_DEFAULT_MINUTES - PW_PRE_BUFFER_MINUTES).coerceAtLeast(0)
                        val pwBufEnd = (PW_CLASS_END_DEFAULT_MINUTES + PW_POST_REST_BUFFER_MINUTES).coerceAtMost(24 * 60)
                        occupied.add(
                            (dayStart + pwBufStart * 60000L) to (dayStart + pwBufEnd * 60000L)
                        )
                    }
                }
            }

            val postPwStartMin = PW_CLASS_END_DEFAULT_MINUTES + PW_POST_REST_BUFFER_MINUTES // 21:45 (9:45 PM)
            val candidateStartMinutes = when {
                !status.hasSchoolProtection && !status.hasPwProtection -> {
                    // Full free day (National holiday, Sunday, or User off-day): no school/PW buffers
                    listOf(10 * 60, 12 * 60, 14 * 60, 16 * 60 + 30, 19 * 60, postPwStartMin, 8 * 60) +
                        (6 * 60..22 * 60 step 30).toList()
                }
                !status.hasSchoolProtection && status.hasPwProtection -> {
                    // Saturday (PW 4-9 PM + 1h pre 3-4 PM + 45m rest until 9:45 PM)
                    listOf(10 * 60, 11 * 60 + 30, 13 * 60, postPwStartMin, postPwStartMin + 45, 8 * 60 + 30) +
                        (6 * 60..14 * 60 + 45 step 15).toList() +
                        (postPwStartMin..23 * 60 + 30 step 15).toList()
                }
                else -> {
                    // Mon-Fri (School 7a-3p + 1h buf 6a-4p & PW 4-9p + 45m rest until 9:45 PM)
                    listOf(postPwStartMin, postPwStartMin + 45, postPwStartMin + 90, 22 * 60 + 45, 23 * 60 + 15) +
                        (postPwStartMin..23 * 60 + 45 step 15).toList() +
                        (0..5 * 60 step 30).toList()
                }
            }

            var chosenStart: Long? = null
            for (startMin in candidateStartMinutes) {
                val candStart = dayStart + startMin * 60000L
                val candEnd = candStart + dailyMinutes * 60000L
                val overlaps = occupied.any { (occStart, occEnd) ->
                    candStart < occEnd && candEnd > occStart
                }
                if (!overlaps) {
                    chosenStart = candStart
                    break
                }
            }
            val finalStart = chosenStart ?: (dayStart + postPwStartMin * 60000L)

            val studyEnd = finalStart + dailyMinutes * 60000L
            val batchCount = if (dayIdx == totalDays - 1) remainingTarget else dailyTarget
            remainingTarget -= batchCount

            generatedEvents.add(
                CalendarEventEntity(
                    title = "${goal.title} ($batchCount ${goal.unit})",
                    description = "Scheduled study block for ${goal.title}",
                    subjectId = goal.subjectId,
                    eventType = EVENT_TYPE_STUDY,
                    startDateTime = finalStart,
                    endDateTime = studyEnd,
                    durationMinutes = dailyMinutes,
                    isRecurring = false,
                    sourceGoalId = goal.id,
                    priority = 5
                )
            )

            cal.add(Calendar.DAY_OF_MONTH, 1)
        }

        return generatedEvents
    }

    /**
     * Returns the full chronological list of events for a given day, dynamically overlaying
     * Indian National Holidays, School Time (7 AM - 3 PM Mon-Fri except holidays/off-days),
     * and three PW Live Classes (4 PM, 5:45 PM and 7:30 PM; 90 minutes each) Mon-Sat, alongside persisted study & user off-day events.
     */
    fun buildDayDisplayEvents(
        dateMs: Long,
        persistedEvents: List<CalendarEventEntity>,
        pwLectureOneDurationMinutes: Int = 90,
        pwLectureTwoDurationMinutes: Int = 90,
        pwLectureThreeDurationMinutes: Int = 90
    ): List<CalendarEventEntity> {
        val dayStart = startOfDayMillis(dateMs)
        val dayEnd = dayStart + 86400000L
        val status = inspectDay(dayStart, persistedEvents)
        val dayPersisted = persistedEvents.filter { it.startDateTime in dayStart until dayEnd }

        val result = mutableListOf<CalendarEventEntity>()
        val dateSeed = (dayStart / 86400000L)

        // Holiday markers at the top
        if (status.indianHolidayName != null) {
            result.add(
                CalendarEventEntity(
                    id = -(dateSeed * 10L + 1L),
                    title = "${status.indianHolidayName} (India Holiday)",
                    description = "National/Gazetted Holiday · School & PW protection turned off",
                    eventType = EVENT_TYPE_NATIONAL_HOLIDAY,
                    startDateTime = dayStart,
                    endDateTime = dayEnd - 1L,
                    durationMinutes = 24 * 60,
                    isRecurring = true,
                    priority = 20
                )
            )
        }
        dayPersisted.filter { it.eventType == EVENT_TYPE_HOLIDAY }.forEach { offEvent ->
            result.add(offEvent)
        }

        // Persisted user study blocks
        result.addAll(
            dayPersisted
                .filter { it.eventType == EVENT_TYPE_STUDY || it.eventType == "REVISION" || it.eventType == "OTHER" }
        )

        // Protected School block (7:00 AM - 3:00 PM) + 1h pre/post buffers when active
        if (status.hasSchoolProtection) {
            result.add(
                CalendarEventEntity(
                    id = -(dateSeed * 10L + 3L),
                    title = "School Time (Protected)",
                    description = "7:00 AM – 3:00 PM · 1h buffer before & after (6 AM–4 PM blocked)",
                    eventType = EVENT_TYPE_SCHOOL_CLASS,
                    startDateTime = dayStart + SCHOOL_START_DEFAULT_MINUTES * 60000L,
                    endDateTime = dayStart + SCHOOL_END_DEFAULT_MINUTES * 60000L,
                    durationMinutes = SCHOOL_END_DEFAULT_MINUTES - SCHOOL_START_DEFAULT_MINUTES,
                    isRecurring = true,
                    priority = 10
                )
            )
        }

        // Three individually actionable 90-minute PW lecture blocks. Protection
        // remains 3:00 PM–9:45 PM, including the 1-hour pre-class and 45-minute rest buffers.
        if (status.hasPwProtection) {
            result.add(
                CalendarEventEntity(
                    id = -(dateSeed * 10L + 4L),
                    title = "PW Class 1 (Protected)",
                    description = "Lecture 1 · 4:00 PM–5:30 PM. Complete Lecture starts a strict session and opens the PW app. Configured shielded apps remain blocked.",
                    eventType = EVENT_TYPE_PW_CLASS,
                    startDateTime = dayStart + PW_CLASS_START_DEFAULT_MINUTES * 60000L,
                    endDateTime = dayStart + (PW_CLASS_START_DEFAULT_MINUTES + pwLectureOneDurationMinutes.coerceIn(30, 135)) * 60000L,
                    durationMinutes = pwLectureOneDurationMinutes.coerceIn(30, 135),
                    isRecurring = true,
                    priority = 10
                )
            )
            result.add(
                CalendarEventEntity(
                    id = -(dateSeed * 10L + 6L),
                    title = "PW Class 2 (Protected)",
                    description = "Lecture 2 · 5:45 PM–7:15 PM. Complete Lecture starts a strict session and opens the PW app. Configured shielded apps remain blocked.",
                    eventType = EVENT_TYPE_PW_CLASS,
                    startDateTime = dayStart + PW_CLASS_SECOND_START_DEFAULT_MINUTES * 60000L,
                    durationMinutes = pwLectureTwoDurationMinutes.coerceIn(30, 135),
                    endDateTime = dayStart + (PW_CLASS_SECOND_START_DEFAULT_MINUTES + pwLectureTwoDurationMinutes.coerceIn(30, 135)) * 60000L,
                    isRecurring = true,
                    priority = 10
                )
            )
            result.add(
                CalendarEventEntity(
                    id = -(dateSeed * 10L + 7L),
                    title = "PW Class 3 (Protected)",
                    description = "Lecture 3 · 7:30 PM–9:00 PM. Complete Lecture starts a strict session and opens the PW app. Configured shielded apps remain blocked.",
                    eventType = EVENT_TYPE_PW_CLASS,
                    startDateTime = dayStart + PW_CLASS_THIRD_START_DEFAULT_MINUTES * 60000L,
                    durationMinutes = pwLectureThreeDurationMinutes.coerceIn(30, 135),
                    endDateTime = dayStart + (PW_CLASS_THIRD_START_DEFAULT_MINUTES + pwLectureThreeDurationMinutes.coerceIn(30, 135)) * 60000L,
                    isRecurring = true,
                    priority = 10
                )
            )
            // Explicit 45-minute rest & restart buffer after the final class ends at 9:00 PM
            result.add(
                CalendarEventEntity(
                    id = -(dateSeed * 10L + 5L),
                    title = "Rest & Restart Buffer (45m)",
                    description = "Break & recovery after PW class · Tasks resume after 9:45 PM",
                    eventType = EVENT_TYPE_BUFFER,
                    startDateTime = dayStart + PW_CLASS_END_DEFAULT_MINUTES * 60000L,
                    endDateTime = dayStart + (PW_CLASS_END_DEFAULT_MINUTES + PW_POST_REST_BUFFER_MINUTES) * 60000L,
                    durationMinutes = PW_POST_REST_BUFFER_MINUTES,
                    isRecurring = true,
                    priority = 9
                )
            )
        }

        return result.sortedWith(
            compareByDescending<CalendarEventEntity> {
                it.eventType == EVENT_TYPE_NATIONAL_HOLIDAY ||
                    it.eventType == EVENT_TYPE_WEEKLY_HOLIDAY ||
                    it.eventType == EVENT_TYPE_HOLIDAY
            }.thenBy { it.startDateTime }
        )
    }

    /**
     * Computes visual markers (study dot, holiday dot, protected status) for every day in a month.
     */
    fun getMonthDayMarkers(
        year: Int,
        monthZeroBased: Int,
        persistedEvents: List<CalendarEventEntity>
    ): Map<Int, DayCellMarker> {
        val cal = Calendar.getInstance(IST).apply {
            set(Calendar.YEAR, year)
            set(Calendar.MONTH, monthZeroBased)
            set(Calendar.DAY_OF_MONTH, 1)
            set(Calendar.HOUR_OF_DAY, 0)
            set(Calendar.MINUTE, 0)
            set(Calendar.SECOND, 0)
            set(Calendar.MILLISECOND, 0)
        }
        val maxDays = cal.getActualMaximum(Calendar.DAY_OF_MONTH)
        val result = mutableMapOf<Int, DayCellMarker>()
        for (day in 1..maxDays) {
            cal.set(Calendar.DAY_OF_MONTH, day)
            val dayStart = cal.timeInMillis
            val dayEnd = dayStart + 86400000L
            val status = inspectDay(dayStart, persistedEvents)
            val studyCount = persistedEvents.count {
                it.startDateTime in dayStart until dayEnd &&
                    (it.eventType == EVENT_TYPE_STUDY || it.eventType == "REVISION" || it.eventType == "OTHER")
            }
            val label = status.indianHolidayName
                ?: if (status.isUserOffDay) "Off Day"
                else null
            result[day] = DayCellMarker(
                dateKey = status.dateKey,
                hasStudyTasks = studyCount > 0,
                studyTaskCount = studyCount,
                isHolidayOrOff = status.isFreeHoliday,
                isNationalHoliday = status.indianHolidayName != null,
                holidayLabel = label,
                hasProtection = status.hasSchoolProtection || status.hasPwProtection
            )
        }
        return result
    }

    /**
     * Builds the upcoming 30-day agenda combining persisted study/off-day events AND Indian national holidays.
     */
    fun buildUpcomingAgenda(
        nowMs: Long,
        persistedEvents: List<CalendarEventEntity>,
        horizonDays: Int = 35,
        pwLectureOneDurationMinutes: Int = 90,
        pwLectureTwoDurationMinutes: Int = 90,
        pwLectureThreeDurationMinutes: Int = 90
    ): List<CalendarEventEntity> {
        val todayStart = startOfDayMillis(nowMs)
        val upcomingStudyAndOff = persistedEvents.filter {
            it.endDateTime >= todayStart &&
                it.eventType != EVENT_TYPE_PW_CLASS &&
                it.eventType != EVENT_TYPE_SCHOOL_CLASS
        }
        val holidayEvents = (0..horizonDays).mapNotNull { offset ->
            val dayStart = todayStart + offset * 86400000L
            val holidayName = getIndianHolidayForMillis(dayStart)
            holidayName?.let {
                val seed = dayStart / 86400000L
                CalendarEventEntity(
                    id = -(seed * 10L + 1L),
                    title = "$it (India Holiday)",
                    description = "National/Gazetted Holiday · School & PW protection off",
                    eventType = EVENT_TYPE_NATIONAL_HOLIDAY,
                    startDateTime = dayStart,
                    endDateTime = dayStart + 86399000L,
                    durationMinutes = 24 * 60,
                    isRecurring = true,
                    priority = 20
                )
            }
        }
        val protectedClassEvents = (0..horizonDays).flatMap { offset ->
            val dayStart = todayStart + offset * 86400000L
            buildDayDisplayEvents(
                dayStart,
                persistedEvents,
                pwLectureOneDurationMinutes,
                pwLectureTwoDurationMinutes,
                pwLectureThreeDurationMinutes
            ).filter { it.id < 0L && it.eventType in setOf(EVENT_TYPE_SCHOOL_CLASS, EVENT_TYPE_PW_CLASS, EVENT_TYPE_BUFFER) }
        }
        return (upcomingStudyAndOff + holidayEvents + protectedClassEvents)
            .distinctBy { "${it.id}|${it.startDateTime}|${it.eventType}" }
            .sortedBy { it.startDateTime }
    }

    /**
     * Reschedules a calendar event to a future day offset.
     */
    fun rescheduleEvent(event: CalendarEventEntity, daysOffset: Int = 1): CalendarEventEntity {
        val shiftMs = daysOffset * 86400000L
        return event.copy(
            startDateTime = event.startDateTime + shiftMs,
            endDateTime = event.endDateTime + shiftMs,
            status = "RESCHEDULED"
        )
    }

    fun todayDateKey(nowMs: Long = System.currentTimeMillis()): String = dateKey(nowMs)

    fun formatShortDateFromKey(dateKey: String): String {
        val parts = dateKey.split("-")
        if (parts.size != 3) return dateKey
        val year = parts[0].toIntOrNull() ?: return dateKey
        val month1 = parts[1].toIntOrNull() ?: return dateKey
        val day = parts[2].toIntOrNull() ?: return dateKey
        val cal = Calendar.getInstance(IST).apply {
            set(year, month1 - 1, day, 12, 0, 0)
            set(Calendar.MILLISECOND, 0)
        }
        val monthName = cal.getDisplayName(Calendar.MONTH, Calendar.SHORT, Locale.US) ?: parts[1]
        return "$monthName $day"
    }

    fun formatCarryoverSubtitle(taskDateKey: String, todayKey: String): String {
        if (taskDateKey.isBlank()) return "You left this out"
        val parts = todayKey.split("-")
        val yesterdayKey = if (parts.size == 3) {
            val cal = Calendar.getInstance(IST).apply {
                set(parts[0].toInt(), parts[1].toInt() - 1, parts[2].toInt(), 12, 0, 0)
                add(Calendar.DAY_OF_MONTH, -1)
            }
            dateKey(cal.timeInMillis)
        } else ""
        return when (taskDateKey) {
            yesterdayKey -> "You left this out · Yesterday"
            else -> "You left this out · ${formatShortDateFromKey(taskDateKey)}"
        }
    }
}
