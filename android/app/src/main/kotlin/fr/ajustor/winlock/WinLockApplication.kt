package fr.ajustor.winlock

import android.app.Application
import android.os.Build
import android.provider.Settings
import fr.ajustor.winlock.data.KeystoreSigningKeys
import fr.ajustor.winlock.data.PreferencesPairedPcStore
import fr.ajustor.winlock.data.RfcommTransport
import fr.ajustor.winlock.domain.PairUseCase
import fr.ajustor.winlock.domain.ReadStatusUseCase
import fr.ajustor.winlock.domain.UnlockUseCase
import fr.ajustor.winlock.domain.phoneName
import fr.ajustor.winlock.ui.BiometricFingerprintPrompt
import fr.ajustor.winlock.ui.MainViewModel

/** Builds the objects of the app by hand. */
class WinLockApplication : Application() {
    val fingerprintPrompt by lazy { BiometricFingerprintPrompt(this) }

    fun createMainViewModel(): MainViewModel {
        val transport = RfcommTransport(this)
        val keys = KeystoreSigningKeys(this)
        val store = PreferencesPairedPcStore(this)
        val name = phoneName(
            raw = Settings.Global.getString(contentResolver, Settings.Global.DEVICE_NAME) ?: Build.MODEL,
            fallback = getString(R.string.default_phone_name),
        )
        return MainViewModel(
            transport = transport,
            store = store,
            readStatus = ReadStatusUseCase(transport),
            unlock = UnlockUseCase(transport, keys, fingerprintPrompt),
            pair = PairUseCase(transport, keys, fingerprintPrompt, store, name),
        )
    }
}
