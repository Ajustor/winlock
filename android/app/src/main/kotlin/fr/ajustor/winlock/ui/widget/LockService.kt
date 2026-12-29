package fr.ajustor.winlock.ui.widget

import android.app.ForegroundServiceStartNotAllowedException
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.Service
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder
import androidx.core.app.ServiceCompat
import fr.ajustor.winlock.R
import fr.ajustor.winlock.WinLockApplication
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel

private const val CHANNEL_ID = "lock"
private const val NOTIFICATION_ID = 1

/**
 * Keeps the process alive while the widget locks the PC.
 *
 * Started by the tap itself: Android allows a foreground service from the background when the user acts on
 * a widget. The type is `shortService` because `connectedDevice` cannot start without the Bluetooth
 * permission, and the widget has to say that it is missing.
 */
class LockService : Service() {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private val app: WinLockApplication get() = application as WinLockApplication
    private var latestStartId = 0

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        latestStartId = startId
        // At every start, even an ignored one: Android stops an app that does not do it.
        if (!goToForeground()) {
            app.widgets.show(WidgetStatus.NotAllowed)
            stopSelf()
        } else {
            // The latest id: an older one would not stop a service that got ignored taps.
            app.widgetLocker.onTap(scope, onIdle = { stopSelf(latestStartId) })
        }
        return START_NOT_STICKY
    }

    /** Out of reach in practice: the operation is bounded well below the 3 minutes of a short service. */
    override fun onTimeout(startId: Int) = stopSelf()

    override fun onDestroy() {
        scope.cancel()
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    private fun goToForeground(): Boolean = try {
        // The type exists since Android 14, and older versions do not ask for one.
        val type = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            ServiceInfo.FOREGROUND_SERVICE_TYPE_SHORT_SERVICE
        } else {
            0
        }
        ServiceCompat.startForeground(this, NOTIFICATION_ID, notification(), type)
        true
    } catch (_: ForegroundServiceStartNotAllowedException) {
        false
    }

    /** Required by Android, which only shows it when the operation lasts more than 10 seconds. */
    private fun notification(): Notification {
        val channel = NotificationChannel(CHANNEL_ID, getString(R.string.lock_channel), NotificationManager.IMPORTANCE_LOW)
        getSystemService(NotificationManager::class.java).createNotificationChannel(channel)
        return Notification.Builder(this, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_lock)
            .setContentTitle(getString(R.string.lock_notification))
            .build()
    }
}
