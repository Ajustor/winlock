package fr.ajustor.winlock.domain

import java.util.Base64
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class UnlockUseCaseTest {
    private val journal = mutableListOf<String>()
    private val transport = FakeTransport(journal)
    private val keys = FakeKeys(journal)
    private val fingerprint = FakeFingerprint(journal)
    private val unlock = UnlockUseCase(transport, keys, fingerprint)

    @Test
    fun `asks for the fingerprint, then connects and signs`() = runTest {
        assertEquals(PcState.UNLOCKED, unlock.execute(PAIRED_PC))

        assertEquals(listOf("fingerprint UNLOCK", "connect", "sign", "send"), journal)
        assertArrayEquals(TestVectors.bytes("unlock", "payload"), keys.signedPayloads.single())
        assertEquals(listOf("old-key"), keys.preparedAliases)
        val message = transport.sent.single()
        assertEquals("unlock", message["type"])
        assertEquals(Base64.getEncoder().encodeToString(TestVectors.keyId.toByteArray()), message["keyId"])
        assertEquals(0, transport.openConnections)
    }

    @Test
    fun `a pairing made before the lock key still unlocks`() = runTest {
        assertEquals(PcState.UNLOCKED, unlock.execute(PAIRED_PC_V1))
        assertEquals("unlock", transport.sent.single()["type"])
    }

    @Test
    fun `tells when the fingerprint is accepted`() = runTest {
        unlock.execute(PAIRED_PC) { journal += "authorized" }
        assertEquals(listOf("fingerprint UNLOCK", "authorized", "connect"), journal.take(3))
    }

    @Test
    fun `never signs for another PC`() = runTest {
        transport.hello = helloBody(pcId = "AAAAAAAAAAAAAAAAAAAAAA==")
        assertFails(Failure.WRONG_PC)
        assertNothingSigned()
    }

    @Test
    fun `never signs for another version`() = runTest {
        transport.hello = helloBody(version = 1)
        assertFails(Failure.UNSUPPORTED_VERSION)
        assertNothingSigned()
    }

    @Test
    fun `never signs when there is nothing to unlock`() = runTest {
        for ((text, state) in listOf("unlocked" to PcState.UNLOCKED, "windowsLocked" to PcState.WINDOWS_LOCKED)) {
            transport.hello = helloBody(state = text)
            assertEquals(state, unlock.execute(PAIRED_PC))
            assertNothingSigned()
        }
    }

    @Test
    fun `no prompt when Bluetooth or the key is unusable`() = runTest {
        transport.notReady = Failure.BLUETOOTH_OFF
        assertFails(Failure.BLUETOOTH_OFF)
        transport.notReady = null
        keys.prepareFailure = Failure.KEY_INVALIDATED
        assertFails(Failure.KEY_INVALIDATED)

        assertEquals(0, fingerprint.prompts)
        assertEquals(0, transport.connections)
    }

    @Test
    fun `no connection without a fingerprint`() = runTest {
        fingerprint.failure = Failure.FINGERPRINT_CANCELLED
        assertFails(Failure.FINGERPRINT_CANCELLED)
        assertEquals(0, transport.connections)
    }

    @Test
    fun `failures after the fingerprint close the connection`() = runTest {
        transport.connectFailure = Failure.PC_UNREACHABLE
        assertFails(Failure.PC_UNREACHABLE)
        transport.connectFailure = null

        transport.hello = "{}".toByteArray()
        assertFails(Failure.UNREADABLE_ANSWER)
        transport.hello = resultBody("none")
        assertFails(Failure.UNREADABLE_ANSWER)
        transport.hello = helloBody()

        keys.signFailure = Failure.KEY_UNAVAILABLE
        assertFails(Failure.KEY_UNAVAILABLE)
        keys.signFailure = null

        transport.sendFailure = Failure.CONNECTION_LOST
        assertFails(Failure.CONNECTION_LOST)
        transport.sendFailure = null

        transport.answer = { resultBody("unknownKey") }
        assertFails(Failure.REFUSED_UNKNOWN_KEY)
        transport.sent.clear()
        transport.answer = { resultBody("notLocked") }
        assertFails(Failure.REFUSED_NOT_LOCKED)
        transport.sent.clear()
        transport.answer = { helloBody() }
        assertFails(Failure.UNREADABLE_ANSWER)
        transport.sent.clear()
        transport.answer = { throw WinLockException(Failure.PC_TIMEOUT) }
        assertFails(Failure.PC_TIMEOUT)
    }

    private fun assertNothingSigned() {
        assertTrue(keys.signedPayloads.isEmpty())
        assertTrue(transport.sent.isEmpty())
    }

    private suspend fun assertFails(expected: Failure) {
        assertSuspendFailure(expected) { unlock.execute(PAIRED_PC) }
        assertEquals(0, transport.openConnections)
    }
}

suspend fun assertSuspendFailure(expected: Failure, block: suspend () -> Unit) {
    val failure = try {
        block()
        null
    } catch (exception: WinLockException) {
        exception.failure
    }
    assertEquals(expected, failure)
}
