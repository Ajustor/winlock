package fr.ajustor.winlock.data

import java.io.Closeable
import java.io.IOException
import java.util.concurrent.Executor
import kotlin.time.Duration
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withTimeoutOrNull

/**
 * Runs a blocking [block] on [executor]. A Bluetooth socket has no timeout and ignores interruptions:
 * closing [closeable] is the only way to stop it, so that is what the timeout and the cancellation do.
 *
 * @return null after [timeout].
 */
internal suspend fun <T : Any> blockingIo(
    executor: Executor,
    closeable: Closeable,
    timeout: Duration,
    block: () -> T,
): T? = withTimeoutOrNull(timeout) {
    suspendCancellableCoroutine { continuation ->
        // On the executor too: closing may block, and the caller may be the main thread.
        continuation.invokeOnCancellation { executor.execute { closeable.closeQuietly() } }
        executor.execute { continuation.resumeWith(runCatching(block)) }
    }
}

internal fun Closeable.closeQuietly() {
    try {
        close()
    } catch (_: IOException) {
        // Nothing left to release.
    }
}
