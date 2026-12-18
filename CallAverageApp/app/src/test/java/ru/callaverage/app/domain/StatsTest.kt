package ru.callaverage.app.domain

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import ru.callaverage.app.data.CallRecord
import java.time.LocalDateTime
import java.time.ZoneId

class StatsTest {

    private val moscow = ZoneId.of("Europe/Moscow")

    private fun ts(
        year: Int,
        month: Int,
        day: Int,
        hour: Int,
        minute: Int,
        second: Int = 0,
        zone: ZoneId = moscow,
    ): Long = LocalDateTime.of(year, month, day, hour, minute, second)
        .atZone(zone)
        .toInstant()
        .toEpochMilli()

    private fun call(
        id: String,
        whenMs: Long,
        durationSeconds: Long,
    ): CallRecord = CallRecord(
        id = id,
        durationSeconds = durationSeconds,
        timestampMs = whenMs,
        createdAtMs = whenMs,
    )

    @Test
    fun `periods use correct boundaries and averages`() {
        val now = ts(2026, 12, 17, 15, 30) // Thursday
        val calls = listOf(
            call("a", now - 10 * 60_000L, 300), // 15:20 today, in hour
            call("b", now - 59 * 60_000L, 120), // 14:31 today, in hour
            call("c", ts(2026, 12, 17, 14, 30, 0), 60), // exactly hour start -> included
            call("d", ts(2026, 12, 17, 14, 29, 59), 600), // 1 second before hour start
            call("e", ts(2026, 12, 17, 0, 0, 0), 180), // exactly local midnight
            call("f", ts(2026, 12, 16, 23, 59, 59), 600), // yesterday late night
            call("g", ts(2026, 12, 14, 0, 0, 0), 100), // exactly Monday midnight
            call("h", ts(2026, 12, 13, 23, 59, 59), 900), // Sunday of previous week, still December
            call("i", ts(2026, 12, 1, 0, 0, 0), 300), // exactly month start
            call("j", ts(2026, 11, 30, 23, 59, 59), 1000), // previous month
            call("k", ts(2026, 12, 17, 15, 31, 0), 500), // future, must be ignored
            call("l", ts(2026, 12, 17, 15, 29, 30), 60), // today, in hour
        )

        val snapshot = computeStats(calls, now, moscow)

        assertEquals(StatsPeriod.HOUR, snapshot.hour.period)
        assertEquals(4, snapshot.hour.callCount)
        assertEquals(540L, snapshot.hour.totalSeconds)
        assertEquals(135.0, snapshot.hour.averageSeconds!!, 0.0001)

        assertEquals(StatsPeriod.DAY, snapshot.day.period)
        assertEquals(6, snapshot.day.callCount)
        assertEquals(1320L, snapshot.day.totalSeconds)
        assertEquals(220.0, snapshot.day.averageSeconds!!, 0.0001)

        assertEquals(StatsPeriod.WEEK, snapshot.week.period)
        assertEquals(8, snapshot.week.callCount)
        assertEquals(2020L, snapshot.week.totalSeconds)
        assertEquals(252.5, snapshot.week.averageSeconds!!, 0.0001)

        assertEquals(StatsPeriod.MONTH, snapshot.month.period)
        assertEquals(10, snapshot.month.callCount)
        assertEquals(3220L, snapshot.month.totalSeconds)
        assertEquals(322.0, snapshot.month.averageSeconds!!, 0.0001)

        // Indexing helper returns the same values.
        assertEquals(snapshot.hour, snapshot[StatsPeriod.HOUR])
        assertEquals(snapshot.day, snapshot[StatsPeriod.DAY])
        assertEquals(snapshot.week, snapshot[StatsPeriod.WEEK])
        assertEquals(snapshot.month, snapshot[StatsPeriod.MONTH])
    }

    @Test
    fun `empty history yields zero counts and null averages`() {
        val now = ts(2026, 12, 17, 15, 30)
        val snapshot = computeStats(emptyList(), now, moscow)

        StatsPeriod.entries.forEach { period ->
            val stats = snapshot[period]
            assertEquals(period, stats.period)
            assertEquals(0, stats.callCount)
            assertEquals(0L, stats.totalSeconds)
            assertNull(stats.averageSeconds)
            assertFalse(stats.hasCalls)
        }
    }

    @Test
    fun `week can start in previous month while month starts on the first`() {
        // 2026-12-03 is Thursday; the week starts Monday 2026-11-30, the month starts 2026-12-01.
        val now = ts(2026, 12, 3, 10, 0)
        val calls = listOf(
            call("nov30", ts(2026, 11, 30, 12, 0), 200),
            call("dec1", ts(2026, 12, 1, 0, 0), 100),
            call("dec3", ts(2026, 12, 3, 9, 0), 300), // exactly hour start
        )

        val snapshot = computeStats(calls, now, moscow)

        assertEquals(1, snapshot.hour.callCount)
        assertEquals(300.0, snapshot.hour.averageSeconds!!, 0.0001)

        assertEquals(1, snapshot.day.callCount)
        assertEquals(300.0, snapshot.day.averageSeconds!!, 0.0001)

        assertEquals(3, snapshot.week.callCount)
        assertEquals(600L, snapshot.week.totalSeconds)
        assertEquals(200.0, snapshot.week.averageSeconds!!, 0.0001)

        assertEquals(2, snapshot.month.callCount)
        assertEquals(400L, snapshot.month.totalSeconds)
        assertEquals(200.0, snapshot.month.averageSeconds!!, 0.0001)
    }

    @Test
    fun `day boundary respects the provided timezone`() {
        val utc = ZoneId.of("UTC")
        val now = ts(2026, 12, 17, 23, 30, 0, utc)
        // 20:00 UTC is 23:00 in Moscow on Dec 17, but still 20:00 on Dec 17 in UTC.
        val callAt = ts(2026, 12, 17, 20, 0, 0, utc)
        val calls = listOf(call("x", callAt, 100))

        val inUtc = computeStats(calls, now, utc)
        assertEquals(1, inUtc.day.callCount)
        assertEquals(1, inUtc.week.callCount)
        assertEquals(1, inUtc.month.callCount)

        // In Moscow the local time of `now` is already Dec 18, so the Dec 17 23:00 call is yesterday.
        val inMoscow = computeStats(calls, now, moscow)
        assertEquals(0, inMoscow.day.callCount)
        assertNull(inMoscow.day.averageSeconds)
        assertEquals(1, inMoscow.week.callCount)
        assertEquals(1, inMoscow.month.callCount)
    }

    @Test
    fun `single call average equals its duration`() {
        val now = ts(2026, 12, 17, 15, 30)
        val call = call("only", now - 5 * 60_000L, 123)
        val snapshot = computeStats(listOf(call), now, moscow)

        assertEquals(1, snapshot.hour.callCount)
        assertEquals(123.0, snapshot.hour.averageSeconds!!, 0.0001)
        assertEquals(1, snapshot.day.callCount)
        assertEquals(1, snapshot.week.callCount)
        assertEquals(1, snapshot.month.callCount)
        assertTrue(snapshot.month.hasCalls)
    }
}
