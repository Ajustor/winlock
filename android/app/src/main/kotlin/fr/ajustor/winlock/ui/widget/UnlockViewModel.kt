package fr.ajustor.winlock.ui.widget

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.PairedPcStore
import fr.ajustor.winlock.domain.PcState
import fr.ajustor.winlock.domain.UnlockUseCase
import fr.ajustor.winlock.domain.WinLockException
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

sealed interface UnlockStep {
    data object Ready : UnlockStep

    /** The system prompt is alone on the screen. */
    data object Fingerprint : UnlockStep

    data object Connecting : UnlockStep

    data class Finished(val state: PcState) : UnlockStep

    data class Failed(val failure: Failure) : UnlockStep

    /** Nothing to say: the user cancelled. */
    data object Cancelled : UnlockStep

    data object NoPc : UnlockStep
}

/** « Déverrouiller » of the widget. */
class UnlockViewModel(private val store: PairedPcStore, private val unlock: UnlockUseCase) : ViewModel() {
    private val mutableStep = MutableStateFlow<UnlockStep>(UnlockStep.Ready)
    val step: StateFlow<UnlockStep> = mutableStep.asStateFlow()

    /** Does nothing after the first call: the activity calls it each time it comes to the front. */
    fun start() {
        if (step.value == UnlockStep.Ready) run()
    }

    /** Another tap on the widget: a new attempt, unless one is running. */
    fun restart() {
        if (step.value != UnlockStep.Fingerprint && step.value != UnlockStep.Connecting) mutableStep.value = UnlockStep.Ready
    }

    private fun run() {
        val pc = store.load()
        if (pc == null) {
            mutableStep.value = UnlockStep.NoPc
            return
        }
        mutableStep.value = UnlockStep.Fingerprint
        viewModelScope.launch {
            mutableStep.value = try {
                UnlockStep.Finished(unlock.execute(pc) { mutableStep.value = UnlockStep.Connecting })
            } catch (exception: WinLockException) {
                if (exception.failure == Failure.FINGERPRINT_CANCELLED) {
                    UnlockStep.Cancelled
                } else {
                    UnlockStep.Failed(exception.failure)
                }
            }
        }
    }
}
