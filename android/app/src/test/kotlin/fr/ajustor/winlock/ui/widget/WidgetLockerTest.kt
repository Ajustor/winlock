package fr.ajustor.winlock.ui.widget

import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.FakeKeys
import fr.ajustor.winlock.domain.FakeStore
import fr.ajustor.winlock.domain.FakeTransport
import fr.ajustor.winlock.domain.LockUseCase
import fr.ajustor.winlock.domain.PAIRED_PC_V1
import fr.ajustor.winlock.domain.helloBody
import fr.ajustor.winlock.domain.resultBody
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancel
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceUntilIdle
import kotlinx.coroutines.test.currentTime
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class WidgetLockerTest {
    private val transport = FakeTransport().apply { hello = helloBody("unlocked") }
    private val store = FakeStore()
    private val shown = mutableListOf<WidgetStatus>()
    private var idles = 0
    private val locker = WidgetLocker(store, LockUseCase(transport, FakeKeys()), shown::add)

    @Test
    fun `shows the lock, its result for a moment, then nothing`() = runTest {
        tap()
        runCurrent()
        assertEquals(listOf(WidgetStatus.Locking, WidgetStatus.Locked), shown)
        assertEquals("the service stays for the result", 0, idles)

        advanceUntilIdle()
        assertEquals(listOf(WidgetStatus.Locking, WidgetStatus.Locked, WidgetStatus.Idle), shown)
        assertEquals(RESULT_DURATION.inWholeMilliseconds, currentTime)
        assertEquals("the service stops once", 1, idles)
    }

    @Test
    fun `repeated taps send one request`() = runTest {
        val answer = CompletableDeferred<ByteArray>()
        transport.answer = { answer.await() }
        repeat(3) { tap() }
        runCurrent()
        repeat(3) { tap() }
        runCurrent()
        assertEquals(listOf(WidgetStatus.Locking), shown)

        answer.complete(resultBody("none"))
        advanceUntilIdle()
        assertEquals(1, transport.connections)
        assertEquals("lock", transport.sent.single()["type"])
        assertEquals(listOf(WidgetStatus.Locking, WidgetStatus.Locked, WidgetStatus.Idle), shown)
        assertEquals(1, idles)
    }

    @Test
    fun `a tap on a result starts again, and is not stopped by the end of the first one`() = runTest {
        tap()
        runCurrent()
        transport.hello = helloBody("locked")
        transport.sent.clear()
        tap()
        advanceUntilIdle()
        assertEquals(
            listOf(
                WidgetStatus.Locking,
                WidgetStatus.Locked,
                WidgetStatus.Locking,
                WidgetStatus.AlreadyLocked,
                WidgetStatus.Idle,
            ),
            shown,
        )
        assertEquals(1, idles)
    }

    @Test
    fun `errors are shown, then go away`() = runTest {
        transport.notReady = Failure.BLUETOOTH_OFF
        tap()
        advanceUntilIdle()
        assertEquals(listOf(WidgetStatus.Locking, WidgetStatus.Failed(Failure.BLUETOOTH_OFF), WidgetStatus.Idle), shown)

        store.paired = PAIRED_PC_V1
        tap()
        advanceUntilIdle()
        assertTrue(WidgetStatus.Failed(Failure.LOCK_NEEDS_PAIRING) in shown)
    }

    @Test
    fun `an endless connection is cut`() = runTest {
        transport.answer = null
        tap()
        advanceUntilIdle()
        val unknown = WidgetStatus.Failed(Failure.LOCK_UNCONFIRMED)
        assertEquals(listOf(WidgetStatus.Locking, unknown, WidgetStatus.Idle), shown)
        assertEquals((LOCK_TIMEOUT + RESULT_DURATION).inWholeMilliseconds, currentTime)
        assertEquals(0, transport.openConnections)
    }

    @Test
    fun `stopping the service goes back to idle, closes the connection and allows another lock`() = runTest {
        transport.answer = null
        val service = CoroutineScope(coroutineContext + Job())
        locker.onTap(service) { idles++ }
        runCurrent()
        service.cancel()
        runCurrent()
        assertEquals(listOf(WidgetStatus.Locking, WidgetStatus.Idle), shown)
        assertEquals(0, transport.openConnections)

        transport.sent.clear()
        transport.answer = { resultBody("none") }
        tap()
        advanceUntilIdle()
        assertTrue(WidgetStatus.Locked in shown)
    }

    @Test
    fun `without a pairing, nothing is sent`() = runTest {
        store.paired = null
        tap()
        advanceUntilIdle()
        assertEquals(WidgetStatus.Idle, shown.last())
        assertEquals(0, transport.connections)
    }

    private fun TestScope.tap() = locker.onTap(this) { idles++ }
}
