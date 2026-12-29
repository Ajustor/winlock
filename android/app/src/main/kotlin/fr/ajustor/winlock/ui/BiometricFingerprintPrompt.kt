package fr.ajustor.winlock.ui

import android.content.Context
import androidx.biometric.BiometricManager.Authenticators.BIOMETRIC_STRONG
import androidx.biometric.BiometricPrompt
import androidx.core.content.ContextCompat
import androidx.fragment.app.FragmentActivity
import fr.ajustor.winlock.R
import fr.ajustor.winlock.domain.Failure
import fr.ajustor.winlock.domain.FingerprintPrompt
import fr.ajustor.winlock.domain.FingerprintPurpose
import fr.ajustor.winlock.domain.WinLockException
import java.security.Signature
import kotlin.coroutines.resume
import kotlin.coroutines.resumeWithException
import kotlinx.coroutines.CancellableContinuation
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.suspendCancellableCoroutine
import kotlinx.coroutines.withContext

/**
 * System fingerprint prompt. The operation that waits for it outlives the activity, so that a rotation
 * does not lose it: each new activity takes over through [attach].
 */
class BiometricFingerprintPrompt(private val context: Context) : FingerprintPrompt {
    private var activity: FragmentActivity? = null
    private var prompt: BiometricPrompt? = null
    private var pending: CancellableContinuation<Unit>? = null

    private val callback = object : BiometricPrompt.AuthenticationCallback() {
        override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult) {
            takePending()?.resume(Unit)
        }

        override fun onAuthenticationError(errorCode: Int, errString: CharSequence) {
            takePending()?.resumeWithException(WinLockException(failureOf(errorCode)))
        }
    }

    /** To call from `onCreate`: creating the prompt there reconnects it to one that is still displayed. */
    fun attach(activity: FragmentActivity) {
        this.activity = activity
        prompt = BiometricPrompt(activity, ContextCompat.getMainExecutor(activity), callback)
    }

    fun detach(activity: FragmentActivity) {
        if (this.activity === activity) {
            this.activity = null
            prompt = null
        }
    }

    override suspend fun authorize(signature: Signature, purpose: FingerprintPurpose): Unit = withContext(Dispatchers.Main) {
        val prompt = prompt
        // In the background, authenticate() would do nothing and never call back.
        if (prompt == null || activity?.supportFragmentManager?.isStateSaved != false) {
            throw WinLockException(Failure.FINGERPRINT_CANCELLED)
        }
        suspendCancellableCoroutine<Unit> { continuation ->
            pending = continuation
            continuation.invokeOnCancellation {
                ContextCompat.getMainExecutor(context).execute {
                    if (pending === continuation) {
                        pending = null
                        this@BiometricFingerprintPrompt.prompt?.cancelAuthentication()
                    }
                }
            }
            prompt.authenticate(promptInfo(purpose), BiometricPrompt.CryptoObject(signature))
        }
    }

    private fun promptInfo(purpose: FingerprintPurpose): BiometricPrompt.PromptInfo {
        val title = when (purpose) {
            FingerprintPurpose.UNLOCK -> R.string.prompt_unlock_title
            FingerprintPurpose.PAIR -> R.string.prompt_pair_title
        }
        return BiometricPrompt.PromptInfo.Builder()
            .setTitle(context.getString(title))
            .setNegativeButtonText(context.getString(R.string.prompt_cancel))
            .setAllowedAuthenticators(BIOMETRIC_STRONG)
            .build()
    }

    private fun takePending(): CancellableContinuation<Unit>? = pending.also { pending = null }

    private fun failureOf(errorCode: Int): Failure = when (errorCode) {
        BiometricPrompt.ERROR_USER_CANCELED,
        BiometricPrompt.ERROR_NEGATIVE_BUTTON,
        BiometricPrompt.ERROR_CANCELED,
        BiometricPrompt.ERROR_TIMEOUT,
        -> Failure.FINGERPRINT_CANCELLED

        BiometricPrompt.ERROR_LOCKOUT -> Failure.FINGERPRINT_LOCKED_OUT
        BiometricPrompt.ERROR_LOCKOUT_PERMANENT -> Failure.FINGERPRINT_LOCKED_OUT_PERMANENTLY
        BiometricPrompt.ERROR_NO_BIOMETRICS -> Failure.FINGERPRINT_NOT_ENROLLED
        else -> Failure.FINGERPRINT_UNAVAILABLE
    }
}
