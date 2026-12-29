package fr.ajustor.winlock.ui

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

/** The only palette: the app is always dark. `primary` is reserved for the main action and the unlocked state. */
private val Colors = darkColorScheme(
    primary = Color(0xFF3DD68C),
    onPrimary = Color(0xFF0E0F11),
    background = Color(0xFF0E0F11),
    onBackground = Color(0xFFECEDEE),
    surface = Color(0xFF1A1C1F),
    onSurface = Color(0xFFECEDEE),
    onSurfaceVariant = Color(0xFF9BA1A6),
    error = Color(0xFFFF8A80),
)

@Composable
internal fun WinLockTheme(content: @Composable () -> Unit) {
    MaterialTheme(colorScheme = Colors, content = content)
}
