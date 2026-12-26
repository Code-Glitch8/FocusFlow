package com.example

import com.example.ai.FreeLlmApiDefaults
import com.example.ai.OpenAiCompatHelper
import com.example.data.SeedData
import com.example.data.local.AllowedAppEntity
import com.example.data.local.BlockedAppEntity
import com.example.data.local.BreakConfigEntity
import com.example.data.local.ChapterEntity
import com.example.data.local.FocusSessionEntity
import com.example.data.local.StudyGoalEntity
import com.example.data.local.StudyTaskEntity
import com.example.data.local.SubjectEntity
import com.example.domain.AiGrounding
import com.example.domain.BlockPolicy
import com.example.domain.EarnedBreakCalculator
import com.example.domain.SessionClock
import com.example.domain.StudyCalendarEngine
import com.example.domain.StudyPlanParser
import com.example.domain.YouTubeUiClassifier
import com.example.model.AiProviderProfile
import com.example.model.AiProviderType
import com.example.model.AppCategory
import com.example.model.AppSettings
import com.example.model.FocusMode
import com.example.model.SessionStatus
import com.example.model.ShortsMode
import com.example.model.SubjectPlan
import com.example.model.YouTubeScreenKind
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class FocusFlowLogicTest {

    @Test
    fun sessionClock_tracksFocusAndBreaksAccurately() {
        val start = 1_000_000L
        val session = FocusSessionEntity(
            id = 1L,
            label = "Math",
            mode = FocusMode.TIMED,
            status = SessionStatus.ACTIVE,
            plannedDurationMinutes = 25,
            startedAt = start,
            breakMsCompleted = 60_000L,
            breakStartedAt = start + 600_000L,
            breakEndsAt = start + 900_000L
        )
        val duringBreak = SessionClock.computeSnapshot(session, start + 720_000L)
        assertTrue(duringBreak.isOnBreak)
        assertEquals(180_000L, duringBreak.breakElapsedMs)
        assertEquals(540_000L, duringBreak.focusElapsedMs)
        assertEquals(180_000L, duringBreak.breakRemainingMs)

        val afterBreak = SessionClock.computeSnapshot(session, start + 1_200_000L)
        assertFalse(afterBreak.isOnBreak)
        assertEquals(360_000L, afterBreak.breakElapsedMs)
        assertEquals(840_000L, afterBreak.focusElapsedMs)
    }

    @Test
    fun earnedBreaks_prefersLongBreakOnSharedMultiple() {
        val cfg = BreakConfigEntity(
            id = 1,
            enabled = true,
            tasksForShortBreak = 1,
            shortBreakMinutes = 5,
            tasksForLongBreak = 3,
            longBreakMinutes = 15
        )
        val snap = EarnedBreakCalculator.compute(completedTasks = 3, shortBreaksUsed = 1, longBreaksUsed = 0, config = cfg)
        assertEquals(2, snap.shortEarned)
        assertEquals(1, snap.longEarned)
        assertEquals(1, snap.shortAvailable)
        assertEquals(1, snap.longAvailable)
    }

    @Test
    fun blockPolicy_enforcesYoutubeAndAllowlistCorrectly() {
        val settings = AppSettings(blockYoutubeApp = true, blockYoutubeAppDuringBreaks = false, blockAllExceptAllowed = true)
        val blocked = listOf(BlockedAppEntity("com.instagram.android", "Instagram", AppCategory.SOCIAL, blockedDuringBreak = true))
        val allowed = listOf(AllowedAppEntity("com.android.chrome", "Chrome", AppCategory.CUSTOM))

        assertTrue(BlockPolicy.evaluateApp(BlockPolicy.YOUTUBE_PACKAGE, "YouTube", true, false, settings, blocked, allowed).shouldBlock)
        assertFalse(BlockPolicy.evaluateApp(BlockPolicy.YOUTUBE_PACKAGE, "YouTube", true, true, settings, blocked, allowed).shouldBlock)
        assertTrue(BlockPolicy.evaluateApp("com.instagram.android", "Instagram", true, true, settings, blocked, allowed).shouldBlock)
        assertFalse(BlockPolicy.evaluateApp("com.android.chrome", "Chrome", true, false, settings, blocked, allowed).shouldBlock)
        assertFalse(BlockPolicy.evaluateApp("com.android.dialer", "Dialer", true, false, settings, blocked, allowed).shouldBlock)
        assertTrue(BlockPolicy.shouldBlockYoutubeShorts(ShortsMode.ALWAYS, sessionActive = false, onBreak = false))

        // Strict mode must NEVER block home screen launchers or system essentials (prevents infinite lock loop)
        assertFalse(BlockPolicy.evaluateApp("com.google.android.apps.nexuslauncher", "Pixel Launcher", true, false, settings, blocked, allowed).shouldBlock)
        assertFalse(BlockPolicy.evaluateApp("com.android.launcher3", "Launcher3", true, false, settings, blocked, allowed).shouldBlock)
        assertFalse(BlockPolicy.evaluateApp("com.sec.android.app.launcher", "One UI Home", true, false, settings, blocked, allowed).shouldBlock)
        assertFalse(BlockPolicy.evaluateApp("com.android.systemui", "System UI", true, false, settings, blocked, allowed).shouldBlock)
        assertFalse(BlockPolicy.evaluateApp("android", "Android System", true, false, settings, blocked, allowed).shouldBlock)
        assertFalse(BlockPolicy.evaluateApp("com.google.android.inputmethod.latin", "Gboard", true, false, settings, blocked, allowed).shouldBlock)
    }

    @Test
    fun youtubeClassifier_identifiesShortsHomeAndVideo() {
        val shortsNode = com.example.model.UiNode(
            viewId = "com.google.android.youtube:id/reel_recycler",
            children = listOf(com.example.model.UiNode(contentDescription = "Shorts", selected = true))
        )
        val shorts = YouTubeUiClassifier.classify(shortsNode)
        assertEquals(YouTubeScreenKind.SHORTS_PLAYER, shorts.kind)

        val homeNode = com.example.model.UiNode(
            viewId = "com.google.android.youtube:id/pane_fragment_container",
            children = listOf(com.example.model.UiNode(contentDescription = "Home", selected = true))
        )
        val home = YouTubeUiClassifier.classify(homeNode)
        assertEquals(YouTubeScreenKind.HOME_FEED, home.kind)

        val videoNode = com.example.model.UiNode(
            viewId = "com.google.android.youtube:id/watch_player",
            children = listOf(com.example.model.UiNode(contentDescription = "Video player"))
        )
        val video = YouTubeUiClassifier.classify(videoNode)
        assertEquals(YouTubeScreenKind.REGULAR_YOUTUBE, video.kind)
    }

    @Test
    fun studyPlanParser_extractsSubjectsChaptersAndDurations() {
        val subjects = SeedData.BUILT_IN_SUBJECTS.mapIndexed { idx, name -> SubjectEntity(idx + 1L, name, true, idx) }
        val chapters = listOf(
            ChapterEntity(1L, 1L, "Complex Numbers and Quadratic Equations", 0),
            ChapterEntity(2L, 3L, "Thermodynamics", 0)
        )
        val plans = listOf(SubjectPlan(1L, "Mathematics", listOf(1L), "Complex Numbers and Quadratic Equations"))
        val tasks = StudyPlanParser.parseLocal(
            rawPlan = "I am doing quadratic equations, solving 20 questions for math and revising thermodynamics for chemistry",
            subjectPlans = plans,
            subjects = subjects,
            chapters = chapters
        )
        assertEquals(2, tasks.size)
        assertEquals(40, tasks[0].estimatedMinutes)
        assertEquals(1L, tasks[0].chapterId)
        assertEquals(3L, tasks[1].subjectId)
        assertEquals(20, tasks[1].estimatedMinutes)

        val implicitTasks = StudyPlanParser.parseLocal(
            rawPlan = "I am studying maths doing quadratic equations",
            subjectPlans = emptyList(),
            subjects = subjects,
            chapters = chapters
        )
        assertEquals(1, implicitTasks.size)
        assertFalse(StudyPlanParser.hasExplicitDuration("I am studying maths doing quadratic equations"))
        assertEquals(1L, implicitTasks[0].subjectId)
        assertEquals(1L, implicitTasks[0].chapterId)
        assertEquals(30, implicitTasks[0].estimatedMinutes)

        assertTrue(StudyPlanParser.hasExplicitDuration("I am studying for 30 minutes"))
        assertTrue(StudyPlanParser.hasExplicitDuration("I am studying for thirty minutes"))
        assertTrue(StudyPlanParser.hasExplicitDuration("study half an hour"))
        assertEquals(30, StudyPlanParser.estimateMinutes("I am studying for thirty minutes"))
        assertEquals(30, StudyPlanParser.estimateMinutes("I am studying for 30 minutes"))
        assertEquals(30, StudyPlanParser.estimateMinutes("I am studying maths doing this is"))

        assertTrue(AiGrounding.numbersMatchFacts("You focused for 40 minutes and finished 2 tasks.", "Focus time: 40 minutes, Tasks completed: 2 of 2"))
        assertFalse(AiGrounding.numbersMatchFacts("You focused for 95 minutes today.", "Focus time: 40 minutes"))
    }

    @Test
    fun pwCalendarCreatesThreeConfigurableStrictLectureBlocksInIst() {
        val tz = java.util.TimeZone.getTimeZone("Asia/Kolkata")
        val monday = java.util.Calendar.getInstance(tz).apply {
            set(2026, java.util.Calendar.DECEMBER, 21, 0, 0, 0)
            set(java.util.Calendar.MILLISECOND, 0)
        }.timeInMillis

        val dayEvents = StudyCalendarEngine.buildDayDisplayEvents(
            dateMs = monday,
            persistedEvents = emptyList(),
            pwLectureOneDurationMinutes = 90,
            pwLectureTwoDurationMinutes = 90,
            pwLectureThreeDurationMinutes = 90
        )
        val lectures = dayEvents.filter { it.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS }
        assertEquals(3, lectures.size)
        assertEquals("PW Class 1 (Protected)", lectures[0].title)
        assertEquals("PW Class 2 (Protected)", lectures[1].title)
        assertEquals("PW Class 3 (Protected)", lectures[2].title)
        assertTrue(lectures.all { it.durationMinutes == 90 })

        fun istMinuteOfDay(ms: Long): Int {
            val c = java.util.Calendar.getInstance(tz).apply { timeInMillis = ms }
            return c.get(java.util.Calendar.HOUR_OF_DAY) * 60 + c.get(java.util.Calendar.MINUTE)
        }
        assertEquals(16 * 60, istMinuteOfDay(lectures[0].startDateTime))
        assertEquals(17 * 60 + 30, istMinuteOfDay(lectures[0].endDateTime))
        assertEquals(17 * 60 + 45, istMinuteOfDay(lectures[1].startDateTime))
        assertEquals(19 * 60 + 15, istMinuteOfDay(lectures[1].endDateTime))
        assertEquals(19 * 60 + 30, istMinuteOfDay(lectures[2].startDateTime))
        assertEquals(21 * 60, istMinuteOfDay(lectures[2].endDateTime))

        val agendaLectures = StudyCalendarEngine.buildUpcomingAgenda(
            nowMs = monday,
            persistedEvents = emptyList(),
            horizonDays = 0,
            pwLectureOneDurationMinutes = 90,
            pwLectureTwoDurationMinutes = 90,
            pwLectureThreeDurationMinutes = 90
        ).filter { it.eventType == StudyCalendarEngine.EVENT_TYPE_PW_CLASS }
        assertEquals(3, agendaLectures.size)
    }

    @Test
    fun studyCalendarEngine_protectsTuesdayAndRespectsIndianHolidaysAndOffDays() {
        val tz = java.util.TimeZone.getTimeZone("Asia/Kolkata")
        val startCal = java.util.Calendar.getInstance(tz).apply {
            set(2026, java.util.Calendar.DECEMBER, 21, 0, 0, 0) // Monday Dec 21 .. Sunday Dec 27 (includes Tue Dec 22 & Fri Dec 25 Christmas)
            set(java.util.Calendar.MILLISECOND, 0)
        }
        val startMs = startCal.timeInMillis
        val endMs = startMs + 7 * 86400000L

        val goal = StudyGoalEntity(
            id = 10L,
            title = "Physics PYQs",
            totalTarget = 140,
            unit = "PYQs",
            dailyTarget = 20,
            startDate = startMs,
            endDate = endMs,
            estimatedTotalMinutes = 7 * 60
        )

        val studyEvents = StudyCalendarEngine.distributeGoal(goal, emptyList(), emptyList())
        assertEquals(7, studyEvents.size)

        // Check Tuesday Dec 22, 2026: normal weekday -> BOTH School (7am-3pm) and PW (4pm-9pm) protected
        val tuesdayMs = startMs + 1 * 86400000L
        val tuesdayInfo = StudyCalendarEngine.inspectDay(tuesdayMs)
        assertTrue(tuesdayInfo.hasSchoolProtection)
        assertTrue(tuesdayInfo.hasPwProtection)
        assertFalse(tuesdayInfo.isFreeHoliday)

        // Check Friday Dec 25, 2026 (Christmas Day): National Holiday -> NO school & NO PW protection
        val christmasMs = startMs + 4 * 86400000L
        val christmasInfo = StudyCalendarEngine.inspectDay(christmasMs)
        assertEquals("Christmas Day", christmasInfo.indianHolidayName)
        assertFalse(christmasInfo.hasSchoolProtection)
        assertFalse(christmasInfo.hasPwProtection)

        // Check Gandhi Jayanti Oct 2, 2026 (Friday): National Holiday -> NO school & NO PW protection
        val oct2Cal = java.util.Calendar.getInstance(tz).apply {
            set(2026, java.util.Calendar.OCTOBER, 2, 0, 0, 0)
            set(java.util.Calendar.MILLISECOND, 0)
        }
        val oct2Info = StudyCalendarEngine.inspectDay(oct2Cal.timeInMillis)
        assertEquals("Gandhi Jayanti", oct2Info.indianHolidayName)
        assertFalse(oct2Info.hasSchoolProtection)
        assertFalse(oct2Info.hasPwProtection)

        // Check Monday Dec 21, 2026: BOTH School (7am-3pm) and PW (4pm-9pm) protected
        val monInfo = StudyCalendarEngine.inspectDay(startMs)
        assertTrue(monInfo.hasSchoolProtection)
        assertTrue(monInfo.hasPwProtection)

        // Check Saturday Dec 26, 2026: NO School, PW only (4pm-9pm)
        val satInfo = StudyCalendarEngine.inspectDay(startMs + 5 * 86400000L)
        assertFalse(satInfo.hasSchoolProtection)
        assertTrue(satInfo.hasPwProtection)

        // Study events NEVER overlap School (7a-3p + 1h buffers 6a-4p) or PW (4p-8:30p + 1h pre 3-4p + 45m rest until 9:45 PM)
        studyEvents.forEach { ev ->
            val info = StudyCalendarEngine.inspectDay(ev.startDateTime)
            val evCal = java.util.Calendar.getInstance(tz).apply { timeInMillis = ev.startDateTime }
            val startMin = evCal.get(java.util.Calendar.HOUR_OF_DAY) * 60 + evCal.get(java.util.Calendar.MINUTE)
            val endMin = startMin + ev.durationMinutes
            if (info.hasSchoolProtection) {
                val bufStart = StudyCalendarEngine.SCHOOL_START_DEFAULT_MINUTES - StudyCalendarEngine.SCHOOL_PRE_BUFFER_MINUTES
                val bufEnd = StudyCalendarEngine.SCHOOL_END_DEFAULT_MINUTES + StudyCalendarEngine.SCHOOL_POST_BUFFER_MINUTES
                val overlapsSchoolBuffer = startMin < bufEnd && endMin > bufStart
                assertFalse("Study event overlaps School + 1h buffer ($startMin..$endMin)", overlapsSchoolBuffer)
            }
            if (info.hasPwProtection) {
                val bufStart = StudyCalendarEngine.PW_CLASS_START_DEFAULT_MINUTES - StudyCalendarEngine.PW_PRE_BUFFER_MINUTES
                val bufEnd = StudyCalendarEngine.PW_CLASS_END_DEFAULT_MINUTES + StudyCalendarEngine.PW_POST_REST_BUFFER_MINUTES
                val overlapsPwBuffer = startMin < bufEnd && endMin > bufStart
                assertFalse("Study event overlaps PW + 1h pre / 45m post rest buffer ($startMin..$endMin)", overlapsPwBuffer)
            }
        }

        // User-declared holiday/off-day strips School & PW protection automatically
        val dec21Cal = java.util.Calendar.getInstance(tz).apply {
            set(2026, java.util.Calendar.DECEMBER, 2, 0, 0, 0) // Wed Dec 2, 2026
            set(java.util.Calendar.MILLISECOND, 0)
        }
        val wedMs = dec21Cal.timeInMillis
        val parsedOff = StudyCalendarEngine.parseScheduleIntent("Friday is off and Thursday is a holiday", wedMs)
        assertTrue(parsedOff.offDateKeys.contains("2026-12-03")) // Thursday Dec 3
        assertTrue(parsedOff.offDateKeys.contains("2026-12-04")) // Friday Dec 4
        assertTrue(parsedOff.isOffDayOnlyCommand)

        val offDayInfo = StudyCalendarEngine.inspectDay(
            dateMs = wedMs + 2 * 86400000L, // Friday Dec 4
            declaredOffDateKeys = parsedOff.offDateKeys
        )
        assertTrue(offDayInfo.isUserOffDay)
        assertFalse(offDayInfo.hasSchoolProtection)
        assertFalse(offDayInfo.hasPwProtection)

        // Specific target date "on the 3rd I have to do PYQs" resolves to Dec 3, 2026
        val pyqIntent = StudyCalendarEngine.parseScheduleIntent("On the 3rd I have to do 25 Physics PYQs", wedMs)
        assertEquals("2026-12-03", StudyCalendarEngine.dateKey(pyqIntent.specificStartDateMs!!))
        assertFalse(pyqIntent.isOffDayOnlyCommand)

        // Reschedule shifts by 1 day and marks RESCHEDULED
        val rescheduled = StudyCalendarEngine.rescheduleEvent(studyEvents.first(), daysOffset = 1)
        assertEquals("RESCHEDULED", rescheduled.status)
        assertEquals(studyEvents.first().startDateTime + 86400000L, rescheduled.startDateTime)
    }

    @Test
    fun openAiCompatHelper_supportsFreeLlmApiDefaultsAndNormalization() {
        val blankProfile = AiProviderProfile(
            id = "f1",
            name = "FreeLLMAPI",
            type = AiProviderType.FREE_LLM_API
        )
        assertEquals(FreeLlmApiDefaults.DEFAULT_BASE_URL, OpenAiCompatHelper.resolveBaseUrl(blankProfile))
        assertEquals("auto", OpenAiCompatHelper.resolveModel(blankProfile))
        assertFalse(OpenAiCompatHelper.requiresApiKey(AiProviderType.FREE_LLM_API))
        assertTrue(OpenAiCompatHelper.requiresApiKey(AiProviderType.OPENAI))

        val hostOnlyProfile = blankProfile.copy(baseUrl = "http://localhost:3001/", model = "auto:fast")
        assertEquals("http://localhost:3001/v1", OpenAiCompatHelper.resolveBaseUrl(hostOnlyProfile))
        assertEquals("auto:fast", OpenAiCompatHelper.resolveModel(hostOnlyProfile))

        val fullEndpointProfile = blankProfile.copy(baseUrl = "https://gateway.example.com/v1/chat/completions/")
        assertEquals("https://gateway.example.com/v1", OpenAiCompatHelper.resolveBaseUrl(fullEndpointProfile))
    }

    @Test
    fun dailyTodo_parserOptionalDurationAndCarryoverSubtitle_workCorrectly() {
        val subjects = SeedData.BUILT_IN_SUBJECTS.mapIndexed { idx, name -> SubjectEntity(idx + 1L, name, true, idx) }
        val chapters = listOf(ChapterEntity(1L, 1L, "Quadratic Equations", 0))

        val todos = StudyPlanParser.parseDailyTodos(
            rawPlan = "Pack lab manual, solve 20 math PYQs, revise organic chemistry for 45 minutes and call mentor",
            subjects = subjects,
            chapters = chapters
        )
        assertEquals(4, todos.size)
        assertNull(todos[0].estimatedMinutes) // "Pack lab manual" has no time mentioned
        assertEquals(40, todos[1].estimatedMinutes) // 20 PYQs -> 40m
        assertEquals(45, todos[2].estimatedMinutes) // explicit 45 minutes
        assertNull(todos[3].estimatedMinutes) // "call mentor" has no time mentioned

        val taskWithKey = StudyTaskEntity(
            title = "Carryover task",
            estimatedMinutes = null,
            scheduledDateKey = "2026-12-03",
            createdAt = 1796284800000L
        )
        assertEquals("2026-12-03", taskWithKey.effectiveDateKey())

        assertEquals(
            "You left this out · Yesterday",
            StudyCalendarEngine.formatCarryoverSubtitle("2026-12-03", "2026-12-04")
        )
        assertEquals(
            "You left this out · Dec 1",
            StudyCalendarEngine.formatCarryoverSubtitle("2026-12-01", "2026-12-04")
        )
        assertEquals(
            "You left this out",
            StudyCalendarEngine.formatCarryoverSubtitle("", "2026-12-04")
        )
    }
}
