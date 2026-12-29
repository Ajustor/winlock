package fr.ajustor.winlock.domain

/** The only protocol version this app speaks. */
const val PROTOCOL_VERSION = 2

enum class PcState { UNLOCKED, LOCKED, WINDOWS_LOCKED }

sealed interface PcMessage

data class HelloMessage(val pcId: PcId, val pcName: String, val state: PcState, val nonce: Nonce) : PcMessage

sealed interface ResultMessage : PcMessage {
    data object Accepted : ResultMessage

    data class Refused(val failure: Failure) : ResultMessage
}

sealed interface PhoneMessage

data class UnlockMessage(val keyId: Bytes, val signature: Bytes) : PhoneMessage

/** @property keyId the lock key, never the one that unlocks. */
data class LockMessage(val keyId: Bytes, val signature: Bytes) : PhoneMessage

data class PairMessage(
    val publicKey: PhonePublicKey,
    val lockPublicKey: PhonePublicKey,
    val phoneName: String,
    val signature: Bytes,
) : PhoneMessage
