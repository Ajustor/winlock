package fr.ajustor.winlock.domain

import kotlin.time.Duration
import kotlin.time.Duration.Companion.seconds
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.withTimeoutOrNull

/** Long enough for a status check to end, not for a pairing that waits for its user. */
private val TURN_TIMEOUT = 5.seconds

/** Lets one connection live at a time: the app and the widget share this object. */
class SingleConnectionTransport(private val transport: PcTransport) : PcTransport by transport {
    private val turn = Mutex()

    /** Fails with [Failure.PHONE_BUSY] when the current connection lasts. */
    override suspend fun connect(address: String): PcConnection {
        // A variable, not the result of the block: the timeout may hit just after the turn was taken.
        var taken = false
        try {
            withTimeoutOrNull(TURN_TIMEOUT) {
                turn.lock()
                taken = true
            }
            if (!taken) throw WinLockException(Failure.PHONE_BUSY)
            return Connection(transport.connect(address))
        } catch (exception: Throwable) {
            if (taken) turn.unlock()
            throw exception
        }
    }

    private inner class Connection(private val connection: PcConnection) : PcConnection {
        private var closed = false

        override suspend fun receive(timeout: Duration): ByteArray = connection.receive(timeout)

        override suspend fun send(body: ByteArray) = connection.send(body)

        override suspend fun close() {
            if (closed) return
            closed = true
            try {
                connection.close()
            } finally {
                turn.unlock()
            }
        }
    }
}
