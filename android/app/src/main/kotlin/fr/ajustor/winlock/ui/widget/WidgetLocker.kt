package fr.ajustor.winlock.ui.widget

import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.LockUseCase
import fr.ajustor.winlock.domain.PairedPcStore
import fr.ajustor.winlock.domain.WinLockException
import kotlin.time.Duration.Companion.seconds
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

/**
 * Bounds the whole operation. Above the sum of its steps: turn 5 s, connection 10 s, `hello` 5 s, sending 5 s,
 * answer 12 s. Far below the 3 minutes that Android gives to the service.
 */
internal val LOCK_TIMEOUT = 40.seconds

/** Time to read a short text on the home screen. */
internal val RESULT_DURATION = 5.seconds

/** What the widget says in place of the name of the PC. */
sealed interface WidgetStatus {
    data object Idle : WidgetStatus

    data object Locking : WidgetStatus

    data object Locked : WidgetStatus

    data object AlreadyLocked : WidgetStatus

    data class Failed(val failure: Failure) : WidgetStatus

    /** Android refused to let the app work in the background. */
    data object NotAllowed : WidgetStatus
}

/** « Verrouiller » of the widget. Main thread only. */
class WidgetLocker(
    private val store: PairedPcStore,
    private val lock: LockUseCase,
    private val show: (WidgetStatus) -> Unit,
) {
    /** True until the PC has answered. */
    private var isLocking = false
    private var job: Job? = null

    /**
     * Locks the PC, shows the result for a moment, then calls [onIdle]. While a lock is running, another tap
     * does nothing: it would send a second request. While a result is shown, it starts a new lock.
     */
    fun onTap(scope: CoroutineScope, onIdle: () -> Unit) {
        if (isLocking) return
        job?.cancel()
        isLocking = true
        // Undispatched: a scope cancelled before the first line would leave `isLocking` set.
        job = scope.launch(start = CoroutineStart.UNDISPATCHED) {
            execute()
            onIdle()
        }
    }

    private suspend fun execute() {
        show(WidgetStatus.Locking)
        val result = try {
            attempt()
        } catch (exception: CancellationException) {
            show(WidgetStatus.Idle)
            throw exception
        } finally {
            isLocking = false
        }
        show(result)
        delay(RESULT_DURATION)
        show(WidgetStatus.Idle)
    }

    private suspend fun attempt(): WidgetStatus {
        // Idle shows what to do without a PC.
        val pc = store.load() ?: return WidgetStatus.Idle
        return try {
            val outcome = withTimeoutOrNull(LOCK_TIMEOUT) { lock.execute(pc) }
            when (outcome?.alreadyLocked) {
                null -> WidgetStatus.Failed(Failure.LOCK_UNCONFIRMED)
                true -> WidgetStatus.AlreadyLocked
                false -> WidgetStatus.Locked
            }
        } catch (exception: WinLockException) {
            WidgetStatus.Failed(exception.failure)
        }
    }
}
