package com.example.nativebridge

import org.junit.Assert.assertEquals
import org.junit.Test
import java.time.LocalDate
import java.time.ZoneId

class DigitalLimitsStoreLogicTest {
    private val ist = ZoneId.of("Asia/Kolkata")

    @Test
    fun dailyDateKeyUsesIndiaLocalMidnightBoundary() {
        val beforeMidnight = LocalDate.of(2026, 12, 11).atTime(23, 59, 59)
            .atZone(ist).toInstant().toEpochMilli()
        val afterMidnight = LocalDate.of(2026, 12, 12).atStartOfDay(ist)
            .toInstant().toEpochMilli()
        assertEquals("2026-12-11", DigitalLimitsStore.todayKey(beforeMidnight))
        assertEquals("2026-12-12", DigitalLimitsStore.todayKey(afterMidnight))
    }

    @Test
    fun dailyDateKeyUsesIndiaDayEvenWhenUtcDateDiffers() {
        val utcEveningBeforeIndiaMidnight = java.time.Instant.parse("2026-12-12T18:29:59Z").toEpochMilli()
        val utcEveningAtIndiaMidnight = java.time.Instant.parse("2026-12-12T18:30:00Z").toEpochMilli()
        assertEquals("2026-12-12", DigitalLimitsStore.todayKey(utcEveningBeforeIndiaMidnight))
        assertEquals("2026-12-13", DigitalLimitsStore.todayKey(utcEveningAtIndiaMidnight))
    }
}
