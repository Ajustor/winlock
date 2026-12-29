package fr.ajustor.winlock.ui

import androidx.annotation.StringRes
import fr.ajustor.winlock.R
import fr.ajustor.winlock.domain.Failure

@StringRes
internal fun Notice.text(): Int = when (this) {
    Notice.Unlocked -> R.string.notice_unlocked
    Notice.Locked -> R.string.notice_locked
    Notice.AlreadyLocked -> R.string.notice_already_locked
    Notice.Paired -> R.string.notice_paired
    is Notice.Failed -> if (locking) failure.lockText() else failure.text()
}

@StringRes
internal fun PcAction.label(): Int = when (this) {
    PcAction.LOCK -> R.string.lock
    PcAction.UNLOCK -> R.string.unlock
}

@StringRes
internal fun PcStatus.text(): Int = when (this) {
    PcStatus.UNKNOWN -> R.string.status_unknown
    PcStatus.CHECKING -> R.string.status_checking
    PcStatus.UNLOCKED -> R.string.status_unlocked
    PcStatus.LOCKED -> R.string.status_locked
    PcStatus.WINDOWS_LOCKED -> R.string.status_windows_locked
    PcStatus.OUT_OF_RANGE -> R.string.status_out_of_range
}

/** Differs where the usual text speaks of unlocking, or where the PC may have stayed open. */
@StringRes
private fun Failure.lockText(): Int = when (this) {
    Failure.BLUETOOTH_UNSUPPORTED -> R.string.error_lock_bluetooth_unsupported
    Failure.BLUETOOTH_OFF -> R.string.error_lock_bluetooth_off
    Failure.REFUSED_INTERNAL_ERROR -> R.string.error_lock_refused_internal
    Failure.REFUSED_OTHER -> R.string.error_lock_refused_other
    else -> text()
}

@StringRes
internal fun Failure.text(): Int = when (this) {
    Failure.BLUETOOTH_UNSUPPORTED -> R.string.error_bluetooth_unsupported
    Failure.BLUETOOTH_OFF -> R.string.error_bluetooth_off
    Failure.BLUETOOTH_PERMISSION_MISSING -> R.string.error_bluetooth_permission
    Failure.PC_NOT_BONDED -> R.string.error_pc_not_bonded
    Failure.PC_UNREACHABLE -> R.string.error_pc_unreachable
    Failure.CONNECTION_LOST -> R.string.error_connection_lost
    Failure.PC_TIMEOUT -> R.string.error_pc_timeout
    Failure.PHONE_BUSY -> R.string.error_phone_busy
    Failure.UNREADABLE_ANSWER -> R.string.error_unreadable_answer
    Failure.UNSUPPORTED_VERSION -> R.string.error_unsupported_version
    Failure.WRONG_PC -> R.string.error_wrong_pc
    Failure.PC_NOT_UNLOCKED_FOR_PAIRING -> R.string.error_pc_not_unlocked
    Failure.LOCK_NEEDS_PAIRING -> R.string.error_lock_needs_pairing
    Failure.LOCK_UNCONFIRMED -> R.string.error_lock_unconfirmed
    Failure.FINGERPRINT_CANCELLED -> R.string.error_fingerprint_cancelled
    Failure.FINGERPRINT_NOT_ENROLLED -> R.string.error_fingerprint_not_enrolled
    Failure.FINGERPRINT_UNAVAILABLE -> R.string.error_fingerprint_unavailable
    Failure.FINGERPRINT_LOCKED_OUT -> R.string.error_fingerprint_locked_out
    Failure.FINGERPRINT_LOCKED_OUT_PERMANENTLY -> R.string.error_fingerprint_locked_out_permanently
    Failure.KEY_INVALIDATED -> R.string.error_key_invalidated
    Failure.KEY_UNAVAILABLE -> R.string.error_key_unavailable
    Failure.STORAGE_FAILED -> R.string.error_storage_failed
    Failure.REFUSED_MALFORMED_MESSAGE -> R.string.error_refused_malformed
    Failure.REFUSED_NONCE -> R.string.error_refused_nonce
    Failure.REFUSED_TOO_MANY_FAILURES -> R.string.error_refused_too_many_failures
    Failure.REFUSED_NOT_PAIRED -> R.string.error_refused_not_paired
    Failure.REFUSED_UNKNOWN_KEY -> R.string.error_refused_unknown_key
    Failure.REFUSED_INVALID_SIGNATURE -> R.string.error_refused_signature
    Failure.REFUSED_NOT_LOCKED -> R.string.error_refused_not_locked
    Failure.REFUSED_PAIRING_CLOSED -> R.string.error_refused_pairing_closed
    Failure.REFUSED_PAIRING_REJECTED -> R.string.error_refused_pairing_rejected
    Failure.REFUSED_INTERNAL_ERROR -> R.string.error_refused_internal
    Failure.REFUSED_OTHER -> R.string.error_refused_other
}
