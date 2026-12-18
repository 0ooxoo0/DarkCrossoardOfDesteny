package ru.callaverage.app.data

import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class CallRecordCodecTest {

    @Test
    fun `roundtrip keeps all fields`() {
        val calls = listOf(
            CallRecord("id-1", 332, 1_766_000_000_000, 1_766_000_000_100),
            CallRecord("id-2", 86_399, 1_766_000_100_000, 1_766_000_100_500),
        )
        val json = CallRecordCodec.encode(calls)
        assertEquals(calls, CallRecordCodec.decode(json))
    }

    @Test
    fun `empty and corrupted json return empty list`() {
        assertTrue(CallRecordCodec.decode(null).isEmpty())
        assertTrue(CallRecordCodec.decode("").isEmpty())
        assertTrue(CallRecordCodec.decode("   ").isEmpty())
        assertTrue(CallRecordCodec.decode("not json").isEmpty())
        assertTrue(CallRecordCodec.decode("{}").isEmpty())
        assertTrue(CallRecordCodec.decode("[1, 2, 3]").isEmpty())
    }

    @Test
    fun `invalid entries are skipped without losing valid ones`() {
        val array = JSONArray()
        array.put(JSONObject().put("id", "ok").put("durationSeconds", 60).put("timestampMs", 1000).put("createdAtMs", 1001))
        array.put(JSONObject().put("id", "").put("durationSeconds", 60).put("timestampMs", 1000))
        array.put(JSONObject().put("id", "zero-dur").put("durationSeconds", 0).put("timestampMs", 1000))
        array.put(JSONObject().put("id", "neg-dur").put("durationSeconds", -5).put("timestampMs", 1000))
        array.put(JSONObject().put("id", "no-ts").put("durationSeconds", 60).put("timestampMs", 0))
        array.put(JSONObject().put("durationSeconds", 60).put("timestampMs", 1000))

        val decoded = CallRecordCodec.decode(array.toString())

        assertEquals(
            listOf(CallRecord("ok", 60, 1000, 1001)),
            decoded,
        )
    }

    @Test
    fun `missing createdAt falls back to timestamp`() {
        val array = JSONArray()
        array.put(JSONObject().put("id", "legacy").put("durationSeconds", 45).put("timestampMs", 5000))
        assertEquals(
            listOf(CallRecord("legacy", 45, 5000, 5000)),
            CallRecordCodec.decode(array.toString()),
        )
    }

    @Test
    fun `newest first sorts by timestamp then creation time`() {
        val calls = listOf(
            CallRecord("old", 10, 1000, 1000),
            CallRecord("same-ts-older", 10, 2000, 2000),
            CallRecord("same-ts-newer", 10, 2000, 3000),
            CallRecord("newest", 10, 4000, 4000),
        )
        val sorted = calls.sortedWith(CallRecord.NEWEST_FIRST).map { it.id }
        assertEquals(listOf("newest", "same-ts-newer", "same-ts-older", "old"), sorted)
    }
}
