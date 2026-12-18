package ru.callaverage.app.data

/**
 * One logged call. [timestampMs] is when the call happened (used for period statistics),
 * while [createdAtMs] only breaks ties in the history list.
 */
data class CallRecord(
    val id: String,
    val durationSeconds: Long,
    val timestampMs: Long,
    val createdAtMs: Long,
) {
    companion object {
        val NEWEST_FIRST: Comparator<CallRecord> =
            compareByDescending<CallRecord> { it.timestampMs }
                .thenByDescending { it.createdAtMs }
                .thenByDescending { it.id }
    }
}
