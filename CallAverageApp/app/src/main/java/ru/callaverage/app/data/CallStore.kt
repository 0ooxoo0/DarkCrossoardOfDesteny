package ru.callaverage.app.data

import android.content.SharedPreferences
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

interface CallStore {
    val calls: StateFlow<List<CallRecord>>
    fun add(record: CallRecord)
    fun delete(id: String): CallRecord?
    fun restore(record: CallRecord)
    fun replaceAll(records: List<CallRecord>)
}

/**
 * Small local store on top of SharedPreferences. The history is tiny (a JSON array), so keeping it
 * in memory and persisting synchronously to the in-memory prefs cache with apply() is simple and
 * fast. Mutations are serialized so undo/restore cannot interleave.
 */
class SharedPreferencesCallStore(
    private val prefs: SharedPreferences,
) : CallStore {

    private val lock = Any()
    private val _calls = MutableStateFlow(load())
    override val calls: StateFlow<List<CallRecord>> = _calls.asStateFlow()

    override fun add(record: CallRecord) = synchronized(lock) {
        mutate(_calls.value + record)
    }

    override fun delete(id: String): CallRecord? = synchronized(lock) {
        val existing = _calls.value.firstOrNull { it.id == id } ?: return null
        mutate(_calls.value.filterNot { it.id == id })
        existing
    }

    override fun restore(record: CallRecord) = synchronized(lock) {
        mutate(_calls.value.filterNot { it.id == record.id } + record)
    }

    override fun replaceAll(records: List<CallRecord>) = synchronized(lock) {
        mutate(records)
    }

    private fun mutate(records: List<CallRecord>) {
        val sorted = records.sortedWith(CallRecord.NEWEST_FIRST)
        _calls.value = sorted
        prefs.edit().putString(KEY_CALLS, CallRecordCodec.encode(sorted)).apply()
    }

    private fun load(): List<CallRecord> =
        CallRecordCodec.decode(prefs.getString(KEY_CALLS, null)).sortedWith(CallRecord.NEWEST_FIRST)

    private companion object {
        const val KEY_CALLS = "calls_v1"
    }
}
