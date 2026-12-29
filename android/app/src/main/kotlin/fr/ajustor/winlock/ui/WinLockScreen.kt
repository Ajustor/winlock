package fr.ajustor.winlock.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.RadioButton
import androidx.compose.material3.RadioButtonDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.key
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import fr.ajustor.winlock.R
import fr.ajustor.winlock.domain.BondedDevice
import fr.ajustor.winlock.domain.Failure

internal class ScreenActions(
    val act: (PcAction) -> Unit,
    val refresh: () -> Unit,
    val chooseAnotherPc: () -> Unit,
    val select: (BondedDevice) -> Unit,
    val pair: () -> Unit,
    val allowBluetooth: () -> Unit,
)

@Composable
internal fun WinLockScreen(state: UiState, actions: ScreenActions) {
    BoxWithConstraints(
        modifier = Modifier
            .fillMaxSize()
            .background(MaterialTheme.colorScheme.background)
            .windowInsetsPadding(WindowInsets.safeDrawing),
        contentAlignment = Alignment.TopCenter,
    ) {
        val code = (state.operation as? Operation.Pairing)?.code
        Column(
            // At least the height of the screen, more with large fonts or in landscape.
            modifier = Modifier
                .verticalScroll(rememberScrollState())
                .heightIn(min = maxHeight)
                .widthIn(max = 560.dp)
                .fillMaxWidth()
                .padding(24.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.SpaceBetween,
        ) {
            when {
                code != null -> CodeContent(code)
                state.choosingPc -> ChooserContent(state, actions)
                else -> PcContent(state, actions)
            }
        }
    }
}

@Composable
private fun ColumnScope.PcContent(state: UiState, actions: ScreenActions) {
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        Title(state.pcName.orEmpty())
        StatusRow(state, actions.refresh)
    }
    Column(
        modifier = Modifier.padding(vertical = 24.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        RoundButton(
            action = state.mainAction,
            enabled = state.accepts(state.mainAction),
            busy = state.operation == Operation.Unlocking || state.operation == Operation.Locking,
            onClick = actions.act,
        )
        SecondaryButton(state, actions.act)
        NoticeText(state.notice)
    }
    TextButton(
        onClick = actions.chooseAnotherPc,
        enabled = state.operation == null,
        colors = ButtonDefaults.textButtonColors(contentColor = MaterialTheme.colorScheme.onSurfaceVariant),
    ) {
        Text(stringResource(R.string.pair_another_pc))
    }
}

@Composable
private fun StatusRow(state: UiState, onRefresh: () -> Unit) {
    val unlocked = state.status == PcStatus.UNLOCKED
    val color = if (unlocked) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant
    Row(
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Icon(
            painter = painterResource(if (unlocked) R.drawable.ic_lock_open else R.drawable.ic_lock),
            contentDescription = null,
            modifier = Modifier.size(18.dp),
            tint = color,
        )
        Text(
            text = stringResource(state.status.text()),
            modifier = Modifier
                .weight(1f, fill = false)
                .semantics { liveRegion = LiveRegionMode.Polite },
            color = color,
            fontSize = 16.sp,
        )
        IconButton(
            onClick = onRefresh,
            enabled = state.operation == null && state.status != PcStatus.CHECKING,
        ) {
            Icon(
                painter = painterResource(R.drawable.ic_refresh),
                contentDescription = stringResource(R.string.refresh),
                modifier = Modifier.size(20.dp),
                tint = MaterialTheme.colorScheme.onSurfaceVariant,
            )
        }
    }
}

@Composable
private fun RoundButton(action: PcAction, enabled: Boolean, busy: Boolean, onClick: (PcAction) -> Unit) {
    val colors = MaterialTheme.colorScheme
    val busyDescription = stringResource(R.string.operation_in_progress)
    Box(contentAlignment = Alignment.Center) {
        // A new button for each action: a finger already down never triggers the other one.
        key(action) {
            Surface(
                onClick = { onClick(action) },
                enabled = enabled,
                modifier = Modifier
                    .size(200.dp)
                    .semantics {
                        role = Role.Button
                        if (busy) stateDescription = busyDescription
                    },
                shape = CircleShape,
                color = if (enabled) colors.primary else colors.surface,
                contentColor = if (enabled) colors.onPrimary else colors.onSurfaceVariant,
            ) {
                Column(
                    modifier = Modifier.padding(horizontal = 20.dp),
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(8.dp, Alignment.CenterVertically),
                ) {
                    Icon(
                        painter = painterResource(if (action == PcAction.LOCK) R.drawable.ic_lock else R.drawable.ic_fingerprint),
                        contentDescription = null,
                        modifier = Modifier.size(72.dp),
                    )
                    // The circle does not grow: a large font shrinks to what fits.
                    Text(
                        text = stringResource(action.label()),
                        fontWeight = FontWeight.Medium,
                        maxLines = 1,
                        autoSize = TextAutoSize.StepBased(minFontSize = 10.sp, maxFontSize = 20.sp),
                    )
                }
            }
        }
        if (busy) CircularProgressIndicator(modifier = Modifier.size(200.dp), color = colors.primary)
    }
}

/** Keeps its place when it is hidden: the round button must not move under the finger. */
@Composable
private fun SecondaryButton(state: UiState, onClick: (PcAction) -> Unit) {
    val colors = MaterialTheme.colorScheme
    Box(
        modifier = Modifier
            .padding(top = 16.dp)
            .heightIn(min = 48.dp),
        contentAlignment = Alignment.Center,
    ) {
        val action = state.secondaryAction ?: return@Box
        OutlinedButton(
            onClick = { onClick(action) },
            modifier = Modifier.heightIn(min = 48.dp),
            enabled = state.accepts(action),
            colors = ButtonDefaults.outlinedButtonColors(
                contentColor = colors.onSurface,
                disabledContentColor = colors.onSurfaceVariant,
            ),
        ) {
            Text(stringResource(action.label()), fontSize = 16.sp)
        }
    }
}

@Composable
private fun ColumnScope.ChooserContent(state: UiState, actions: ScreenActions) {
    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        Title(stringResource(R.string.pair_title))
        Text(
            text = stringResource(R.string.pair_explanation),
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            fontSize = 16.sp,
            textAlign = TextAlign.Center,
        )
        if (state.devices?.isEmpty() == true) {
            Text(
                text = stringResource(R.string.no_bonded_device),
                color = MaterialTheme.colorScheme.onBackground,
                fontSize = 16.sp,
                textAlign = TextAlign.Center,
            )
        } else {
            DeviceList(state, actions.select)
        }
    }
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        NoticeText(state.notice)
        Spacer(Modifier.size(16.dp))
        if (state.permissionMissing) {
            PrimaryButton(R.string.allow_bluetooth, enabled = true, busy = false, onClick = actions.allowBluetooth)
        } else {
            PrimaryButton(
                label = R.string.pair_this_pc,
                enabled = state.canPair,
                busy = state.operation is Operation.Pairing,
                onClick = actions.pair,
            )
        }
    }
}

@Composable
private fun DeviceList(state: UiState, onSelect: (BondedDevice) -> Unit) {
    Column(
        modifier = Modifier.selectableGroup(),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        for (device in state.devices.orEmpty()) {
            val selected = device == state.selectedDevice
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(MaterialTheme.colorScheme.surface)
                    .selectable(
                        selected = selected,
                        enabled = state.operation == null,
                        role = Role.RadioButton,
                        onClick = { onSelect(device) },
                    )
                    .heightIn(min = 56.dp)
                    .padding(horizontal = 16.dp, vertical = 12.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(12.dp),
            ) {
                RadioButton(
                    selected = selected,
                    onClick = null,
                    // Not the accent: it is reserved for the main action.
                    colors = RadioButtonDefaults.colors(
                        selectedColor = MaterialTheme.colorScheme.onSurface,
                        unselectedColor = MaterialTheme.colorScheme.onSurfaceVariant,
                    ),
                )
                Text(device.name, color = MaterialTheme.colorScheme.onSurface, fontSize = 16.sp)
            }
        }
    }
}

@Composable
private fun PrimaryButton(label: Int, enabled: Boolean, busy: Boolean, onClick: () -> Unit) {
    val colors = MaterialTheme.colorScheme
    val busyDescription = stringResource(R.string.operation_in_progress)
    Button(
        onClick = onClick,
        modifier = Modifier
            .fillMaxWidth()
            .heightIn(min = 56.dp)
            .semantics { if (busy) stateDescription = busyDescription },
        enabled = enabled,
        colors = ButtonDefaults.buttonColors(
            disabledContainerColor = colors.surface,
            disabledContentColor = colors.onSurfaceVariant,
        ),
    ) {
        if (busy) {
            CircularProgressIndicator(Modifier.size(20.dp), color = colors.primary, strokeWidth = 2.dp)
            Spacer(Modifier.size(12.dp))
        }
        Text(stringResource(label), fontSize = 16.sp)
    }
}

@Composable
private fun ColumnScope.CodeContent(code: String) {
    KeepScreenOn()
    Title(stringResource(R.string.pair_title))
    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(24.dp),
    ) {
        // Read digit by digit, not as a number.
        val description = stringResource(R.string.code_description, code.toList().joinToString(" "))
        Text(
            text = "${code.take(3)} ${code.drop(3)}",
            modifier = Modifier.semantics {
                contentDescription = description
                liveRegion = LiveRegionMode.Polite
            },
            color = MaterialTheme.colorScheme.onBackground,
            maxLines = 1,
            autoSize = TextAutoSize.StepBased(minFontSize = 28.sp, maxFontSize = 56.sp),
        )
        Text(
            text = stringResource(R.string.code_instructions),
            color = MaterialTheme.colorScheme.onSurfaceVariant,
            fontSize = 16.sp,
            textAlign = TextAlign.Center,
        )
    }
    Spacer(Modifier.size(24.dp))
}

/** The user is looking at the PC, for up to 2 minutes. */
@Composable
private fun KeepScreenOn() {
    val view = LocalView.current
    DisposableEffect(view) {
        view.keepScreenOn = true
        onDispose { view.keepScreenOn = false }
    }
}

@Composable
private fun Title(text: String) {
    Text(
        text = text,
        modifier = Modifier.semantics { heading() },
        color = MaterialTheme.colorScheme.onBackground,
        fontSize = 22.sp,
        fontWeight = FontWeight.Medium,
        textAlign = TextAlign.Center,
        maxLines = 2,
        overflow = TextOverflow.Ellipsis,
    )
}

/** Always present, even empty, so that TalkBack announces each new message. */
@Composable
private fun NoticeText(notice: Notice?) {
    val isError = notice is Notice.Failed && notice.failure != Failure.FINGERPRINT_CANCELLED
    Text(
        text = notice?.let { stringResource(it.text()) }.orEmpty(),
        modifier = Modifier
            .padding(top = 24.dp)
            .heightIn(min = 72.dp)
            .semantics { liveRegion = LiveRegionMode.Polite },
        color = if (isError) MaterialTheme.colorScheme.error else MaterialTheme.colorScheme.onSurfaceVariant,
        fontSize = 16.sp,
        textAlign = TextAlign.Center,
    )
}
