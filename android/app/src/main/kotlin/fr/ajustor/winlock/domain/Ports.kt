package fr.ajustor.winlock.domain

import java.security.Signature
import kotlin.time.Duration

/** Device already paired in the Android settings. */
data class BondedDevice(val address: String, val name: String, val isComputer: Boolean)

/** The PC this phone unlocks. */
data class PairedPc(
    val pcId: PcId,
    val name: String,
    val address: String,
    val keyAlias: String,
    val keyId: Bytes,
)

/** Unless they say otherwise, the functions of the ports throw [WinLockException] when they fail. */
interface PcTransport {
    /** Fails when Bluetooth is missing, off, or not allowed. */
    fun checkReady()

    suspend fun bondedDevices(): List<BondedDevice>

    suspend fun connect(address: String): PcConnection
}

interface PcConnection {
    /** Next frame body. The connection is unusable after a failure. */
    suspend fun receive(timeout: Duration): ByteArray

    suspend fun send(body: ByteArray)

    suspend fun close()
}

data class SigningKey(val alias: String, val publicKey: PhonePublicKey)

interface SigningKeys {
    /** Creates a key next to the existing ones. */
    suspend fun create(): SigningKey

    /** Signature that still needs a fingerprint. Fails with [Failure.KEY_INVALIDATED] for a dead key. */
    suspend fun prepare(alias: String): Signature

    suspend fun sign(authorized: Signature, payload: ByteArray): ByteArray

    /** Best effort, never fails: a key left behind is harmless and goes away at the next pairing. */
    suspend fun deleteAllExcept(alias: String?)
}

enum class FingerprintPurpose { UNLOCK, PAIR }

interface FingerprintPrompt {
    /** Returns once a fingerprint allowed one use of [signature]. */
    suspend fun authorize(signature: Signature, purpose: FingerprintPurpose)
}

interface PairedPcStore {
    fun load(): PairedPc?

    suspend fun save(pc: PairedPc)
}
