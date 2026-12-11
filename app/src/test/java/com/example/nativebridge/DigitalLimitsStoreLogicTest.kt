package com.example.nativebridge

import org.junit.Assert.assertEquals
import org.junit.Test

class DigitalLimitsStoreLogicTest {
    @Test
    fun dailyDateKeyUsesLocalDateBoundary() {
        val beforeMidnight = java.time.LocalDate.of(2026, 12, 11).atTime(23, 59)
            .atZone(java.time.ZoneId.systemDefault()).toInstant().toEpochMilli()
        val afterMidnight = java.time.LocalDate.of(2026, 12, 12).atStartOfDay(java.time.ZoneId.systemDefault())
            .toInstant().toEpochMilli()
        assertEquals("2026-12-11", DigitalLimitsStore.todayKey(beforeMidnight))
        assertEquals("2026-12-12", DigitalLimitsStore.todayKey(afterMidnight))
    }
}
