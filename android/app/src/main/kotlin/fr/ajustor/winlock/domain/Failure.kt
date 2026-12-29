package fr.ajustor.winlock.domain

/** Everything that can stop an operation. Each value has its own message, which says what to do next. */
enum class Failure {
    // Bluetooth
    BLUETOOTH_UNSUPPORTED,
    BLUETOOTH_OFF,
    BLUETOOTH_PERMISSION_MISSING,

    /** The PC was removed from the Bluetooth settings. */
    PC_NOT_BONDED,

    /** Out of range, switched off, or WinLock is not running on it: Android does not tell which. */
    PC_UNREACHABLE,
    CONNECTION_LOST,
    PC_TIMEOUT,

    /** The app and the widget share one connection, and the other one is using it. */
    PHONE_BUSY,

    // Protocol
    UNREADABLE_ANSWER,
    UNSUPPORTED_VERSION,

    /** The PC that answered is not the paired one. Nothing was signed. */
    WRONG_PC,
    PC_NOT_UNLOCKED_FOR_PAIRING,

    /** Paired with protocol 1, which had no lock key, or the lock key is gone. Unlocking may still work. */
    LOCK_NEEDS_PAIRING,

    /** The request may have reached the PC, but its answer did not come back: the PC may be locked or not. */
    LOCK_UNCONFIRMED,

    // Fingerprint and key
    FINGERPRINT_CANCELLED,
    FINGERPRINT_NOT_ENROLLED,
    FINGERPRINT_UNAVAILABLE,
    FINGERPRINT_LOCKED_OUT,
    FINGERPRINT_LOCKED_OUT_PERMANENTLY,

    /** A fingerprint was added, or the key is gone: only a new pairing helps. */
    KEY_INVALIDATED,
    KEY_UNAVAILABLE,
    STORAGE_FAILED,

    // Refusals sent by the PC
    REFUSED_MALFORMED_MESSAGE,
    REFUSED_NONCE,
    REFUSED_TOO_MANY_FAILURES,
    REFUSED_NOT_PAIRED,
    REFUSED_UNKNOWN_KEY,
    REFUSED_INVALID_SIGNATURE,
    REFUSED_NOT_LOCKED,
    REFUSED_PAIRING_CLOSED,
    REFUSED_PAIRING_REJECTED,
    REFUSED_INTERNAL_ERROR,
    REFUSED_OTHER,
}

class WinLockException(val failure: Failure, cause: Throwable? = null) : Exception(failure.name, cause)
