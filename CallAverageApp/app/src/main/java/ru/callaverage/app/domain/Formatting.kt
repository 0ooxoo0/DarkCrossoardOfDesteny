package ru.callaverage.app.domain

import java.time.Instant
import java.time.LocalDate
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale
import kotlin.math.abs
import kotlin.math.roundToLong

private val RU_LOCALE: Locale = Locale.forLanguageTag("ru")

private val CLOCK_FORMATTER: DateTimeFormatter = DateTimeFormatter.ofPattern("HH:mm", RU_LOCALE)
private val DAY_MONTH_FORMATTER: DateTimeFormatter = DateTimeFormatter.ofPattern("d MMMM", RU_LOCALE)
private val DAY_MONTH_SHORT_FORMATTER: DateTimeFormatter = DateTimeFormatter.ofPattern("d MMM", RU_LOCALE)
private val WEEKDAY_DAY_MONTH_FORMATTER: DateTimeFormatter = DateTimeFormatter.ofPattern("EEEE, d MMMM", RU_LOCALE)

fun pluralRu(count: Long, one: String, few: String, many: String): String {
    val n = abs(count) % 100
    if (n in 11..14) return many
    return when (n % 10) {
        1L -> one
        2L, 3L, 4L -> few
        else -> many
    }
}

fun callsCountLabel(count: Int): String =
    "$count ${pluralRu(count.toLong(), "звонок", "звонка", "звонков")}"

/**
 * Natural Russian duration with all non-zero parts, e.g. `1 ч 5 мин 32 с`, `5 мин`, `45 с`.
 * Used in history rows, input preview and confirmation messages.
 */
fun formatExact(totalSeconds: Long): String {
    val s = totalSeconds.coerceAtLeast(0L)
    if (s == 0L) return "0 с"
    val h = s / 3600L
    val m = (s % 3600L) / 60L
    val sec = s % 60L
    return buildList {
        if (h > 0L) add("$h ч")
        if (m > 0L) add("$m мин")
        if (sec > 0L) add("$sec с")
    }.joinToString(" ")
}

/**
 * Compact value for the four statistics cards. Keeps seconds for calls under an hour and for
 * hour-plus durations without minutes; drops seconds only for multi-part hour values to stay
 * on one line ("1 ч 5 мин").
 */
fun formatShort(totalSeconds: Long): String {
    val s = totalSeconds.coerceAtLeast(0L)
    if (s == 0L) return "0 с"
    val h = s / 3600L
    val m = (s % 3600L) / 60L
    val sec = s % 60L
    return buildList {
        if (h > 0L) {
            add("$h ч")
            if (m > 0L) add("$m мин")
            if (m == 0L && sec > 0L) add("$sec с")
        } else {
            if (m > 0L) add("$m мин")
            if (sec > 0L) add("$sec с")
        }
    }.joinToString(" ")
}

fun formatAverage(averageSeconds: Double): String =
    formatShort(averageSeconds.roundToLong().coerceAtLeast(0L))

/** Short total for the caption under a card value: `22 мин`, `2 ч 15 мин`, `45 с`. */
fun formatTotalCompact(totalSeconds: Long): String {
    val s = totalSeconds.coerceAtLeast(0L)
    val h = s / 3600L
    val m = (s % 3600L) / 60L
    return when {
        h > 0L -> if (m > 0L) "$h ч $m мин" else "$h ч"
        m > 0L -> "$m мин"
        s > 0L -> "$s с"
        else -> "0 с"
    }
}

/** Fully spelled duration for screen readers, e.g. "5 минут 32 секунды". */
fun spokenDuration(totalSeconds: Long): String {
    val s = totalSeconds.coerceAtLeast(0L)
    if (s == 0L) return "0 секунд"
    val h = s / 3600L
    val m = (s % 3600L) / 60L
    val sec = s % 60L
    return buildList {
        if (h > 0L) add("$h ${pluralRu(h, "час", "часа", "часов")}")
        if (m > 0L) add("$m ${pluralRu(m, "минута", "минуты", "минут")}")
        if (sec > 0L) add("$sec ${pluralRu(sec, "секунда", "секунды", "секунд")}")
    }.joinToString(" ")
}

fun formatClock(timestampMs: Long, zone: ZoneId): String =
    CLOCK_FORMATTER.format(Instant.ofEpochMilli(timestampMs).atZone(zone))

/** "Четверг, 17 декабря" — the subtitle in the app header. */
fun formatTodayLine(nowMs: Long, zone: ZoneId): String {
    val text = WEEKDAY_DAY_MONTH_FORMATTER.format(Instant.ofEpochMilli(nowMs).atZone(zone))
    return text.replaceFirstChar { ch -> if (ch.isLowerCase()) ch.titlecase(RU_LOCALE) else ch.toString() }
}

/** Big headline in the date picker, e.g. "17 декабря 2026". */
fun formatFullDate(date: LocalDate): String = "${DAY_MONTH_FORMATTER.format(date)} ${date.year}"

/** Group header for the history list: "Сегодня", "Вчера", "14 декабря" or with a year. */
fun formatDayHeader(date: LocalDate, today: LocalDate): String = when (date) {
    today -> "Сегодня"
    today.minusDays(1) -> "Вчера"
    else -> {
        val base = DAY_MONTH_FORMATTER.format(date)
        if (date.year == today.year) base else "$base ${date.year}"
    }
}

/** Label for the timestamp chip in the input dock. */
fun formatTimestampChip(timestampMs: Long, nowMs: Long, zone: ZoneId): String {
    val moment = Instant.ofEpochMilli(timestampMs).atZone(zone)
    val date = moment.toLocalDate()
    val today = Instant.ofEpochMilli(nowMs).atZone(zone).toLocalDate()
    val time = CLOCK_FORMATTER.format(moment)
    val dateLabel = when (date) {
        today -> "Сегодня"
        today.minusDays(1) -> "Вчера"
        else -> {
            val shortDate = DAY_MONTH_SHORT_FORMATTER.format(date).removeSuffix(".")
            if (date.year == today.year) shortDate else "$shortDate ${date.year}"
        }
    }
    return "$dateLabel, $time"
}
