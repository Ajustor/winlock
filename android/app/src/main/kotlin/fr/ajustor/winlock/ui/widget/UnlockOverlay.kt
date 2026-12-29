package fr.ajustor.winlock.ui.widget

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import fr.ajustor.winlock.R
import fr.ajustor.winlock.domain.PcState
import fr.ajustor.winlock.ui.text

/** A card over the home screen, only when there is something to say. */
@Composable
internal fun UnlockOverlay(step: UnlockStep, onOpenApp: () -> Unit, onDismiss: () -> Unit) {
    val text = when (step) {
        UnlockStep.Ready, UnlockStep.Fingerprint, UnlockStep.Cancelled, UnlockStep.NoPc -> return
        UnlockStep.Connecting -> R.string.unlock_in_progress
        is UnlockStep.Failed -> step.failure.text()
        is UnlockStep.Finished -> if (step.state == PcState.UNLOCKED) R.string.notice_unlocked else R.string.status_windows_locked
    }
    val colors = MaterialTheme.colorScheme
    Box(
        modifier = Modifier
            .fillMaxSize()
            // No ripple: the home screen is behind. Leaving while connecting would cancel the unlock.
            .clickable(
                interactionSource = null,
                indication = null,
                enabled = step != UnlockStep.Connecting,
                onClickLabel = stringResource(R.string.close),
                onClick = onDismiss,
            )
            .safeDrawingPadding()
            .padding(24.dp),
        contentAlignment = Alignment.Center,
    ) {
        Surface(
            // An error has its solution in the app.
            modifier = if (step is UnlockStep.Failed) {
                Modifier.clickable(onClickLabel = stringResource(R.string.open_app), onClick = onOpenApp)
            } else {
                Modifier
            },
            shape = RoundedCornerShape(28.dp),
            color = colors.surface,
        ) {
            Row(
                modifier = Modifier
                    .widthIn(max = 400.dp)
                    .verticalScroll(rememberScrollState())
                    .padding(24.dp)
                    .semantics { liveRegion = LiveRegionMode.Polite },
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(16.dp),
            ) {
                StepIcon(step)
                Text(
                    text = stringResource(text),
                    color = if (step is UnlockStep.Failed) colors.error else colors.onSurface,
                    fontSize = 16.sp,
                )
            }
        }
    }
}

@Composable
private fun StepIcon(step: UnlockStep) {
    val colors = MaterialTheme.colorScheme
    if (step == UnlockStep.Connecting) {
        CircularProgressIndicator(Modifier.size(24.dp), color = colors.primary, strokeWidth = 2.dp)
        return
    }
    val unlocked = step is UnlockStep.Finished && step.state == PcState.UNLOCKED
    Icon(
        painter = painterResource(if (unlocked) R.drawable.ic_lock_open else R.drawable.ic_lock),
        contentDescription = null,
        modifier = Modifier.size(24.dp),
        tint = if (unlocked) colors.primary else colors.onSurfaceVariant,
    )
}
