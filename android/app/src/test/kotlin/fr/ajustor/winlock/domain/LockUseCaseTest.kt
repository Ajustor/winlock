package fr.ajustor.winlock.domain

import kotlin.time.Duration.Companion.seconds
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class LockUseCaseTest {
    private val journal = mutableListOf<String>()
    private val transport = FakeTransport(journal).apply { hello = helloBody("unlocked") }
    private val keys = FakeKeys(journal)
    private val lock = LockUseCase(transport, keys)

    @Test
    fun `connects, signs with the lock key and sends`() = runTest {
        assertEquals(LockOutcome(PcState.LOCKED, alreadyLocked = false), lock.execute(PAIRED_PC))

        assertEquals(listOf("connect", "sign", "send"), journal)
        assertEquals(listOf("old-lock-key"), keys.preparedAliases)
        assertArrayEquals(TestVectors.bytes("lock", "payload"), keys.signedPayloads.single())
        val message = transport.sent.single()
        assertEquals("lock", message["type"])
        assertEquals(TestVectors.value("testOnlyLockKey", "keyId"), message["keyId"])
        assertEquals(0, transport.openConnections)
    }

    @Test
    fun `sends nothing to a PC that is already locked`() = runTest {
        for ((text, state) in listOf("locked" to PcState.LOCKED, "windowsLocked" to PcState.WINDOWS_LOCKED)) {
            transport.hello = helloBody(text)
            assertEquals(LockOutcome(state, alreadyLocked = true), lock.execute(PAIRED_PC))
        }
        assertNothingSigned()
        assertEquals(0, transport.openConnections)
    }

    @Test
    fun `an old pairing needs a new one, without connecting`() = runTest {
        assertSuspendFailure(Failure.LOCK_NEEDS_PAIRING) { lock.execute(PAIRED_PC_V1) }
        keys.prepareFailure = Failure.KEY_INVALIDATED
        assertFails(Failure.LOCK_NEEDS_PAIRING)
        assertEquals(0, transport.connections)
    }

    @Test
    fun `never signs for another PC or another version`() = runTest {
        transport.hello = helloBody("unlocked", pcId = "AAAAAAAAAAAAAAAAAAAAAA==")
        assertFails(Failure.WRONG_PC)
        transport.hello = helloBody("unlocked", version = 1)
        assertFails(Failure.UNSUPPORTED_VERSION)
        assertNothingSigned()
    }

    @Test
    fun `every failure is reported and closes the connection`() = runTest {
        transport.notReady = Failure.BLUETOOTH_PERMISSION_MISSING
        assertFails(Failure.BLUETOOTH_PERMISSION_MISSING)
        transport.notReady = null

        transport.connectFailure = Failure.PC_UNREACHABLE
        assertFails(Failure.PC_UNREACHABLE)
        transport.connectFailure = null

        keys.signFailure = Failure.KEY_UNAVAILABLE
        assertFails(Failure.KEY_UNAVAILABLE)
        keys.signFailure = null

        for ((reason, failure) in listOf(
            "unknownKey" to Failure.REFUSED_UNKNOWN_KEY,
            "invalidSignature" to Failure.REFUSED_INVALID_SIGNATURE,
            "internalError" to Failure.REFUSED_INTERNAL_ERROR,
        )) {
            transport.answer = { resultBody(reason) }
            assertFails(failure)
            transport.sent.clear()
        }
    }

    @Test
    fun `without an answer, the result is unknown`() = runTest {
        for (failure in listOf(Failure.PC_TIMEOUT, Failure.CONNECTION_LOST)) {
            transport.answer = { throw WinLockException(failure) }
            assertFails(Failure.LOCK_UNCONFIRMED)
            transport.sent.clear()
        }
        transport.sendFailure = Failure.CONNECTION_LOST
        assertFails(Failure.LOCK_UNCONFIRMED)
    }

    @Test
    fun `waits 12 seconds for the lock only`() = runTest {
        lock.execute(PAIRED_PC)
        assertEquals(listOf(5.seconds, 12.seconds), transport.timeouts)
        transport.timeouts.clear()
        transport.sent.clear()
        transport.hello = helloBody("locked")
        UnlockUseCase(transport, keys, FakeFingerprint()).execute(PAIRED_PC)
        assertEquals(listOf(5.seconds, 5.seconds), transport.timeouts)
    }

    private fun assertNothingSigned() {
        assertTrue(keys.signedPayloads.isEmpty())
        assertTrue(transport.sent.isEmpty())
    }

    private suspend fun assertFails(expected: Failure) {
        assertSuspendFailure(expected) { lock.execute(PAIRED_PC) }
        assertEquals(0, transport.openConnections)
    }
}
