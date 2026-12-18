package ru.callaverage.app.domain

/** Longest call that can be logged: 23:59:59. */
const val MAX_CALL_SECONDS: Long = 23L * 3600L + 59L * 60L + 59L

sealed interface DurationParseResult {
    data object Empty : DurationParseResult
    data class Valid(val seconds: Long) : DurationParseResult
    data class Invalid(val message: String) : DurationParseResult
}

/**
 * Parses the duration typed on the built-in keypad.
 *
 * - `15`    -> 15 minutes
 * - `5:32`  -> 5 minutes 32 seconds (trailing seconds are taken literally: `5:3` -> 5m 3s)
 * - `1:05:32` -> 1 hour 5 minutes 32 seconds
 */
object DurationParser {

    const val ERROR_TOO_LONG = "Максимум 23:59:59"
    const val ERROR_SECONDS = "Секунды: 0–59"
    const val ERROR_MINUTES = "Минуты: 0–59"
    const val ERROR_ZERO = "Нужно больше 0"
    const val ERROR_NUMBER = "Слишком большое число"
    const val ERROR_SYMBOLS = "Только цифры и двоеточие"
    const val ERROR_COLONS = "Слишком много двоеточий"

    private const val MAX_MINUTES = MAX_CALL_SECONDS / 60 // 1439

    fun parse(raw: String): DurationParseResult {
        val input = raw.trim()
        if (input.isEmpty()) return DurationParseResult.Empty

        if (input.any { !it.isAsciiDigit() && it != ':' }) {
            return DurationParseResult.Invalid(ERROR_SYMBOLS)
        }

        val parts = input.split(':')
        if (parts.size > 3) return DurationParseResult.Invalid(ERROR_COLONS)

        val totalSeconds: Long = when (parts.size) {
            1 -> {
                val minutes = parts[0].toLongOrNull() ?: return DurationParseResult.Invalid(ERROR_NUMBER)
                if (minutes > MAX_MINUTES) return DurationParseResult.Invalid(ERROR_TOO_LONG)
                minutes * 60L
            }

            2 -> {
                val minutes = parsePart(parts[0]) ?: return DurationParseResult.Invalid(ERROR_NUMBER)
                val seconds = parsePart(parts[1]) ?: return DurationParseResult.Invalid(ERROR_NUMBER)
                if (seconds > 59L) return DurationParseResult.Invalid(ERROR_SECONDS)
                if (minutes > MAX_MINUTES) return DurationParseResult.Invalid(ERROR_TOO_LONG)
                minutes * 60L + seconds
            }

            else -> {
                val hours = parsePart(parts[0]) ?: return DurationParseResult.Invalid(ERROR_NUMBER)
                val minutes = parsePart(parts[1]) ?: return DurationParseResult.Invalid(ERROR_NUMBER)
                val seconds = parsePart(parts[2]) ?: return DurationParseResult.Invalid(ERROR_NUMBER)
                if (hours > 23L) return DurationParseResult.Invalid(ERROR_TOO_LONG)
                if (minutes > 59L) return DurationParseResult.Invalid(ERROR_MINUTES)
                if (seconds > 59L) return DurationParseResult.Invalid(ERROR_SECONDS)
                hours * 3600L + minutes * 60L + seconds
            }
        }

        if (totalSeconds <= 0L) return DurationParseResult.Invalid(ERROR_ZERO)
        if (totalSeconds > MAX_CALL_SECONDS) return DurationParseResult.Invalid(ERROR_TOO_LONG)
        return DurationParseResult.Valid(totalSeconds)
    }

    private fun parsePart(part: String): Long? = if (part.isEmpty()) 0L else part.toLongOrNull()
}

sealed interface DurationInputAction {
    data class Digit(val value: Char) : DurationInputAction
    data object Colon : DurationInputAction
    data object Backspace : DurationInputAction
}

/**
 * State transitions for the custom duration keypad. Kept separate from Compose so it can be
 * covered by plain unit tests.
 */
object DurationInputReducer {

    const val MAX_LENGTH = 8 // e.g. 23:59:59

    fun reduce(current: String, action: DurationInputAction): String = when (action) {
        is DurationInputAction.Digit -> when {
            !action.value.isAsciiDigit() || current.length >= MAX_LENGTH -> current
            // Replace redundant leading zeros instead of filling the field with "00000000".
            current.isNotEmpty() && current.all { it == '0' } -> action.value.toString()
            else -> current + action.value
        }

        DurationInputAction.Colon -> when {
            current.isEmpty() -> "0:"
            current.length >= MAX_LENGTH -> current
            current.endsWith(':') -> current
            current.count { it == ':' } >= 2 -> current
            else -> "$current:"
        }

        DurationInputAction.Backspace -> current.dropLast(1)
    }
}

internal fun Char.isAsciiDigit(): Boolean = this in '0'..'9'
