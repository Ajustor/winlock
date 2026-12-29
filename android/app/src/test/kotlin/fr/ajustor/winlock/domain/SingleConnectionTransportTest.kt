package fr.ajustor.winlock.domain

import kotlin.time.Duration.Companion.seconds
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.async
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class SingleConnectionTransportTest {
    private val inner = FakeTransport()
    private val transport = SingleConnectionTransport(inner)

    @Test
    fun `the second connection waits for the first one to close`() = runTest {
        val first = transport.connect(COMPUTER.address)
        val second = async { transport.connect(COMPUTER.address) }
        runCurrent()
        assertFalse(second.isCompleted)
        assertEquals(1, inner.connections)

        first.close()
        // Closing twice must not give the turn of the second one away.
        first.close()
        runCurrent()
        assertTrue(second.isCompleted)
        assertEquals(1, inner.openConnections)
        assertSuspendFailure(Failure.PHONE_BUSY) { transport.connect(COMPUTER.address) }
        second.await().close()
    }

    @Test
    fun `the use cases of the app and of the widget take turns`() = runTest {
        inner.hello = helloBody("unlocked")
        val answer = CompletableDeferred<ByteArray>()
        inner.answer = { answer.await() }
        val fromWidget = async { LockUseCase(transport, FakeKeys()).execute(PAIRED_PC) }
        runCurrent()
        val fromApp = async { ReadStatusUseCase(transport).execute(PAIRED_PC) }
        runCurrent()
        assertEquals(1, inner.connections)
        assertFalse(fromApp.isCompleted)

        inner.sent.clear()
        inner.hello = helloBody("locked")
        answer.complete(resultBody("none"))
        assertEquals(PcState.LOCKED, fromWidget.await().state)
        assertEquals(PcState.LOCKED, fromApp.await())
        assertEquals(2, inner.connections)
        assertEquals(0, inner.openConnections)
    }

    @Test
    fun `gives up when the current connection lasts`() = runTest {
        val first = transport.connect(COMPUTER.address)
        assertSuspendFailure(Failure.PHONE_BUSY) { transport.connect(COMPUTER.address) }
        assertEquals(1, inner.connections)
        first.close()
        transport.connect(COMPUTER.address).close()
        assertEquals(0, inner.openConnections)
    }

    @Test
    fun `a failed or cancelled attempt frees its turn`() = runTest {
        inner.connectFailure = Failure.PC_UNREACHABLE
        assertSuspendFailure(Failure.PC_UNREACHABLE) { transport.connect(COMPUTER.address) }
        inner.connectFailure = null

        val first = transport.connect(COMPUTER.address)
        val waiting = launch { transport.connect(COMPUTER.address) }
        advanceTimeBy(1.seconds)
        waiting.cancel()
        runCurrent()
        first.close()

        transport.connect(COMPUTER.address).close()
        assertEquals(2, inner.connections)
    }
}
