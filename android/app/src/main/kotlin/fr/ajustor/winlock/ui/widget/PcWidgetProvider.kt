package fr.ajustor.winlock.ui.widget

import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.Context
import android.content.Intent
import fr.ajustor.winlock.WinLockApplication

/** Sent by the alarm that follows a lock. */
internal const val ACTION_RESET = "fr.ajustor.winlock.action.RESET_WIDGET"

/** Draws the widgets when Android asks for it: a new widget, or the phone has started. */
class PcWidgetProvider : AppWidgetProvider() {
    override fun onReceive(context: Context, intent: Intent) {
        when (intent.action) {
            ACTION_RESET -> widgets(context).reset()
            Intent.ACTION_MY_PACKAGE_REPLACED -> widgets(context).refresh()
            else -> super.onReceive(context, intent)
        }
    }

    override fun onUpdate(context: Context, appWidgetManager: AppWidgetManager, appWidgetIds: IntArray) =
        widgets(context).refresh()

    private fun widgets(context: Context): PcWidgets = (context.applicationContext as WinLockApplication).widgets
}
