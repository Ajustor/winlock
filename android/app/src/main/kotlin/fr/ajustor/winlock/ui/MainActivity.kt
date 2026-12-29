package fr.ajustor.winlock.ui

import android.Manifest
import android.bluetooth.BluetoothAdapter
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.Color
import android.os.Bundle
import androidx.activity.SystemBarStyle
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.viewModels
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalContext
import androidx.core.content.ContextCompat
import androidx.fragment.app.FragmentActivity
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.LifecycleStartEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import fr.ajustor.winlock.WinLockApplication

/** A FragmentActivity because the fingerprint prompt needs one. */
class MainActivity : FragmentActivity() {
    private val app: WinLockApplication get() = application as WinLockApplication

    private val viewModel: MainViewModel by viewModels {
        viewModelFactory { initializer { app.createMainViewModel() } }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val bars = SystemBarStyle.dark(Color.TRANSPARENT)
        enableEdgeToEdge(statusBarStyle = bars, navigationBarStyle = bars)
        app.fingerprintPrompt.attach(this)
        // A force-stop cancels the PendingIntents of the widgets. Opening the app gives them new ones.
        app.widgets.refresh()
        setContent {
            WinLockTheme { WinLockApp(viewModel) }
        }
    }

    override fun onDestroy() {
        app.fingerprintPrompt.detach(this)
        super.onDestroy()
    }
}

@Composable
private fun WinLockApp(viewModel: MainViewModel) {
    val state by viewModel.state.collectAsStateWithLifecycle()
    val permissionRequest = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {
        viewModel.refresh()
    }
    val requestPermission = { permissionRequest.launch(Manifest.permission.BLUETOOTH_CONNECT) }

    // Asked once by itself, then only when the user presses a button.
    var permissionAsked by rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(state.permissionMissing) {
        if (state.permissionMissing && !permissionAsked) {
            permissionAsked = true
            requestPermission()
        }
    }

    LifecycleResumeEffect(viewModel) {
        viewModel.refresh()
        onPauseOrDispose { }
    }
    BluetoothSwitchEffect(viewModel::refresh)
    BackHandler(enabled = state.replacingPc || state.operation is Operation.Pairing, onBack = viewModel::onBack)

    WinLockScreen(
        state = state,
        actions = ScreenActions(
            act = { action -> if (state.permissionMissing) requestPermission() else viewModel.onAction(action) },
            refresh = viewModel::refresh,
            chooseAnotherPc = viewModel::onChooseAnotherPc,
            select = viewModel::onSelect,
            pair = viewModel::onPair,
            allowBluetooth = requestPermission,
        ),
    )
}

/** The Bluetooth switch of the quick settings does not pause the activity: it has to be listened to. */
@Composable
private fun BluetoothSwitchEffect(onSwitched: () -> Unit) {
    val context = LocalContext.current
    LifecycleStartEffect(context) {
        val receiver = object : BroadcastReceiver() {
            override fun onReceive(context: Context, intent: Intent) {
                val state = intent.getIntExtra(BluetoothAdapter.EXTRA_STATE, BluetoothAdapter.ERROR)
                if (state == BluetoothAdapter.STATE_ON || state == BluetoothAdapter.STATE_OFF) onSwitched()
            }
        }
        ContextCompat.registerReceiver(
            context,
            receiver,
            IntentFilter(BluetoothAdapter.ACTION_STATE_CHANGED),
            ContextCompat.RECEIVER_NOT_EXPORTED,
        )
        onStopOrDispose { context.unregisterReceiver(receiver) }
    }
}
