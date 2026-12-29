package fr.ajustor.winlock.domain

import kotlin.time.Duration.Companion.seconds

/** The PC answers once the session is protected, which may take it about 10 seconds. */
private val LOCK_ANSWER_TIMEOUT = 12.seconds

/** @property alreadyLocked the PC was locked before this request, so nothing was sent. */
data class LockOutcome(val state: PcState, val alreadyLocked: Boolean)

/** Locks the paired PC, without a fingerprint. */
class LockUseCase(private val transport: PcTransport, private val keys: SigningKeys) {
    suspend fun execute(pc: PairedPc): LockOutcome {
        val key = pc.lockKey ?: throw WinLockException(Failure.LOCK_NEEDS_PAIRING)
        transport.checkReady()
        val signature = try {
            keys.prepare(key.alias)
        } catch (exception: WinLockException) {
            // This key does not depend on the fingerprints: the message about them would be wrong.
            val failure = if (exception.failure == Failure.KEY_INVALIDATED) Failure.LOCK_NEEDS_PAIRING else exception.failure
            throw WinLockException(failure, exception)
        }

        return transport.converse(pc.address) { hello ->
            if (hello.pcId != pc.pcId) throw WinLockException(Failure.WRONG_PC)
            if (hello.state == PcState.UNLOCKED) {
                val signed = keys.sign(signature, lockPayload(hello.pcId, hello.nonce))
                send(LockMessage(key.keyId, Bytes.of(signed)))
                LockOutcome(PcState.LOCKED, alreadyLocked = false)
            } else {
                LockOutcome(hello.state, alreadyLocked = true)
            }
        }
    }

    private suspend fun PcConnection.send(message: LockMessage) {
        try {
            request(message, LOCK_ANSWER_TIMEOUT)
        } catch (exception: WinLockException) {
            when (exception.failure) {
                Failure.PC_TIMEOUT, Failure.CONNECTION_LOST -> throw WinLockException(Failure.LOCK_UNCONFIRMED, exception)
                else -> throw exception
            }
        }
    }
}
