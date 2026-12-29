package fr.ajustor.winlock.domain

/** Unlocks the paired PC with one fingerprint. */
class UnlockUseCase(
    private val transport: PcTransport,
    private val keys: SigningKeys,
    private val fingerprint: FingerprintPrompt,
) {
    /**
     * Returns the state of the PC: [PcState.UNLOCKED] when it accepted, or its current state when there
     * was nothing to unlock, in which case nothing is signed.
     *
     * @param onAuthorized called once the fingerprint is accepted, before connecting.
     */
    suspend fun execute(pc: PairedPc, onAuthorized: () -> Unit = {}): PcState {
        // Before the prompt: no point in asking for a fingerprint that cannot be used.
        transport.checkReady()
        val signature = keys.prepare(pc.keyAlias)
        fingerprint.authorize(signature, FingerprintPurpose.UNLOCK)
        onAuthorized()

        // After the prompt: the nonce lives 30 s, however long the user took.
        return transport.converse(pc.address) { hello ->
            if (hello.pcId != pc.pcId) throw WinLockException(Failure.WRONG_PC)
            if (hello.state == PcState.LOCKED) {
                val signed = keys.sign(signature, unlockPayload(hello.pcId, hello.nonce))
                request(UnlockMessage(pc.keyId, Bytes.of(signed)), ANSWER_TIMEOUT)
                PcState.UNLOCKED
            } else {
                hello.state
            }
        }
    }
}
