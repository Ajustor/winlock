package fr.ajustor.winlock.ui.widget

import androidx.annotation.StringRes
import fr.ajustor.winlock.R
import fr.ajustor.winlock.domain.Failure

/** Null when the widget shows the name of the PC. */
@StringRes
internal fun WidgetStatus.text(): Int? = when (this) {
    WidgetStatus.Idle -> null
    WidgetStatus.Locking -> R.string.widget_locking
    WidgetStatus.Locked -> R.string.widget_locked
    WidgetStatus.AlreadyLocked -> R.string.widget_already_locked
    WidgetStatus.NotAllowed -> R.string.widget_error_other
    is WidgetStatus.Failed -> failure.shortText()
}

/** A few words: a tap on them opens the app, which has the full message. */
@StringRes
private fun Failure.shortText(): Int = when (this) {
    Failure.BLUETOOTH_OFF -> R.string.widget_error_bluetooth_off
    Failure.BLUETOOTH_PERMISSION_MISSING -> R.string.widget_error_bluetooth_permission
    Failure.PC_UNREACHABLE -> R.string.widget_error_pc_unreachable
    Failure.CONNECTION_LOST, Failure.PC_TIMEOUT -> R.string.widget_error_no_answer
    Failure.LOCK_UNCONFIRMED -> R.string.widget_error_unconfirmed
    Failure.PHONE_BUSY -> R.string.widget_error_phone_busy
    Failure.REFUSED_INTERNAL_ERROR -> R.string.widget_error_pc_not_locked

    Failure.LOCK_NEEDS_PAIRING,
    Failure.PC_NOT_BONDED,
    Failure.WRONG_PC,
    Failure.REFUSED_NOT_PAIRED,
    Failure.REFUSED_UNKNOWN_KEY,
    -> R.string.widget_error_needs_pairing

    Failure.UNSUPPORTED_VERSION, Failure.UNREADABLE_ANSWER, Failure.REFUSED_MALFORMED_MESSAGE -> R.string.widget_error_update

    else -> R.string.widget_error_other
}
