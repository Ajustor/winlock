package fr.ajustor.winlock.ui.widget

import android.app.Application
import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import android.view.accessibility.AccessibilityManager
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.runtime.getValue
import androidx.fragment.app.FragmentActivity
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import fr.ajustor.winlock.WinLockApplication
import fr.ajustor.winlock.ui.BiometricFingerprintPrompt
import fr.ajustor.winlock.ui.MainActivity
import fr.ajustor.winlock.ui.WinLockTheme
import kotlin.time.Duration
import kotlin.time.Duration.Companion.milliseconds
import kotlin.time.Duration.Companion.seconds
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.launch

private val SUCCESS_DURATION = 2.seconds
private val FAILURE_DURATION = 7.seconds

/** Transparent: over the home screen, the fingerprint prompt, then the result for a moment. */
class UnlockActivity : FragmentActivity() {
    /** Not the prompt of the main screen, which stays attached to its own activity. */
    class PromptHolder(application: Application) : AndroidViewModel(application) {
        val prompt = BiometricFingerprintPrompt(application)
    }

    private val holder: PromptHolder by viewModels()
    private val viewModel: UnlockViewModel by viewModels {
        viewModelFactory { initializer { (application as WinLockApplication).createUnlockViewModel(holder.prompt) } }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val bars = SystemBarStyle.dark(Color.TRANSPARENT)
        enableEdgeToEdge(statusBarStyle = bars, navigationBarStyle = bars)
        holder.prompt.attach(this)
        setContent {
            val step by viewModel.step.collectAsStateWithLifecycle()
            WinLockTheme { UnlockOverlay(step, onOpenApp = ::openApp, onDismiss = ::finish) }
        }
        lifecycleScope.launch { viewModel.step.collectLatest(::closeAfter) }
    }

    /** Not earlier: Android cancels a prompt asked by an activity that is not in front yet. */
    override fun onResume() {
        super.onResume()
        viewModel.start()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        viewModel.restart()
    }

    /** An unlock in progress goes on; a result left behind does not wait for the user to come back. */
    override fun onStop() {
        super.onStop()
        val step = viewModel.step.value
        if (!isChangingConfigurations && step != UnlockStep.Fingerprint && step != UnlockStep.Connecting) finish()
    }

    override fun onDestroy() {
        holder.prompt.detach(this)
        super.onDestroy()
    }

    private suspend fun closeAfter(step: UnlockStep) {
        when (step) {
            UnlockStep.Ready, UnlockStep.Fingerprint, UnlockStep.Connecting -> return
            UnlockStep.Cancelled -> Unit
            UnlockStep.NoPc -> openApp()
            is UnlockStep.Finished -> delay(readable(SUCCESS_DURATION))
            is UnlockStep.Failed -> delay(readable(FAILURE_DURATION))
        }
        finish()
    }

    /** Longer for users who asked for it in the accessibility settings. */
    private fun readable(duration: Duration): Duration {
        val accessibility = getSystemService(AccessibilityManager::class.java)
        val millis = accessibility.getRecommendedTimeoutMillis(
            duration.inWholeMilliseconds.toInt(),
            AccessibilityManager.FLAG_CONTENT_TEXT,
        )
        return millis.milliseconds
    }

    private fun openApp() {
        startActivity(Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        finish()
    }
}
