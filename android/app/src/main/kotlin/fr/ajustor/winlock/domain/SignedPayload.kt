package fr.ajustor.winlock.domain

import java.nio.ByteBuffer
import java.security.MessageDigest

private val UNLOCK_PREFIX = "WinLock-unlock-v1".toByteArray(Charsets.US_ASCII)
private val LOCK_PREFIX = "WinLock-lock-v1".toByteArray(Charsets.US_ASCII)
private val PAIR_PREFIX = "WinLock-pair-v2".toByteArray(Charsets.US_ASCII)
private const val CODE_MODULUS = 1_000_000L
private const val CODE_LENGTH = 6

/** Exact bytes covered by the signature of an `unlock` message. */
fun unlockPayload(pcId: PcId, nonce: Nonce): ByteArray = payload(UNLOCK_PREFIX, pcId, nonce)

/** Exact bytes covered by the signature of a `lock` message. */
fun lockPayload(pcId: PcId, nonce: Nonce): ByteArray = payload(LOCK_PREFIX, pcId, nonce)

/** Exact bytes covered by the signature of a `pair` message, which vouches for the lock key. */
fun pairPayload(lockPublicKey: PhonePublicKey, pcId: PcId, nonce: Nonce): ByteArray =
    payload(PAIR_PREFIX + lockPublicKey.spki.toByteArray(), pcId, nonce)

fun keyIdOf(publicKey: PhonePublicKey): Bytes = Bytes.of(sha256(publicKey.spki.toByteArray()))

/** The 6 digits displayed by both sides during pairing. */
fun pairingCode(publicKey: PhonePublicKey, lockPublicKey: PhonePublicKey, pcId: PcId, nonce: Nonce): String {
    val hash = sha256(payload(publicKey.spki.toByteArray() + lockPublicKey.spki.toByteArray(), pcId, nonce))
    val number = ByteBuffer.wrap(hash).int.toUInt().toLong() % CODE_MODULUS
    return number.toString().padStart(CODE_LENGTH, '0')
}

private fun payload(prefix: ByteArray, pcId: PcId, nonce: Nonce): ByteArray =
    prefix + pcId.bytes.toByteArray() + nonce.bytes.toByteArray()

private fun sha256(bytes: ByteArray): ByteArray = MessageDigest.getInstance("SHA-256").digest(bytes)
