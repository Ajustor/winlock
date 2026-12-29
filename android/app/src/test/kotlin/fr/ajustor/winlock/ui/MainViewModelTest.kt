package fr.ajustor.winlock.ui

import fr.ajustor.winlock.domain.COMPUTER
import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.FakeFingerprint
import fr.ajustor.winlock.domain.FakeKeys
import fr.ajustor.winlock.domain.FakeStore
import fr.ajustor.winlock.domain.FakeTransport
import fr.ajustor.winlock.domain.PAIRED_PC
import fr.ajustor.winlock.domain.PairUseCase
import fr.ajustor.winlock.domain.ReadStatusUseCase
import fr.ajustor.winlock.domain.UnlockUseCase
import fr.ajustor.winlock.domain.helloBody
import fr.ajustor.winlock.domain.resultBody
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.UnconfinedTestDispatcher
import kotlinx.coroutines.test.resetMain
import kotlinx.coroutines.test.setMain
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class MainViewModelTest {
    private val transport = FakeTransport()
    private val keys = FakeKeys()
    private val fingerprint = FakeFingerprint()
    private val store = FakeStore()

    @Before
    fun setMainDispatcher() = Dispatchers.setMain(UnconfinedTestDispatcher())

    @After
    fun resetMainDispatcher() = Dispatchers.resetMain()

    @Test
    fun `refresh shows the state of the PC`() {
        val viewModel = viewModel()
        val expectations = listOf(
            Triple("locked", PcStatus.LOCKED, true),
            Triple("unlocked", PcStatus.UNLOCKED, false),
            Triple("windowsLocked", PcStatus.WINDOWS_LOCKED, false),
        )
        for ((text, status, canUnlock) in expectations) {
            transport.hello = helloBody(text)
            viewModel.refresh()
            assertEquals(status, viewModel.state.value.status)
            assertEquals(canUnlock, viewModel.state.value.canUnlock)
        }
        assertEquals(0, fingerprint.prompts)
        assertEquals(0, transport.openConnections)
    }

    @Test
    fun `refresh out of range, then another PC`() {
        val viewModel = viewModel()
        transport.connectFailure = Failure.PC_UNREACHABLE
        viewModel.refresh()
        assertEquals(PcStatus.OUT_OF_RANGE, viewModel.state.value.status)
        assertTrue("the PC may come back", viewModel.state.value.canUnlock)

        transport.connectFailure = null
        transport.hello = helloBody(pcId = "AAAAAAAAAAAAAAAAAAAAAA==")
        viewModel.refresh()
        assertEquals(PcStatus.UNKNOWN, viewModel.state.value.status)
        assertEquals(Notice.Failed(Failure.WRONG_PC), viewModel.state.value.notice)
    }

    @Test
    fun `unlocks once whatever the number of taps`() {
        val viewModel = viewModel()
        fingerprint.gate = CompletableDeferred()
        viewModel.onUnlock()
        assertEquals(Operation.Unlocking, viewModel.state.value.operation)
        assertFalse(viewModel.state.value.canUnlock)

        viewModel.onUnlock()
        viewModel.refresh()
        assertEquals(1, fingerprint.prompts)
        assertEquals("no second connection during the prompt", 0, transport.connections)

        fingerprint.gate?.complete(Unit)
        assertEquals(PcStatus.UNLOCKED, viewModel.state.value.status)
        assertEquals(Notice.Unlocked, viewModel.state.value.notice)
        assertNull(viewModel.state.value.operation)
    }

    @Test
    fun `a failed unlock says why and allows another try`() {
        val viewModel = viewModel()
        viewModel.refresh()
        fingerprint.failure = Failure.FINGERPRINT_CANCELLED
        viewModel.onUnlock()
        assertEquals(Notice.Failed(Failure.FINGERPRINT_CANCELLED), viewModel.state.value.notice)
        assertEquals("nothing new about the PC", PcStatus.LOCKED, viewModel.state.value.status)
        assertTrue(viewModel.state.value.canUnlock)
    }

    @Test
    fun `without a PC, lists the bonded devices and pairs the chosen one`() {
        store.paired = null
        transport.hello = helloBody("unlocked")
        val answer = CompletableDeferred<ByteArray>()
        transport.answer = { answer.await() }
        val viewModel = viewModel()
        viewModel.refresh()
        assertEquals(listOf(COMPUTER), viewModel.state.value.devices)
        assertFalse(viewModel.state.value.canPair)

        viewModel.onSelect(COMPUTER)
        viewModel.onPair()
        assertEquals(Operation.Pairing("057441"), viewModel.state.value.operation)

        answer.complete(resultBody("none"))
        val state = viewModel.state.value
        assertEquals("PC-DE-TEST", state.pcName)
        assertFalse(state.choosingPc)
        assertEquals(Notice.Paired, state.notice)
        assertNull(state.operation)
    }

    @Test
    fun `leaving a pairing goes back to the paired PC`() {
        transport.hello = helloBody("unlocked")
        transport.answer = null
        val viewModel = viewModel()
        viewModel.onChooseAnotherPc()
        viewModel.onSelect(COMPUTER)
        viewModel.onPair()
        assertEquals(1, transport.openConnections)

        viewModel.onBack()
        assertEquals(0, transport.openConnections)
        assertNull(viewModel.state.value.operation)
        assertTrue(viewModel.state.value.choosingPc)

        viewModel.onBack()
        assertFalse(viewModel.state.value.choosingPc)
        assertEquals(PAIRED_PC, store.paired)
    }

    @Test
    fun `a missing permission is reported, then forgotten once granted`() {
        store.paired = null
        transport.notReady = Failure.BLUETOOTH_PERMISSION_MISSING
        val viewModel = viewModel()
        viewModel.refresh()
        assertTrue(viewModel.state.value.permissionMissing)

        transport.notReady = null
        viewModel.refresh()
        assertFalse(viewModel.state.value.permissionMissing)
        assertEquals(listOf(COMPUTER), viewModel.state.value.devices)
    }

    private fun viewModel() = MainViewModel(
        transport = transport,
        store = store,
        readStatus = ReadStatusUseCase(transport),
        unlock = UnlockUseCase(transport, keys, fingerprint),
        pair = PairUseCase(transport, keys, fingerprint, store, "Téléphone de test"),
    )
}
