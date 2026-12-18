package ru.callaverage.app.domain

import org.junit.Assert.assertEquals
import org.junit.Test
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.ZoneId

class FormattingTest {

    private val zone = ZoneId.of("Europe/Moscow")

    @Test
    fun `russian plural for calls`() {
        assertEquals("0 звонков", callsCountLabel(0))
        assertEquals("1 звонок", callsCountLabel(1))
        assertEquals("2 звонка", callsCountLabel(2))
        assertEquals("3 звонка", callsCountLabel(3))
        assertEquals("4 звонка", callsCountLabel(4))
        assertEquals("5 звонков", callsCountLabel(5))
        assertEquals("11 звонков", callsCountLabel(11))
        assertEquals("12 звонков", callsCountLabel(12))
        assertEquals("14 звонков", callsCountLabel(14))
        assertEquals("21 звонок", callsCountLabel(21))
        assertEquals("22 звонка", callsCountLabel(22))
        assertEquals("24 звонка", callsCountLabel(24))
        assertEquals("25 звонков", callsCountLabel(25))
        assertEquals("101 звонок", callsCountLabel(101))
        assertEquals("111 звонков", callsCountLabel(111))
    }

    @Test
    fun `exact duration format`() {
        assertEquals("0 с", formatExact(0))
        assertEquals("45 с", formatExact(45))
        assertEquals("1 мин", formatExact(60))
        assertEquals("1 мин 30 с", formatExact(90))
        assertEquals("5 мин 32 с", formatExact(332))
        assertEquals("1 ч", formatExact(3600))
        assertEquals("1 ч 32 с", formatExact(3632))
        assertEquals("1 ч 5 мин 32 с", formatExact(3932))
        assertEquals("0 с", formatExact(-10))
    }

    @Test
    fun `short duration format for cards`() {
        assertEquals("0 с", formatShort(0))
        assertEquals("59 с", formatShort(59))
        assertEquals("5 мин", formatShort(300))
        assertEquals("5 мин 32 с", formatShort(332))
        assertEquals("1 ч", formatShort(3600))
        assertEquals("1 ч 32 с", formatShort(3632))
        assertEquals("1 ч 5 мин", formatShort(3932))
        assertEquals("23 ч 59 мин", formatShort(86_399))
    }

    @Test
    fun `average rounds to nearest second`() {
        assertEquals("5 мин 32 с", formatAverage(332.4))
        assertEquals("5 мин 33 с", formatAverage(332.5))
        assertEquals("1 мин", formatAverage(59.6))
        assertEquals("1 ч", formatAverage(3599.6))
        assertEquals("1 ч 5 мин", formatAverage(3932.6))
    }

    @Test
    fun `compact total drops seconds under an hour`() {
        assertEquals("0 с", formatTotalCompact(0))
        assertEquals("45 с", formatTotalCompact(45))
        assertEquals("1 мин", formatTotalCompact(90))
        assertEquals("5 мин", formatTotalCompact(332))
        assertEquals("1 ч", formatTotalCompact(3600))
        assertEquals("1 ч 1 мин", formatTotalCompact(3661))
        assertEquals("2 ч 15 мин", formatTotalCompact(8100))
    }

    @Test
    fun `spoken duration uses correct cases`() {
        assertEquals("0 секунд", spokenDuration(0))
        assertEquals("1 секунда", spokenDuration(1))
        assertEquals("2 секунды", spokenDuration(2))
        assertEquals("5 секунд", spokenDuration(5))
        assertEquals("1 минута", spokenDuration(60))
        assertEquals("5 минут 32 секунды", spokenDuration(332))
        assertEquals("1 час", spokenDuration(3600))
        assertEquals("2 часа", spokenDuration(7200))
        assertEquals("5 часов", spokenDuration(18_000))
        assertEquals("1 час 1 минута 1 секунда", spokenDuration(3661))
    }

    @Test
    fun `today line is capitalized and in russian`() {
        val now = LocalDateTime.of(2026, 12, 17, 15, 30).atZone(zone).toInstant().toEpochMilli()
        assertEquals("Четверг, 17 декабря", formatTodayLine(now, zone))
        assertEquals("15:30", formatClock(now, zone))
    }

    @Test
    fun `day headers`() {
        val today = LocalDate.of(2026, 12, 17)
        assertEquals("Сегодня", formatDayHeader(today, today))
        assertEquals("Вчера", formatDayHeader(today.minusDays(1), today))
        assertEquals("14 декабря", formatDayHeader(LocalDate.of(2026, 12, 14), today))
        assertEquals("31 декабря 2025", formatDayHeader(LocalDate.of(2025, 12, 31), today))
        assertEquals("17 декабря 2026", formatFullDate(today))
        assertEquals("1 января 2027", formatFullDate(LocalDate.of(2027, 1, 1)))
    }

    @Test
    fun `timestamp chip label`() {
        val now = LocalDateTime.of(2026, 12, 17, 15, 30).atZone(zone).toInstant().toEpochMilli()
        val todayEarlier = LocalDateTime.of(2026, 12, 17, 14, 5).atZone(zone).toInstant().toEpochMilli()
        val yesterday = LocalDateTime.of(2026, 12, 16, 9, 5).atZone(zone).toInstant().toEpochMilli()
        val sameYear = LocalDateTime.of(2026, 12, 5, 10, 0).atZone(zone).toInstant().toEpochMilli()
        val previousYear = LocalDateTime.of(2025, 12, 31, 10, 0).atZone(zone).toInstant().toEpochMilli()

        assertEquals("Сегодня, 14:05", formatTimestampChip(todayEarlier, now, zone))
        assertEquals("Вчера, 09:05", formatTimestampChip(yesterday, now, zone))
        assertEquals("5 дек, 10:00", formatTimestampChip(sameYear, now, zone))
        assertEquals("31 дек 2025, 10:00", formatTimestampChip(previousYear, now, zone))
    }
}
