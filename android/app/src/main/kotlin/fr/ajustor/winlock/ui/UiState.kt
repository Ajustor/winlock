package fr.ajustor.winlock.ui

import fr.ajustor.winlock.domain.BondedDevice
import fr.ajustor.winlock.domain.Failure

enum class PcStatus { UNKNOWN, CHECKING, UNLOCKED, LOCKED, WINDOWS_LOCKED, OUT_OF_RANGE }

sealed interface Operation {
    data object Unlocking : Operation

    /** @property code null until the PC waits for its user. */
    data class Pairing(val code: String? = null) : Operation
}

sealed interface Notice {
    data object Unlocked : Notice

    data object Paired : Notice

    data class Failed(val failure: Failure) : Notice
}

data class UiState(
    /** Null when no PC is paired. */
    val pcName: String? = null,
    val status: PcStatus = PcStatus.UNKNOWN,
    /** The user asked to replace the paired PC. */
    val replacingPc: Boolean = false,
    /** Null until they are read. */
    val devices: List<BondedDevice>? = null,
    val selectedDevice: BondedDevice? = null,
    val operation: Operation? = null,
    val notice: Notice? = null,
) {
    val choosingPc: Boolean get() = pcName == null || replacingPc

    val permissionMissing: Boolean get() = notice == Notice.Failed(Failure.BLUETOOTH_PERMISSION_MISSING)

    val canUnlock: Boolean
        get() = operation == null && status != PcStatus.UNLOCKED && status != PcStatus.WINDOWS_LOCKED

    val canPair: Boolean get() = operation == null && selectedDevice != null
}
