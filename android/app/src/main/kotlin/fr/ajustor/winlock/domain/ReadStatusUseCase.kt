package fr.ajustor.winlock.domain

/** Reads the state of the paired PC without asking for anything. */
class ReadStatusUseCase(private val transport: PcTransport) {
    suspend fun execute(pc: PairedPc): PcState {
        transport.checkReady()
        return transport.converse(pc.address) { hello ->
            if (hello.pcId != pc.pcId) throw WinLockException(Failure.WRONG_PC)
            hello.state
        }
    }
}
