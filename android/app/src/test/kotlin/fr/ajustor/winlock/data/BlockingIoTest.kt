package fr.ajustor.winlock.data

import java.io.Closeable
import java.io.IOException
import java.util.concurrent.CountDownLatch
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit
import kotlin.time.Duration.Companion.milliseconds
import kotlin.time.Duration.Companion.minutes
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.cancelAndJoin
import kotlinx.coroutines.launch
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class BlockingIoTest {
    private val executor = Executors.newCachedThreadPool()
    private val socket = FakeSocket()

    @After
    fun stop() {
        executor.shutdownNow()
    }

    @Test
    fun `returns the result and leaves the socket open`() = runBlocking {
        assertEquals(3, blockingIo(executor, socket, 1.minutes) { 3 })
        assertEquals(1, socket.closed.count)
    }

    @Test
    fun `passes the exception on`() {
        assertThrows(IOException::class.java) {
            runBlocking { blockingIo<Int>(executor, socket, 1.minutes) { throw IOException() } }
        }
    }

    @Test
    fun `the timeout closes the socket, which frees the thread`() = runBlocking {
        assertNull(blockingIo(executor, socket, 50.milliseconds, socket::blockUntilClosed))
        assertTrue(socket.released.await(5, TimeUnit.SECONDS))
    }

    @Test
    fun `the cancellation closes the socket, which frees the thread`() = runBlocking {
        val job = launch(Dispatchers.Default, CoroutineStart.UNDISPATCHED) {
            blockingIo(executor, socket, 1.minutes, socket::blockUntilClosed)
        }
        job.cancelAndJoin()
        assertTrue(socket.released.await(5, TimeUnit.SECONDS))
    }

    /** Like a Bluetooth socket: only `close` ends a read. */
    private class FakeSocket : Closeable {
        val closed = CountDownLatch(1)
        val released = CountDownLatch(1)

        fun blockUntilClosed() {
            closed.await()
            released.countDown()
            throw IOException("socket closed")
        }

        override fun close() = closed.countDown()
    }
}
