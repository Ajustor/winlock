package fr.ajustor.winlock.domain

import kotlin.time.Duration.Companion.minutes
import kotlin.time.Duration.Companion.seconds
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.withContext

/** The PC closes its pairing window after 2 minutes; the margin lets its answer arrive. */
private val CONFIRMATION_TIMEOUT = 2.minutes + 10.seconds

/** Pairs a PC. Until the PC accepts, the previous pairing and its key are left untouched. */
class PairUseCase(
    private val transport: PcTransport,
    private val keys: SigningKeys,
    private val fingerprint: FingerprintPrompt,
    private val store: PairedPcStore,
    private val phoneName: String,
) {
    /** @param onCode called with the 6 digits while the PC waits for its user. */
    suspend fun execute(device: BondedDevice, onCode: (String) -> Unit): PairedPc {
        transport.checkReady()
        return transport.converse(device.address) { hello ->
            // The PC would refuse anyway: say it before creating a key and asking for a fingerprint.
            if (hello.state != PcState.UNLOCKED) throw WinLockException(Failure.PC_NOT_UNLOCKED_FOR_PAIRING)

            val previousAlias = store.load()?.keyAlias
            // Keys left by an attempt that was killed.
            keys.deleteAllExcept(previousAlias)
            val key = keys.create()
            var accepted = false
            try {
                val signature = keys.prepare(key.alias)
                fingerprint.authorize(signature, FingerprintPurpose.PAIR)
                val signed = keys.sign(signature, pairPayload(hello.pcId, hello.nonce))
                request(PairMessage(key.publicKey, phoneName, Bytes.of(signed)), CONFIRMATION_TIMEOUT) {
                    onCode(pairingCode(key.publicKey, hello.pcId, hello.nonce))
                }
                accepted = true
            } finally {
                if (!accepted) withContext(NonCancellable) { keys.deleteAllExcept(previousAlias) }
            }

            // The PC has already replaced its phone: from here, cancelling would lose the new key.
            withContext(NonCancellable) {
                val name = hello.pcName.ifBlank { device.name }
                val pc = PairedPc(hello.pcId, name, device.address, key.alias, keyIdOf(key.publicKey))
                store.save(pc)
                keys.deleteAllExcept(key.alias)
                pc
            }
        }
    }
}
