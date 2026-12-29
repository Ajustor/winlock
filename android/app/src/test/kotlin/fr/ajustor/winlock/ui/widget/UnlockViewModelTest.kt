package fr.ajustor.winlock.ui.widget

import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.FakeFingerprint
import fr.ajustor.winlock.domain.FakeKeys
import fr.ajustor.winlock.domain.FakeStore
import fr.ajustor.winlock.domain.FakeTransport
import fr.ajustor.winlock.domain.PcState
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
import org.junit.Before
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class UnlockViewModelTest {
    private val transport = FakeTransport()
    private val fingerprint = FakeFingerprint()
    private val store = FakeStore()
    private val viewModel by lazy { UnlockViewModel(store, UnlockUseCase(transport, FakeKeys(), fingerprint)) }

    @Before
    fun setMainDispatcher() = Dispatchers.setMain(UnconfinedTestDispatcher())

    @After
    fun resetMainDispatcher() = Dispatchers.resetMain()

    @Test
    fun `one prompt and one connection whatever the number of taps`() {
        val answer = CompletableDeferred<ByteArray>()
        fingerprint.gate = CompletableDeferred()
        transport.answer = { answer.await() }
        tap()
        assertEquals(UnlockStep.Fingerprint, viewModel.step.value)
        tap()
        fingerprint.gate?.complete(Unit)
        assertEquals(UnlockStep.Connecting, viewModel.step.value)
        tap()
        answer.complete(resultBody("none"))

        assertEquals(UnlockStep.Finished(PcState.UNLOCKED), viewModel.step.value)
        assertEquals(1, fingerprint.prompts)
        assertEquals(1, transport.connections)
    }

    @Test
    fun `another tap after a result tries again`() {
        transport.connectFailure = Failure.PC_UNREACHABLE
        tap()
        assertEquals(UnlockStep.Failed(Failure.PC_UNREACHABLE), viewModel.step.value)
        transport.connectFailure = null
        tap()
        assertEquals(UnlockStep.Finished(PcState.UNLOCKED), viewModel.step.value)
    }

    @Test
    fun `coming back to the front does not ask for the fingerprint again`() {
        fingerprint.failure = Failure.FINGERPRINT_CANCELLED
        viewModel.start()
        viewModel.start()
        assertEquals(UnlockStep.Cancelled, viewModel.step.value)
        assertEquals(1, fingerprint.prompts)
    }

    @Test
    fun `says when Windows waits for its PIN`() {
        transport.hello = helloBody("windowsLocked")
        tap()
        assertEquals(UnlockStep.Finished(PcState.WINDOWS_LOCKED), viewModel.step.value)
    }

    @Test
    fun `without a PC, asks for nothing`() {
        store.paired = null
        tap()
        assertEquals(UnlockStep.NoPc, viewModel.step.value)
        assertEquals(0, fingerprint.prompts)
    }

    /** What the activity does for a tap on the widget. */
    private fun tap() {
        viewModel.restart()
        viewModel.start()
    }
}
