package ru.callaverage.app.domain

import ru.callaverage.app.data.CallRecord
import java.time.DayOfWeek
import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.temporal.TemporalAdjusters

enum class StatsPeriod(val title: String, val description: String) {
    HOUR("За час", "Средняя длительность звонков за последние 60 минут."),
    DAY("За день", "Средняя длительность звонков за сегодня — с 00:00."),
    WEEK("За неделю", "Средняя длительность звонков с понедельника текущей недели."),
    MONTH("За месяц", "Средняя длительность звонков с 1-го числа текущего месяца."),
}

data class PeriodStats(
    val period: StatsPeriod,
    val callCount: Int,
    val totalSeconds: Long,
    val averageSeconds: Double?,
) {
    val hasCalls: Boolean get() = callCount > 0
}

data class StatsSnapshot(
    val hour: PeriodStats,
    val day: PeriodStats,
    val week: PeriodStats,
    val month: PeriodStats,
) {
    operator fun get(period: StatsPeriod): PeriodStats = when (period) {
        StatsPeriod.HOUR -> hour
        StatsPeriod.DAY -> day
        StatsPeriod.WEEK -> week
        StatsPeriod.MONTH -> month
    }
}

/**
 * Computes average call duration for the four periods. Every period ends at [nowMs]:
 * - HOUR  — rolling last 60 minutes;
 * - DAY   — since local midnight today;
 * - WEEK  — since Monday 00:00 of the current local week;
 * - MONTH — since the 1st of the current local month.
 *
 * Future-dated records are ignored. Records are counted in every period whose window contains
 * their timestamp, so the periods are independent of each other.
 */
fun computeStats(calls: List<CallRecord>, nowMs: Long, zone: ZoneId): StatsSnapshot {
    val nowInstant = Instant.ofEpochMilli(nowMs)
    val today = nowInstant.atZone(zone).toLocalDate()

    val hourStart = nowMs - 3_600_000L
    val dayStart = startOfDay(today, zone)
    val weekStart = startOfDay(
        today.with(TemporalAdjusters.previousOrSame(DayOfWeek.MONDAY)),
        zone,
    )
    val monthStart = startOfDay(today.withDayOfMonth(1), zone)

    fun stats(period: StatsPeriod, startMs: Long): PeriodStats {
        var count = 0
        var total = 0L
        for (call in calls) {
            if (call.timestampMs in startMs..nowMs) {
                count++
                total += call.durationSeconds
            }
        }
        return PeriodStats(
            period = period,
            callCount = count,
            totalSeconds = total,
            averageSeconds = if (count == 0) null else total.toDouble() / count.toDouble(),
        )
    }

    return StatsSnapshot(
        hour = stats(StatsPeriod.HOUR, hourStart),
        day = stats(StatsPeriod.DAY, dayStart),
        week = stats(StatsPeriod.WEEK, weekStart),
        month = stats(StatsPeriod.MONTH, monthStart),
    )
}

private fun startOfDay(date: LocalDate, zone: ZoneId): Long =
    date.atStartOfDay(zone).toInstant().toEpochMilli()
