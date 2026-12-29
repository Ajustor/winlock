package fr.ajustor.winlock.ui

import fr.ajustor.winlock.domain.BondedDevice
import fr.ajustor.winlock.domain.Failure

enum class PcStatus { UNKNOWN, CHECKING, UNLOCKED, LOCKED, WINDOWS_LOCKED, OUT_OF_RANGE }

enum class PcAction { LOCK, UNLOCK }

sealed interface Operation {
    data object Unlocking : Operation

    data object Locking : Operation

    /** @property code null until the PC waits for its user. */
    data class Pairing(val code: String? = null) : Operation
}

sealed interface Notice {
    data object Unlocked : Notice

    data object Locked : Notice

    data object AlreadyLocked : Notice

    data object Paired : Notice

    /** @property locking the PC may have stayed open, which some messages have to say. */
    data class Failed(val failure: Failure, val locking: Boolean = false) : Notice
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

    val permissionMissing: Boolean get() = (notice as? Notice.Failed)?.failure == Failure.BLUETOOTH_PERMISSION_MISSING

    /** What the round button does. */
    val mainAction: PcAction get() = if (status == PcStatus.UNLOCKED) PcAction.LOCK else PcAction.UNLOCK

    /** What the button below does. Null when the state of the PC leaves only one useful action. */
    val secondaryAction: PcAction?
        get() = when (status) {
            PcStatus.UNKNOWN, PcStatus.CHECKING, PcStatus.OUT_OF_RANGE -> PcAction.LOCK
            PcStatus.UNLOCKED, PcStatus.LOCKED, PcStatus.WINDOWS_LOCKED -> null
        }

    /** False for an action that is no longer displayed: the state may change while a finger is on the button. */
    fun accepts(action: PcAction): Boolean = operation == null && when (action) {
        mainAction -> status != PcStatus.WINDOWS_LOCKED
        else -> action == secondaryAction
    }

    val canPair: Boolean get() = operation == null && selectedDevice != null
}
