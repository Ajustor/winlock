package fr.ajustor.winlock.data

import android.content.SharedPreferences
import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.PAIRED_PC
import fr.ajustor.winlock.domain.PAIRED_PC_V1
import fr.ajustor.winlock.domain.TestVectors
import fr.ajustor.winlock.domain.assertSuspendFailure
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class PreferencesPairedPcStoreTest {
    private val preferences = FakePreferences()
    private var saves = 0
    private val store = PreferencesPairedPcStore(preferences) { saves++ }

    @Test
    fun `reads back what it saves, in one commit`() = runTest {
        assertNull(store.load())
        store.save(PAIRED_PC)
        assertEquals(PAIRED_PC, store.load())
        assertEquals(1, preferences.commits)
        assertEquals(1, saves)
    }

    @Test
    fun `a pairing stored before the lock key is kept`() {
        // The exact fields of the first version.
        preferences.values += mapOf(
            "pcId" to TestVectors.value("pcId") as String,
            "name" to "PC-DE-TEST",
            "address" to PAIRED_PC.address,
            "keyAlias" to "old-key",
            "keyId" to TestVectors.value("testOnlyKey", "keyId") as String,
        )
        assertEquals(PAIRED_PC_V1, store.load())
    }

    @Test
    fun `a failed save is reported and changes nothing`() = runTest {
        store.save(PAIRED_PC)
        preferences.commitSucceeds = false
        assertSuspendFailure(Failure.STORAGE_FAILED) { store.save(PAIRED_PC.copy(name = "Autre PC")) }
        assertEquals(PAIRED_PC, store.load())
        assertEquals(1, saves)
    }
}

private class FakePreferences : SharedPreferences {
    val values = mutableMapOf<String, String>()
    var commits = 0
    var commitSucceeds = true

    override fun getString(key: String, defValue: String?): String? = values[key] ?: defValue

    override fun edit(): SharedPreferences.Editor = Editor()

    override fun getAll(): Map<String, *> = values
    override fun contains(key: String): Boolean = key in values
    override fun getStringSet(key: String, defValues: Set<String>?): Set<String>? = error("unused")
    override fun getInt(key: String, defValue: Int): Int = error("unused")
    override fun getLong(key: String, defValue: Long): Long = error("unused")
    override fun getFloat(key: String, defValue: Float): Float = error("unused")
    override fun getBoolean(key: String, defValue: Boolean): Boolean = error("unused")
    override fun registerOnSharedPreferenceChangeListener(listener: SharedPreferences.OnSharedPreferenceChangeListener) = Unit
    override fun unregisterOnSharedPreferenceChangeListener(listener: SharedPreferences.OnSharedPreferenceChangeListener) = Unit

    private inner class Editor : SharedPreferences.Editor {
        private val changes = mutableMapOf<String, String?>()

        override fun putString(key: String, value: String?) = apply { changes[key] = value }

        override fun commit(): Boolean {
            commits++
            if (commitSucceeds) {
                for ((key, value) in changes) if (value == null) values.remove(key) else values[key] = value
            }
            return commitSucceeds
        }

        override fun apply() = error("unused")
        override fun remove(key: String) = error("unused")
        override fun clear() = error("unused")
        override fun putStringSet(key: String, values: Set<String>?) = error("unused")
        override fun putInt(key: String, value: Int) = error("unused")
        override fun putLong(key: String, value: Long) = error("unused")
        override fun putFloat(key: String, value: Float) = error("unused")
        override fun putBoolean(key: String, value: Boolean) = error("unused")
    }
}
