package fr.ajustor.winlock

import android.app.Application
import android.os.Build
import android.provider.Settings
import fr.ajustor.winlock.data.KeystoreSigningKeys
import fr.ajustor.winlock.data.PreferencesPairedPcStore
import fr.ajustor.winlock.data.RfcommTransport
import fr.ajustor.winlock.domain.FingerprintPrompt
import fr.ajustor.winlock.domain.LockUseCase
import fr.ajustor.winlock.domain.PairUseCase
import fr.ajustor.winlock.domain.PairedPcStore
import fr.ajustor.winlock.domain.ReadStatusUseCase
import fr.ajustor.winlock.domain.SingleConnectionTransport
import fr.ajustor.winlock.domain.UnlockUseCase
import fr.ajustor.winlock.domain.phoneName
import fr.ajustor.winlock.ui.BiometricFingerprintPrompt
import fr.ajustor.winlock.ui.MainViewModel
import fr.ajustor.winlock.ui.widget.PcWidgets
import fr.ajustor.winlock.ui.widget.UnlockViewModel
import fr.ajustor.winlock.ui.widget.WidgetLocker

/** Builds the objects of the app by hand. What the app and the widget share exists once. */
class WinLockApplication : Application() {
    val fingerprintPrompt by lazy { BiometricFingerprintPrompt(this) }
    val widgets by lazy { PcWidgets(this, store) }
    val widgetLocker by lazy { WidgetLocker(store, lock, widgets::show) }

    private val transport by lazy { SingleConnectionTransport(RfcommTransport(this)) }
    private val keys by lazy { KeystoreSigningKeys(this) }
    private val lock by lazy { LockUseCase(transport, keys) }
    private val store: PairedPcStore by lazy {
        PreferencesPairedPcStore(getSharedPreferences("paired-pc", MODE_PRIVATE), onSaved = { widgets.refresh() })
    }

    fun createMainViewModel(): MainViewModel {
        val name = phoneName(
            raw = Settings.Global.getString(contentResolver, Settings.Global.DEVICE_NAME) ?: Build.MODEL,
            fallback = getString(R.string.default_phone_name),
        )
        return MainViewModel(
            transport = transport,
            store = store,
            readStatus = ReadStatusUseCase(transport),
            unlock = UnlockUseCase(transport, keys, fingerprintPrompt),
            lock = lock,
            pair = PairUseCase(transport, keys, fingerprintPrompt, store, name),
        )
    }

    fun createUnlockViewModel(prompt: FingerprintPrompt) =
        UnlockViewModel(store, UnlockUseCase(transport, keys, prompt))
}
