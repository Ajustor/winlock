package fr.ajustor.winlock.domain

import kotlin.time.Duration
import kotlin.time.Duration.Companion.seconds
import kotlinx.coroutines.NonCancellable
import kotlinx.coroutines.withContext

internal val ANSWER_TIMEOUT = 5.seconds

/** Opens a connection, reads its `hello`, and always closes. */
internal suspend fun <T> PcTransport.converse(address: String, block: suspend PcConnection.(HelloMessage) -> T): T {
    val connection = connect(address)
    try {
        val hello = MessageCodec.decode(connection.receive(ANSWER_TIMEOUT)) as? HelloMessage
            ?: throw WinLockException(Failure.UNREADABLE_ANSWER)
        return connection.block(hello)
    } finally {
        withContext(NonCancellable) { connection.close() }
    }
}

/** Sends the single request of the connection. Returns only if the PC accepted it. */
internal suspend fun PcConnection.request(message: PhoneMessage, timeout: Duration, onSent: () -> Unit = {}) {
    send(MessageCodec.encode(message))
    onSent()
    when (val answer = MessageCodec.decode(receive(timeout))) {
        ResultMessage.Accepted -> Unit
        is ResultMessage.Refused -> throw WinLockException(answer.failure)
        is HelloMessage -> throw WinLockException(Failure.UNREADABLE_ANSWER)
    }
}
