package fr.ajustor.winlock.ui

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import fr.ajustor.winlock.domain.BondedDevice
import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.LockUseCase
import fr.ajustor.winlock.domain.PairUseCase
import fr.ajustor.winlock.domain.PairedPc
import fr.ajustor.winlock.domain.PairedPcStore
import fr.ajustor.winlock.domain.PcState
import fr.ajustor.winlock.domain.PcTransport
import fr.ajustor.winlock.domain.ReadStatusUseCase
import fr.ajustor.winlock.domain.UnlockUseCase
import fr.ajustor.winlock.domain.WinLockException
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

class MainViewModel(
    private val transport: PcTransport,
    private val store: PairedPcStore,
    private val readStatus: ReadStatusUseCase,
    private val unlock: UnlockUseCase,
    private val lock: LockUseCase,
    private val pair: PairUseCase,
) : ViewModel() {
    private val mutableState = MutableStateFlow(UiState(pcName = store.load()?.name))
    val state: StateFlow<UiState> = mutableState.asStateFlow()

    private var refreshJob: Job? = null
    private var operationJob: Job? = null

    /** Reads the state of the PC, or the bonded devices when there is a PC to choose. */
    fun refresh() {
        if (state.value.operation != null) return
        val previous = refreshJob
        refreshJob = viewModelScope.launch {
            // The PC must never see two connections of the same phone.
            previous?.cancelAndJoin()
            mutableState.update { it.copy(notice = null) }
            if (state.value.choosingPc) loadDevices() else checkStatus()
        }
    }

    /** @param action the one that was displayed when the user tapped. */
    fun onAction(action: PcAction) {
        val pc = store.load()
        if (pc == null || !state.value.accepts(action)) return
        when (action) {
            PcAction.LOCK -> lock(pc)
            PcAction.UNLOCK -> unlock(pc)
        }
    }

    private fun lock(pc: PairedPc) {
        launchOperation(Operation.Locking) {
            try {
                val outcome = lock.execute(pc)
                val notice = if (outcome.alreadyLocked) Notice.AlreadyLocked else Notice.Locked
                mutableState.update { it.copy(status = outcome.state.toStatus(), notice = notice) }
            } catch (exception: WinLockException) {
                showStatusFailure(exception.failure, locking = true)
            }
        }
    }

    private fun unlock(pc: PairedPc) {
        launchOperation(Operation.Unlocking) {
            try {
                val pcState = unlock.execute(pc)
                mutableState.update {
                    it.copy(status = pcState.toStatus(), notice = Notice.Unlocked.takeIf { pcState == PcState.UNLOCKED })
                }
            } catch (exception: WinLockException) {
                showStatusFailure(exception.failure)
            }
        }
    }

    fun onChooseAnotherPc() {
        if (state.value.operation != null) return
        mutableState.update { it.copy(replacingPc = true) }
        refresh()
    }

    fun onSelect(device: BondedDevice) {
        if (state.value.operation == null) mutableState.update { it.copy(selectedDevice = device) }
    }

    fun onPair() {
        val device = state.value.selectedDevice
        if (device == null || !state.value.canPair) return
        launchOperation(Operation.Pairing()) {
            try {
                val pc = pair.execute(device) { code ->
                    mutableState.update { it.copy(operation = Operation.Pairing(code)) }
                }
                mutableState.update {
                    it.copy(
                        pcName = pc.name,
                        // Pairing is only possible with an unlocked PC.
                        status = PcStatus.UNLOCKED,
                        replacingPc = false,
                        selectedDevice = null,
                        notice = Notice.Paired,
                    )
                }
            } catch (exception: WinLockException) {
                mutableState.update { it.copy(notice = Notice.Failed(exception.failure)) }
            }
        }
    }

    /** Leaves the pairing: first the attempt in progress, then the list. */
    fun onBack() {
        if (state.value.operation is Operation.Pairing) {
            operationJob?.cancel()
        } else if (state.value.replacingPc) {
            mutableState.update { it.copy(replacingPc = false, selectedDevice = null) }
            refresh()
        }
    }

    private fun launchOperation(operation: Operation, block: suspend () -> Unit) {
        mutableState.update { it.copy(operation = operation, notice = null) }
        operationJob = viewModelScope.launch {
            try {
                refreshJob?.cancelAndJoin()
                block()
            } finally {
                // The name is read again: a pairing cancelled at the last moment may have been stored.
                mutableState.update { it.copy(operation = null, pcName = store.load()?.name) }
            }
        }
    }

    private suspend fun loadDevices() {
        try {
            val devices = transport.bondedDevices()
            mutableState.update { it.copy(devices = devices, selectedDevice = it.selectedDevice.takeIf(devices::contains)) }
        } catch (exception: WinLockException) {
            mutableState.update {
                it.copy(devices = null, selectedDevice = null, notice = Notice.Failed(exception.failure))
            }
        }
    }

    private suspend fun checkStatus() {
        val pc = store.load() ?: return
        mutableState.update { it.copy(status = PcStatus.CHECKING) }
        try {
            val pcState = readStatus.execute(pc)
            mutableState.update { it.copy(status = pcState.toStatus()) }
        } catch (exception: WinLockException) {
            showStatusFailure(exception.failure)
        } finally {
            // Cancelled by an operation, which knows better.
            mutableState.update { if (it.status == PcStatus.CHECKING) it.copy(status = PcStatus.UNKNOWN) else it }
        }
    }

    private fun showStatusFailure(failure: Failure, locking: Boolean = false) {
        mutableState.update {
            val status = when (failure) {
                Failure.PC_UNREACHABLE -> PcStatus.OUT_OF_RANGE
                // These say nothing about the PC.
                Failure.FINGERPRINT_CANCELLED, Failure.LOCK_NEEDS_PAIRING, Failure.PHONE_BUSY -> it.status
                else -> PcStatus.UNKNOWN
            }
            it.copy(status = status, notice = Notice.Failed(failure, locking))
        }
    }

    private fun PcState.toStatus(): PcStatus = when (this) {
        PcState.UNLOCKED -> PcStatus.UNLOCKED
        PcState.LOCKED -> PcStatus.LOCKED
        PcState.WINDOWS_LOCKED -> PcStatus.WINDOWS_LOCKED
    }
}
