package ru.callaverage.app.ui

import android.app.Application
import android.content.Context
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import kotlinx.coroutines.flow.StateFlow
import ru.callaverage.app.data.CallRecord
import ru.callaverage.app.data.CallStore
import ru.callaverage.app.data.SharedPreferencesCallStore
import ru.callaverage.app.domain.MAX_CALL_SECONDS
import java.util.UUID

class MainViewModel(
    private val store: CallStore,
    private val clock: () -> Long = { System.currentTimeMillis() },
) : ViewModel() {

    val calls: StateFlow<List<CallRecord>> = store.calls

    /**
     * Adds a call. [selectedTimestampMs] is null for "Сейчас" — then the current time is used.
     * Returns null when the input is invalid or the chosen time is in the future.
     */
    fun addCall(durationSeconds: Long, selectedTimestampMs: Long?): CallRecord? {
        val now = clock()
        val timestamp = selectedTimestampMs ?: now
        if (durationSeconds !in 1L..MAX_CALL_SECONDS) return null
        if (timestamp > now) return null

        val record = CallRecord(
            id = UUID.randomUUID().toString(),
            durationSeconds = durationSeconds,
            timestampMs = timestamp,
            createdAtMs = now,
        )
        store.add(record)
        return record
    }

    fun deleteCall(id: String): CallRecord? = store.delete(id)

    fun restoreCall(record: CallRecord) = store.restore(record)

    /** Clears the whole history and returns the previous list for one-tap undo. */
    fun clearAll(): List<CallRecord> {
        val previous = calls.value
        store.replaceAll(emptyList())
        return previous
    }

    fun restoreAll(records: List<CallRecord>) = store.replaceAll(records)

    companion object {
        /** Wires the ViewModel to the app's private SharedPreferences storage. */
        fun productionFactory(application: Application): ViewModelProvider.Factory =
            object : ViewModelProvider.Factory {
                @Suppress("UNCHECKED_CAST")
                override fun <T : ViewModel> create(modelClass: Class<T>): T {
                    val prefs = application.getSharedPreferences("call_average", Context.MODE_PRIVATE)
                    return MainViewModel(SharedPreferencesCallStore(prefs)) as T
                }
            }
    }
}
