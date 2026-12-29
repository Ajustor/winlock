package fr.ajustor.winlock.data

import android.content.Context
import android.content.SharedPreferences
import fr.ajustor.winlock.domain.Bytes
import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.PairedPc
import fr.ajustor.winlock.domain.PairedPcStore
import fr.ajustor.winlock.domain.PcId
import fr.ajustor.winlock.domain.WinLockException
import java.util.Base64
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

private const val PC_ID = "pcId"
private const val NAME = "name"
private const val ADDRESS = "address"
private const val KEY_ALIAS = "keyAlias"
private const val KEY_ID = "keyId"

/** The paired PC, in the private storage of the app. Holds no secret. */
class PreferencesPairedPcStore(context: Context) : PairedPcStore {
    private val preferences: SharedPreferences = context.getSharedPreferences("paired-pc", Context.MODE_PRIVATE)

    override fun load(): PairedPc? {
        // Written in one commit: either all the fields are there, or none.
        return PairedPc(
            pcId = PcId(decode(PC_ID) ?: return null),
            name = preferences.getString(NAME, null) ?: return null,
            address = preferences.getString(ADDRESS, null) ?: return null,
            keyAlias = preferences.getString(KEY_ALIAS, null) ?: return null,
            keyId = decode(KEY_ID) ?: return null,
        )
    }

    override suspend fun save(pc: PairedPc) = withContext(Dispatchers.IO) {
        val saved = preferences.edit()
            .putString(PC_ID, encode(pc.pcId.bytes))
            .putString(NAME, pc.name)
            .putString(ADDRESS, pc.address)
            .putString(KEY_ALIAS, pc.keyAlias)
            .putString(KEY_ID, encode(pc.keyId))
            .commit()
        if (!saved) throw WinLockException(Failure.STORAGE_FAILED)
    }

    private fun encode(bytes: Bytes): String = Base64.getEncoder().encodeToString(bytes.toByteArray())

    private fun decode(name: String): Bytes? =
        preferences.getString(name, null)?.let { Bytes.of(Base64.getDecoder().decode(it)) }
}
