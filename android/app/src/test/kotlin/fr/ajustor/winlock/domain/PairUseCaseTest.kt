package fr.ajustor.winlock.domain

import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class PairUseCaseTest {
    private val transport = FakeTransport().apply { hello = helloBody(state = "unlocked") }
    private val keys = FakeKeys()
    private val fingerprint = FakeFingerprint()
    private val store = FakeStore()
    private val codes = mutableListOf<String>()
    private val pair = PairUseCase(transport, keys, fingerprint, store, "Téléphone de test")

    @Test
    fun `stores the PC and drops both old keys once accepted`() = runTest {
        store.paired = PAIRED_PC.copy(name = "Ancien PC")
        val answer = CompletableDeferred<ByteArray>()
        transport.answer = { answer.await() }
        launch { pair.execute(COMPUTER, codes::add) }
        runCurrent()

        assertEquals("shown while the PC waits", listOf("419989"), codes)
        assertEquals("Ancien PC", store.paired?.name)
        assertEquals(setOf("old-key", "old-lock-key", "new-key", "new-lock-key"), keys.aliases)

        answer.complete(resultBody("none"))
        runCurrent()

        assertEquals(NEW_PC, store.paired)
        assertEquals(setOf("new-key", "new-lock-key"), keys.aliases)
        assertEquals("signed by the key that needs a fingerprint", listOf("new-key"), keys.preparedAliases)
        assertArrayEquals(TestVectors.bytes("pair", "payload"), keys.signedPayloads.single())
        val message = transport.sent.single()
        assertEquals("pair", message["type"])
        assertEquals("Téléphone de test", message["phoneName"])
        assertEquals(TestVectors.value("testOnlyKey", "publicKeySpki"), message["publicKey"])
        assertEquals(TestVectors.value("testOnlyLockKey", "publicKeySpki"), message["lockPublicKey"])
        assertEquals(0, transport.openConnections)
    }

    @Test
    fun `first pairing`() = runTest {
        store.paired = null
        keys.aliases.clear()
        assertEquals(NEW_PC, pair.execute(COMPUTER, codes::add))
        assertEquals(setOf("new-key", "new-lock-key"), keys.aliases)
    }

    @Test
    fun `replaces a pairing that had no lock key`() = runTest {
        store.paired = PAIRED_PC_V1
        keys.aliases.remove("old-lock-key")
        assertEquals(NEW_PC, pair.execute(COMPUTER, codes::add))
        assertEquals(setOf("new-key", "new-lock-key"), keys.aliases)
    }

    @Test
    fun `clears the keys of an attempt that was killed, never those in use`() = runTest {
        keys.aliases += setOf("killed-key", "killed-lock-key")
        keys.createFailure = Failure.KEY_UNAVAILABLE
        assertSuspendFailure(Failure.KEY_UNAVAILABLE) { pair.execute(COMPUTER, codes::add) }
        assertOldPairingKept()
    }

    @Test
    fun `a failure at any step keeps the old pairing`() = runTest {
        val steps: List<Pair<Failure, () -> Unit>> = listOf(
            Failure.BLUETOOTH_OFF to { transport.notReady = Failure.BLUETOOTH_OFF },
            Failure.PC_UNREACHABLE to { transport.connectFailure = Failure.PC_UNREACHABLE },
            Failure.UNREADABLE_ANSWER to { transport.hello = "{}".toByteArray() },
            Failure.UNSUPPORTED_VERSION to { transport.hello = helloBody("unlocked", version = 1) },
            Failure.PC_NOT_UNLOCKED_FOR_PAIRING to { transport.hello = helloBody("locked") },
            Failure.PC_NOT_UNLOCKED_FOR_PAIRING to { transport.hello = helloBody("windowsLocked") },
            Failure.FINGERPRINT_NOT_ENROLLED to { keys.createFailure = Failure.FINGERPRINT_NOT_ENROLLED },
            Failure.KEY_UNAVAILABLE to { keys.createLockFailure = Failure.KEY_UNAVAILABLE },
            Failure.KEY_UNAVAILABLE to { keys.prepareFailure = Failure.KEY_UNAVAILABLE },
            Failure.FINGERPRINT_CANCELLED to { fingerprint.failure = Failure.FINGERPRINT_CANCELLED },
            Failure.KEY_UNAVAILABLE to { keys.signFailure = Failure.KEY_UNAVAILABLE },
            Failure.CONNECTION_LOST to { transport.sendFailure = Failure.CONNECTION_LOST },
            Failure.PC_TIMEOUT to { transport.answer = { throw WinLockException(Failure.PC_TIMEOUT) } },
            Failure.REFUSED_PAIRING_REJECTED to { transport.answer = { resultBody("pairingRejected") } },
            Failure.REFUSED_OTHER to { transport.answer = { resultBody("somethingNew") } },
            Failure.UNREADABLE_ANSWER to { transport.answer = { "{}".toByteArray() } },
        )
        for ((failure, breakStep) in steps) {
            resetFakes()
            breakStep()
            assertSuspendFailure(failure) { pair.execute(COMPUTER, codes::add) }
            assertOldPairingKept()
        }
    }

    @Test
    fun `cancelling keeps the old pairing and closes the connection`() = runTest {
        transport.answer = null
        val job = launch { pair.execute(COMPUTER, codes::add) }
        runCurrent()
        assertEquals(1, transport.openConnections)

        job.cancel()
        runCurrent()

        assertOldPairingKept()
    }

    @Test
    fun `keys are kept when the accepted PC cannot be stored`() = runTest {
        store.failure = Failure.STORAGE_FAILED
        assertSuspendFailure(Failure.STORAGE_FAILED) { pair.execute(COMPUTER, codes::add) }
        assertEquals(PAIRED_PC, store.paired)
        assertTrue(keys.aliases.containsAll(PAIRED_PC.keyAliases))
    }

    private fun assertOldPairingKept() {
        assertEquals(PAIRED_PC, store.paired)
        assertEquals(setOf("old-key", "old-lock-key"), keys.aliases)
        assertEquals(0, transport.openConnections)
    }

    private fun resetFakes() {
        transport.notReady = null
        transport.connectFailure = null
        transport.sendFailure = null
        transport.hello = helloBody("unlocked")
        transport.answer = { resultBody("none") }
        transport.sent.clear()
        keys.createFailure = null
        keys.createLockFailure = null
        keys.prepareFailure = null
        keys.signFailure = null
        fingerprint.failure = null
    }
}
