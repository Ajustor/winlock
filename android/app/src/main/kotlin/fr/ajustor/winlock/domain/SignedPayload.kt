package fr.ajustor.winlock.domain

import java.nio.ByteBuffer
import java.security.MessageDigest

private const val UNLOCK_PREFIX = "WinLock-unlock-v1"
private const val PAIR_PREFIX = "WinLock-pair-v1"
private const val CODE_MODULUS = 1_000_000L
private const val CODE_LENGTH = 6

/** Exact bytes covered by the signature of an `unlock` message. */
fun unlockPayload(pcId: PcId, nonce: Nonce): ByteArray = payload(UNLOCK_PREFIX, pcId, nonce)

/** Exact bytes covered by the signature of a `pair` message. */
fun pairPayload(pcId: PcId, nonce: Nonce): ByteArray = payload(PAIR_PREFIX, pcId, nonce)

fun keyIdOf(publicKey: PhonePublicKey): Bytes = Bytes.of(sha256(publicKey.spki.toByteArray()))

/** The 6 digits displayed by both sides during pairing. */
fun pairingCode(publicKey: PhonePublicKey, pcId: PcId, nonce: Nonce): String {
    val hash = sha256(publicKey.spki.toByteArray() + pcId.bytes.toByteArray() + nonce.bytes.toByteArray())
    val number = ByteBuffer.wrap(hash).int.toUInt().toLong() % CODE_MODULUS
    return number.toString().padStart(CODE_LENGTH, '0')
}

private fun payload(prefix: String, pcId: PcId, nonce: Nonce): ByteArray =
    prefix.toByteArray(Charsets.US_ASCII) + pcId.bytes.toByteArray() + nonce.bytes.toByteArray()

private fun sha256(bytes: ByteArray): ByteArray = MessageDigest.getInstance("SHA-256").digest(bytes)
