package ru.callaverage.app.domain

import org.junit.Assert.assertEquals
import org.junit.Test

class DurationParserTest {

    private fun seconds(raw: String): Long {
        val result = DurationParser.parse(raw)
        assertEquals("Expected valid input for '$raw', got $result", DurationParseResult.Valid::class.java, result.javaClass)
        return (result as DurationParseResult.Valid).seconds
    }

    private fun invalid(raw: String): String {
        val result = DurationParser.parse(raw)
        assertEquals("Expected invalid input for '$raw', got $result", DurationParseResult.Invalid::class.java, result.javaClass)
        return (result as DurationParseResult.Invalid).message
    }

    @Test
    fun `empty input is empty`() {
        assertEquals(DurationParseResult.Empty, DurationParser.parse(""))
        assertEquals(DurationParseResult.Empty, DurationParser.parse("   "))
    }

    @Test
    fun `digits only are minutes`() {
        assertEquals(15 * 60L, seconds("15"))
        assertEquals(5 * 60L, seconds("05"))
        assertEquals(0L + 1 * 60L, seconds("1"))
        assertEquals(1439 * 60L, seconds("1439"))
        assertEquals(24 * 60L, seconds("24"))
        assertEquals(90 * 60L, seconds("90"))
    }

    @Test
    fun `minutes and seconds`() {
        assertEquals(5 * 60L + 32L, seconds("5:32"))
        assertEquals(5 * 60L + 3L, seconds("5:3"))
        assertEquals(5 * 60L + 7L, seconds("05:07"))
        assertEquals(5 * 60L, seconds("5:"))
        assertEquals(59L, seconds("0:59"))
        assertEquals(59 * 60L + 59L, seconds("59:59"))
        assertEquals(300L, seconds("5:00"))
        assertEquals(300L, seconds(" 5:00 "))
    }

    @Test
    fun `hours minutes and seconds`() {
        assertEquals(3600L + 5 * 60L + 32L, seconds("1:05:32"))
        assertEquals(3600L + 2 * 60L + 3L, seconds("1:2:3"))
        assertEquals(45L, seconds("0:00:45"))
        assertEquals(23 * 3600L + 59 * 60L + 59L, seconds("23:59:59"))
        assertEquals(3600L, seconds("1:00:00"))
    }

    @Test
    fun `zero duration is rejected`() {
        assertEquals(DurationParser.ERROR_ZERO, invalid("0"))
        assertEquals(DurationParser.ERROR_ZERO, invalid("00"))
        assertEquals(DurationParser.ERROR_ZERO, invalid("0:00"))
        assertEquals(DurationParser.ERROR_ZERO, invalid("0:0:0"))
    }

    @Test
    fun `seconds and minutes ranges are enforced`() {
        assertEquals(DurationParser.ERROR_SECONDS, invalid("5:60"))
        assertEquals(DurationParser.ERROR_SECONDS, invalid("1:00:60"))
        assertEquals(DurationParser.ERROR_MINUTES, invalid("1:60:00"))
        assertEquals(DurationParser.ERROR_SECONDS, invalid("5:100"))
    }

    @Test
    fun `too long durations are rejected`() {
        assertEquals(DurationParser.ERROR_TOO_LONG, invalid("1440"))
        assertEquals(DurationParser.ERROR_TOO_LONG, invalid("1440:00"))
        assertEquals(DurationParser.ERROR_TOO_LONG, invalid("24:00:00"))
        assertEquals(DurationParser.ERROR_TOO_LONG, invalid("25:00:00"))
        assertEquals(DurationParser.ERROR_TOO_LONG, invalid("999999"))
    }

    @Test
    fun `unexpected symbols and colons are rejected`() {
        assertEquals(DurationParser.ERROR_SYMBOLS, invalid("12a"))
        assertEquals(DurationParser.ERROR_SYMBOLS, invalid("5.32"))
        assertEquals(DurationParser.ERROR_SYMBOLS, invalid("-5"))
        assertEquals(DurationParser.ERROR_COLONS, invalid("1:2:3:4"))
    }

    @Test
    fun `overflowing numbers do not crash`() {
        assertEquals(DurationParser.ERROR_NUMBER, invalid("999999999999999999999999999"))
        assertEquals(DurationParser.ERROR_NUMBER, invalid("999999999999999999999999:00"))
        assertEquals(DurationParser.ERROR_NUMBER, invalid("1:999999999999999999999999:00"))
    }

    @Test
    fun `keypad appends digits and limits length`() {
        assertEquals("1", DurationInputReducer.reduce("", DurationInputAction.Digit('1')))
        assertEquals("12345678", DurationInputReducer.reduce("1234567", DurationInputAction.Digit('8')))
        assertEquals("12345678", DurationInputReducer.reduce("12345678", DurationInputAction.Digit('9')))
        assertEquals("12", DurationInputReducer.reduce("12", DurationInputAction.Digit('a')))
    }

    @Test
    fun `keypad replaces redundant leading zeros`() {
        assertEquals("0", DurationInputReducer.reduce("", DurationInputAction.Digit('0')))
        assertEquals("0", DurationInputReducer.reduce("0", DurationInputAction.Digit('0')))
        assertEquals("5", DurationInputReducer.reduce("0", DurationInputAction.Digit('5')))
        assertEquals("7", DurationInputReducer.reduce("000", DurationInputAction.Digit('7')))
        // Zeros after a colon are significant for seconds ("0:05").
        assertEquals("0:05", DurationInputReducer.reduce("0:0", DurationInputAction.Digit('5')))
    }

    @Test
    fun `keypad colon rules`() {
        assertEquals("0:", DurationInputReducer.reduce("", DurationInputAction.Colon))
        assertEquals("5:", DurationInputReducer.reduce("5", DurationInputAction.Colon))
        assertEquals("5:", DurationInputReducer.reduce("5:", DurationInputAction.Colon))
        assertEquals("1:05:", DurationInputReducer.reduce("1:05", DurationInputAction.Colon))
        assertEquals("1:05:32", DurationInputReducer.reduce("1:05:32", DurationInputAction.Colon))
        assertEquals("1234567:", DurationInputReducer.reduce("1234567", DurationInputAction.Colon))
        assertEquals("12345678", DurationInputReducer.reduce("12345678", DurationInputAction.Colon))
    }

    @Test
    fun `keypad backspace removes last symbol`() {
        assertEquals("5:3", DurationInputReducer.reduce("5:32", DurationInputAction.Backspace))
        assertEquals("5:", DurationInputReducer.reduce("5:3", DurationInputAction.Backspace))
        assertEquals("", DurationInputReducer.reduce("5", DurationInputAction.Backspace))
        assertEquals("", DurationInputReducer.reduce("", DurationInputAction.Backspace))
    }

    @Test
    fun `typing 5 colon 3 2 produces 5 minutes 32 seconds`() {
        var raw = ""
        "5:32".forEach { ch ->
            raw = if (ch == ':') {
                DurationInputReducer.reduce(raw, DurationInputAction.Colon)
            } else {
                DurationInputReducer.reduce(raw, DurationInputAction.Digit(ch))
            }
        }
        assertEquals("5:32", raw)
        assertEquals(332L, seconds(raw))
    }
}
