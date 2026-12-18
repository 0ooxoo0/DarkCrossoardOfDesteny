package ru.callaverage.app.data

import org.json.JSONArray
import org.json.JSONObject

/** JSON (de)serialization of the stored call list. Kept free of Android classes for JVM tests. */
object CallRecordCodec {

    fun encode(calls: List<CallRecord>): String {
        val array = JSONArray()
        for (call in calls) {
            val item = JSONObject()
            item.put("id", call.id)
            item.put("durationSeconds", call.durationSeconds)
            item.put("timestampMs", call.timestampMs)
            item.put("createdAtMs", call.createdAtMs)
            array.put(item)
        }
        return array.toString()
    }

    fun decode(json: String?): List<CallRecord> {
        if (json.isNullOrBlank()) return emptyList()
        return try {
            val array = JSONArray(json)
            buildList(array.length()) {
                for (i in 0 until array.length()) {
                    val item = array.optJSONObject(i) ?: continue
                    val id = item.optString("id", "")
                    val duration = item.optLong("durationSeconds", 0L)
                    val timestamp = item.optLong("timestampMs", 0L)
                    val createdAt = item.optLong("createdAtMs", timestamp)
                    if (id.isNotBlank() && duration > 0L && timestamp > 0L && createdAt > 0L) {
                        add(
                            CallRecord(
                                id = id,
                                durationSeconds = duration,
                                timestampMs = timestamp,
                                createdAtMs = createdAt,
                            ),
                        )
                    }
                }
            }
        } catch (_: Exception) {
            // Corrupted preferences should never crash the app; start with an empty history.
            emptyList()
        }
    }
}
