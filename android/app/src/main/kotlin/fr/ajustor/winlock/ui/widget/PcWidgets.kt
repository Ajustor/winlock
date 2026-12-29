package fr.ajustor.winlock.ui.widget

import android.app.AlarmManager
import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.os.SystemClock
import android.util.SizeF
import android.util.TypedValue
import android.view.View
import android.widget.RemoteViews
import androidx.annotation.ColorRes
import androidx.annotation.LayoutRes
import fr.ajustor.winlock.R
import fr.ajustor.winlock.domain.PairedPcStore
import fr.ajustor.winlock.ui.MainActivity
import kotlin.time.Duration.Companion.seconds

/** After the longest operation and its result. */
private val RESET_DELAY = LOCK_TIMEOUT + RESULT_DURATION + 10.seconds

/** Smallest size of a widget, see `widget_info.xml`. Narrower, the labels of the compact layout would be cut. */
private const val COMPACT_WIDTH_DP = 250f
private const val COMPACT_HEIGHT_DP = 48f

/** Height of `widget_stacked.xml` without the line of text: paddings and buttons. */
private const val STACKED_HEIGHT_DP = 64f
private const val STACKED_WIDTH_DP = 200f
private const val TEXT_LINE_SP = 20f

/**
 * The widgets on the home screen.
 *
 * The status only lives in memory: a new process starts idle, so a widget redrawn after the app was killed
 * never shows an operation that is no longer running. An alarm does that redraw, see [reset].
 */
class PcWidgets(private val context: Context, private val store: PairedPcStore) {
    // Read by the thread that stores a pairing.
    @Volatile
    private var status: WidgetStatus = WidgetStatus.Idle

    fun show(status: WidgetStatus) {
        this.status = status
        // Before drawing: from then on, the process may be killed at any time.
        scheduleReset()
        refresh()
    }

    /** Whatever was shown is over: each status pushes the alarm that calls this beyond its longest duration. */
    fun reset() {
        status = WidgetStatus.Idle
        refresh()
    }

    fun refresh() {
        val manager = AppWidgetManager.getInstance(context) ?: return
        val ids = manager.getAppWidgetIds(ComponentName(context, PcWidgetProvider::class.java))
        if (ids.isNotEmpty()) manager.updateAppWidget(ids, render())
    }

    /** Two layouts, for the launcher to choose from: one line of a launcher may be 50 dp high, or 100. */
    private fun render(): RemoteViews {
        val metrics = context.resources.displayMetrics
        val textHeight = TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_SP, TEXT_LINE_SP, metrics) / metrics.density
        return RemoteViews(
            mapOf(
                SizeF(COMPACT_WIDTH_DP, COMPACT_HEIGHT_DP) to render(R.layout.widget_compact),
                SizeF(STACKED_WIDTH_DP, STACKED_HEIGHT_DP + textHeight) to render(R.layout.widget_stacked),
            ),
        )
    }

    private fun render(@LayoutRes layout: Int): RemoteViews {
        val pcName = store.load()?.name
        val openApp = PendingIntent.getActivity(context, 0, Intent(context, MainActivity::class.java), PENDING_INTENT_FLAGS)
        val text = status.text()?.let(context::getString) ?: pcName ?: context.getString(R.string.widget_no_pc)
        return RemoteViews(context.packageName, layout).apply {
            setTextViewText(R.id.widget_text, text)
            // Android would cut a single word anywhere to fill two lines, rather than make it smaller.
            setInt(R.id.widget_text, "setMaxLines", if (text.any { it == ' ' || it == '-' }) 2 else 1)
            setTextColor(R.id.widget_text, context.getColor(status.color()))
            setOnClickPendingIntent(android.R.id.background, openApp)
            setViewVisibility(R.id.widget_lock, if (pcName == null) View.GONE else View.VISIBLE)
            setViewVisibility(R.id.widget_unlock, if (pcName == null) View.GONE else View.VISIBLE)
            if (pcName != null) {
                val lock = Intent(context, LockService::class.java)
                val unlock = Intent(context, UnlockActivity::class.java)
                setOnClickPendingIntent(R.id.widget_lock, PendingIntent.getForegroundService(context, 0, lock, PENDING_INTENT_FLAGS))
                setOnClickPendingIntent(R.id.widget_unlock, PendingIntent.getActivity(context, 0, unlock, PENDING_INTENT_FLAGS))
                setContentDescription(R.id.widget_lock, context.getString(R.string.widget_lock_description, pcName))
                setContentDescription(R.id.widget_unlock, context.getString(R.string.widget_unlock_description, pcName))
            }
        }
    }

    private fun scheduleReset() {
        val alarms = context.getSystemService(AlarmManager::class.java)
        val intent = Intent(context, PcWidgetProvider::class.java).setAction(ACTION_RESET)
        val operation = PendingIntent.getBroadcast(context, 0, intent, PENDING_INTENT_FLAGS)
        if (status == WidgetStatus.Idle) {
            alarms.cancel(operation)
        } else {
            // Not a wake-up alarm: nobody reads the widget while the screen is off.
            alarms.set(
                AlarmManager.ELAPSED_REALTIME,
                SystemClock.elapsedRealtime() + RESET_DELAY.inWholeMilliseconds,
                operation,
            )
        }
    }

    @ColorRes
    private fun WidgetStatus.color(): Int = when (this) {
        WidgetStatus.Idle, WidgetStatus.Locking, WidgetStatus.Locked, WidgetStatus.AlreadyLocked -> R.color.on_surface
        is WidgetStatus.Failed, WidgetStatus.NotAllowed -> R.color.error
    }

    private companion object {
        const val PENDING_INTENT_FLAGS = PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
    }
}
