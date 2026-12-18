package ru.callaverage.app.data

import android.content.SharedPreferences
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

private val REMOVED = Any()

/**
 * Small in-memory SharedPreferences implementation to exercise the real store logic on the JVM.
 */
private class InMemorySharedPreferences : SharedPreferences {
    private val values = mutableMapOf<String, Any?>()

    override fun getAll(): MutableMap<String, *> = values.toMutableMap()

    override fun getString(key: String, defValue: String?): String? =
        values[key] as? String ?: defValue

    @Suppress("UNCHECKED_CAST")
    override fun getStringSet(key: String, defValues: MutableSet<String>?): MutableSet<String>? =
        values[key] as? MutableSet<String> ?: defValues

    override fun getInt(key: String, defValue: Int): Int = values[key] as? Int ?: defValue
    override fun getLong(key: String, defValue: Long): Long = values[key] as? Long ?: defValue
    override fun getFloat(key: String, defValue: Float): Float = values[key] as? Float ?: defValue
    override fun getBoolean(key: String, defValue: Boolean): Boolean = values[key] as? Boolean ?: defValue
    override fun contains(key: String): Boolean = values.containsKey(key)

    override fun edit(): SharedPreferences.Editor = object : SharedPreferences.Editor {
        private val pending = mutableMapOf<String, Any?>()
        private var clear = false

        override fun putString(key: String, value: String?): SharedPreferences.Editor = apply {
            pending[key] = value
        }

        override fun putStringSet(key: String, values: MutableSet<String>?): SharedPreferences.Editor = apply {
            pending[key] = values
        }

        override fun putInt(key: String, value: Int): SharedPreferences.Editor = apply { pending[key] = value }
        override fun putLong(key: String, value: Long): SharedPreferences.Editor = apply { pending[key] = value }
        override fun putFloat(key: String, value: Float): SharedPreferences.Editor = apply { pending[key] = value }
        override fun putBoolean(key: String, value: Boolean): SharedPreferences.Editor = apply { pending[key] = value }
        override fun remove(key: String): SharedPreferences.Editor = apply { pending[key] = REMOVED }
        override fun clear(): SharedPreferences.Editor = apply { clear = true }

        override fun commit(): Boolean {
            apply()
            return true
        }

        override fun apply() {
            if (clear) values.clear()
            for ((key, value) in pending) {
                if (value === REMOVED) values.remove(key) else values[key] = value
            }
        }
    }

    override fun registerOnSharedPreferenceChangeListener(
        listener: SharedPreferences.OnSharedPreferenceChangeListener?,
    ) = Unit

    override fun unregisterOnSharedPreferenceChangeListener(
        listener: SharedPreferences.OnSharedPreferenceChangeListener?,
    ) = Unit
}

class CallStoreTest {

    private fun record(
        id: String,
        timestamp: Long,
        duration: Long = 60,
        createdAt: Long = timestamp,
    ) = CallRecord(id, duration, timestamp, createdAt)

    @Test
    fun `add keeps newest first and persists`() {
        val prefs = InMemorySharedPreferences()
        val store = SharedPreferencesCallStore(prefs)

        store.add(record("old", timestamp = 1_000))
        store.add(record("new", timestamp = 3_000))
        store.add(record("middle", timestamp = 2_000))

        assertEquals(listOf("new", "middle", "old"), store.calls.value.map { it.id })

        // A new store instance reading the same preferences sees the persisted history.
        val reloaded = SharedPreferencesCallStore(prefs)
        assertEquals(listOf("new", "middle", "old"), reloaded.calls.value.map { it.id })
        assertEquals(3_000L, reloaded.calls.value.first().timestampMs)
    }

    @Test
    fun `delete returns removed record and can be undone`() {
        val store = SharedPreferencesCallStore(InMemorySharedPreferences())
        val first = record("first", timestamp = 1_000, duration = 100)
        val second = record("second", timestamp = 2_000, duration = 200)
        store.add(first)
        store.add(second)

        val removed = store.delete("first")

        assertEquals(first, removed)
        assertEquals(listOf(second), store.calls.value)
        assertNull(store.delete("missing"))

        store.restore(removed!!)

        assertEquals(listOf(second, first), store.calls.value)
    }

    @Test
    fun `restore replaces an existing record with the same id`() {
        val store = SharedPreferencesCallStore(InMemorySharedPreferences())
        val original = record("same", timestamp = 1_000, duration = 100)
        store.add(original)
        store.restore(original.copy(durationSeconds = 250, timestampMs = 5_000))

        assertEquals(1, store.calls.value.size)
        assertEquals(250L, store.calls.value.single().durationSeconds)
        assertEquals(5_000L, store.calls.value.single().timestampMs)
    }

    @Test
    fun `replaceAll clears and restores the whole history`() {
        val prefs = InMemorySharedPreferences()
        val store = SharedPreferencesCallStore(prefs)
        val a = record("a", timestamp = 1_000)
        val b = record("b", timestamp = 2_000)
        store.add(a)
        store.add(b)

        val previous = store.calls.value
        store.replaceAll(emptyList())

        assertTrue(store.calls.value.isEmpty())
        assertEquals("[]", prefs.getString("calls_v1", null))

        store.replaceAll(previous)

        assertEquals(listOf(b, a), store.calls.value)
        assertEquals(listOf(b, a), SharedPreferencesCallStore(prefs).calls.value)
    }

    @Test
    fun `corrupted preferences fall back to empty history`() {
        val prefs = InMemorySharedPreferences()
        prefs.edit().putString("calls_v1", "{broken").apply()

        val store = SharedPreferencesCallStore(prefs)

        assertTrue(store.calls.value.isEmpty())

        // The store remains usable and overwrites the corrupted value on the next mutation.
        store.add(record("fresh", timestamp = 10_000))
        assertEquals(listOf("fresh"), SharedPreferencesCallStore(prefs).calls.value.map { it.id })
    }
}
