package ru.callaverage.app.ui

import android.view.HapticFeedbackConstants
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.Backspace
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Schedule
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ru.callaverage.app.domain.DurationInputAction
import ru.callaverage.app.domain.DurationParseResult
import ru.callaverage.app.domain.formatExact
import ru.callaverage.app.domain.formatTimestampChip
import ru.callaverage.app.domain.spokenDuration
import ru.callaverage.app.ui.theme.GolosText
import java.time.ZoneId

@Composable
fun InputDock(
    rawInput: String,
    parseResult: DurationParseResult,
    selectedTimestamp: Long?,
    nowMs: Long,
    zone: ZoneId,
    onInputAction: (DurationInputAction) -> Unit,
    onSave: () -> Unit,
    onTimeChipClick: () -> Unit,
    onResetTime: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val colors = MaterialTheme.colorScheme
    val seconds = (parseResult as? DurationParseResult.Valid)?.seconds
    val timestampInFuture = selectedTimestamp != null && selectedTimestamp > nowMs
    val canSave = seconds != null && !timestampInFuture

    val statusText: String
    val statusColor: Color
    when {
        parseResult is DurationParseResult.Invalid -> {
            statusText = parseResult.message
            statusColor = colors.error
        }

        timestampInFuture -> {
            statusText = "Время ещё не наступило"
            statusColor = colors.error
        }

        parseResult is DurationParseResult.Valid -> {
            statusText = "= ${formatExact(parseResult.seconds)}"
            statusColor = colors.primary
        }

        else -> {
            statusText = "мин или мм:сс"
            statusColor = colors.onSurfaceVariant
        }
    }

    Surface(
        modifier = modifier.fillMaxWidth(),
        shape = RoundedCornerShape(topStart = 28.dp, topEnd = 28.dp),
        color = colors.surface,
        shadowElevation = 18.dp,
        tonalElevation = 0.dp,
        border = BorderStroke(1.dp, colors.outlineVariant.copy(alpha = 0.55f)),
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .navigationBarsPadding()
                .padding(start = 16.dp, end = 16.dp, top = 6.dp, bottom = 6.dp),
        ) {
            DurationDisplay(
                rawInput = rawInput,
                parseResult = parseResult,
                statusText = statusText,
                statusColor = statusColor,
                selectedTimestamp = selectedTimestamp,
                nowMs = nowMs,
                zone = zone,
                onTimeChipClick = onTimeChipClick,
                onResetTime = onResetTime,
            )

            Spacer(Modifier.height(6.dp))

            DurationKeypad(onAction = onInputAction)

            Spacer(Modifier.height(6.dp))

            Button(
                onClick = onSave,
                enabled = canSave,
                modifier = Modifier
                    .fillMaxWidth()
                    .height(48.dp),
                shape = RoundedCornerShape(16.dp),
                colors = ButtonDefaults.buttonColors(
                    containerColor = colors.primary,
                    contentColor = colors.onPrimary,
                    disabledContainerColor = colors.surfaceContainerHighest,
                    disabledContentColor = colors.onSurfaceVariant.copy(alpha = 0.55f),
                ),
            ) {
                Text(
                    text = "Записать звонок",
                    style = MaterialTheme.typography.titleSmall.copy(
                        fontSize = 15.sp,
                        fontWeight = FontWeight.SemiBold,
                    ),
                )
            }
        }
    }
}

@Composable
private fun DurationDisplay(
    rawInput: String,
    parseResult: DurationParseResult,
    statusText: String,
    statusColor: Color,
    selectedTimestamp: Long?,
    nowMs: Long,
    zone: ZoneId,
    onTimeChipClick: () -> Unit,
    onResetTime: () -> Unit,
) {
    val colors = MaterialTheme.colorScheme
    val shape = RoundedCornerShape(20.dp)

    val valueDescription = when {
        rawInput.isEmpty() -> "Поле ввода длительности пустое"
        parseResult is DurationParseResult.Valid -> "Введено: ${spokenDuration(parseResult.seconds)}"
        parseResult is DurationParseResult.Invalid -> "Введено $rawInput. Ошибка: ${parseResult.message}"
        else -> "Введено $rawInput"
    }

    Column(
        modifier = Modifier
            .fillMaxWidth()
            .clip(shape)
            .background(colors.surfaceContainerLow)
            .border(1.dp, colors.outlineVariant.copy(alpha = 0.7f), shape)
            .padding(start = 14.dp, end = 10.dp, top = 0.dp, bottom = 6.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Text(
                text = "Длительность",
                style = MaterialTheme.typography.labelSmall.copy(
                    fontWeight = FontWeight.Medium,
                    letterSpacing = 0.2.sp,
                ),
                color = colors.onSurfaceVariant,
                modifier = Modifier.weight(1f),
            )
            TimestampChip(
                selectedTimestamp = selectedTimestamp,
                nowMs = nowMs,
                zone = zone,
                onClick = onTimeChipClick,
                onReset = onResetTime,
            )
        }

        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Row(
                modifier = Modifier.clearAndSetSemantics { contentDescription = valueDescription },
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Text(
                    text = rawInput.ifEmpty { "0" },
                    style = TextStyle(
                        fontFamily = GolosText,
                        fontWeight = FontWeight.Bold,
                        fontSize = 30.sp,
                        lineHeight = 34.sp,
                        fontFeatureSettings = "tnum",
                    ),
                    color = if (rawInput.isEmpty()) {
                        colors.onSurfaceVariant.copy(alpha = 0.42f)
                    } else {
                        colors.onSurface
                    },
                    maxLines = 1,
                )
                Spacer(Modifier.width(2.dp))
                InputCursor(color = colors.primary)
            }
            Spacer(Modifier.width(8.dp))
            Text(
                text = statusText,
                modifier = Modifier.weight(1f),
                style = TextStyle(
                    fontFamily = GolosText,
                    fontWeight = when (parseResult) {
                        is DurationParseResult.Valid -> FontWeight.SemiBold
                        is DurationParseResult.Invalid -> FontWeight.Medium
                        else -> FontWeight.Medium
                    },
                    fontSize = 13.sp,
                    lineHeight = 15.sp,
                    fontFeatureSettings = "tnum",
                ),
                color = if (parseResult is DurationParseResult.Empty) {
                    statusColor.copy(alpha = 0.8f)
                } else {
                    statusColor
                },
                textAlign = TextAlign.End,
                maxLines = 2,
                overflow = TextOverflow.Ellipsis,
            )
        }
    }
}

@Composable
private fun InputCursor(color: Color) {
    // Static caret: avoids a never-ending animation (keeps Compose UI tests idle and saves frames).
    Box(
        modifier = Modifier
            .width(2.dp)
            .height(25.dp)
            .background(color.copy(alpha = 0.85f), RoundedCornerShape(1.dp)),
    )
}

@Composable
private fun TimestampChip(
    selectedTimestamp: Long?,
    nowMs: Long,
    zone: ZoneId,
    onClick: () -> Unit,
    onReset: () -> Unit,
) {
    val colors = MaterialTheme.colorScheme
    val label = if (selectedTimestamp == null) {
        "Сейчас"
    } else {
        formatTimestampChip(selectedTimestamp, nowMs, zone)
    }
    Row(verticalAlignment = Alignment.CenterVertically) {
        // 48dp touch target around a compact-looking pill.
        Box(
            modifier = Modifier
                .height(48.dp)
                .clip(RoundedCornerShape(50))
                .clickable(role = Role.Button, onClick = onClick)
                .semantics { contentDescription = "Время звонка: $label. Изменить" }
                .padding(horizontal = 6.dp),
            contentAlignment = Alignment.Center,
        ) {
            Row(
                modifier = Modifier
                    .clip(RoundedCornerShape(50))
                    .background(colors.surfaceContainer)
                    .padding(horizontal = 10.dp, vertical = 7.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Icon(
                    imageVector = Icons.Rounded.Schedule,
                    contentDescription = null,
                    tint = colors.primary,
                    modifier = Modifier.size(14.dp),
                )
                Spacer(Modifier.width(5.dp))
                Text(
                    text = label,
                    style = MaterialTheme.typography.labelMedium.copy(
                        fontSize = 12.sp,
                        lineHeight = 15.sp,
                        fontWeight = FontWeight.Medium,
                        fontFeatureSettings = "tnum",
                    ),
                    color = colors.onSurface,
                    maxLines = 1,
                )
            }
        }
        if (selectedTimestamp != null) {
            // Separate sibling button (not nested into the picker click): mis-taps cannot open
            // the date picker, and the touch target is 44x48dp around a 30dp circle.
            Spacer(Modifier.width(2.dp))
            Box(
                modifier = Modifier
                    .width(44.dp)
                    .height(48.dp)
                    .clip(RoundedCornerShape(50))
                    .clickable(role = Role.Button, onClick = onReset)
                    .semantics { contentDescription = "Сбросить время на «Сейчас»" },
                contentAlignment = Alignment.Center,
            ) {
                Box(
                    modifier = Modifier
                        .size(30.dp)
                        .clip(CircleShape)
                        .background(colors.surfaceContainer),
                    contentAlignment = Alignment.Center,
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Close,
                        contentDescription = null,
                        tint = colors.onSurfaceVariant,
                        modifier = Modifier.size(14.dp),
                    )
                }
            }
        }
    }
}

@Composable
private fun DurationKeypad(onAction: (DurationInputAction) -> Unit) {
    Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
        KeypadRow(digits = "123", onAction = onAction)
        KeypadRow(digits = "456", onAction = onAction)
        KeypadRow(digits = "789", onAction = onAction)
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(6.dp),
        ) {
            KeypadButton(
                containerColor = MaterialTheme.colorScheme.primaryContainer,
                contentColor = MaterialTheme.colorScheme.onPrimaryContainer,
                description = "Двоеточие — минуты и секунды",
                onClick = { onAction(DurationInputAction.Colon) },
                modifier = Modifier.weight(1f),
            ) {
                Text(
                    text = ":",
                    style = TextStyle(
                        fontFamily = GolosText,
                        fontWeight = FontWeight.Bold,
                        fontSize = 23.sp,
                        lineHeight = 26.sp,
                    ),
                )
            }
            KeypadButton(
                containerColor = MaterialTheme.colorScheme.surfaceContainer,
                contentColor = MaterialTheme.colorScheme.onSurface,
                onClick = { onAction(DurationInputAction.Digit('0')) },
                modifier = Modifier.weight(1f),
            ) {
                Text(
                    text = "0",
                    style = TextStyle(
                        fontFamily = GolosText,
                        fontWeight = FontWeight.SemiBold,
                        fontSize = 22.sp,
                        lineHeight = 26.sp,
                        fontFeatureSettings = "tnum",
                    ),
                )
            }
            KeypadButton(
                containerColor = MaterialTheme.colorScheme.surfaceContainer,
                contentColor = MaterialTheme.colorScheme.onSurfaceVariant,
                description = "Стереть",
                onClick = { onAction(DurationInputAction.Backspace) },
                modifier = Modifier.weight(1f),
            ) {
                Icon(
                    imageVector = Icons.AutoMirrored.Rounded.Backspace,
                    contentDescription = null,
                    modifier = Modifier.size(22.dp),
                )
            }
        }
    }
}

@Composable
private fun KeypadRow(
    digits: String,
    onAction: (DurationInputAction) -> Unit,
) {
    Row(
        modifier = Modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        digits.forEach { digit ->
            KeypadButton(
                containerColor = MaterialTheme.colorScheme.surfaceContainer,
                contentColor = MaterialTheme.colorScheme.onSurface,
                onClick = { onAction(DurationInputAction.Digit(digit)) },
                modifier = Modifier.weight(1f),
            ) {
                Text(
                    text = digit.toString(),
                    style = TextStyle(
                        fontFamily = GolosText,
                        fontWeight = FontWeight.SemiBold,
                        fontSize = 22.sp,
                        lineHeight = 26.sp,
                        fontFeatureSettings = "tnum",
                    ),
                )
            }
        }
    }
}

@Composable
private fun KeypadButton(
    containerColor: Color,
    contentColor: Color,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    description: String? = null,
    content: @Composable () -> Unit,
) {
    val view = LocalView.current
    Surface(
        onClick = {
            view.performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
            onClick()
        },
        modifier = modifier.height(48.dp),
        shape = RoundedCornerShape(15.dp),
        color = containerColor,
        contentColor = contentColor,
    ) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .then(
                    if (description != null) {
                        Modifier.clearAndSetSemantics { contentDescription = description }
                    } else {
                        Modifier
                    },
                ),
            contentAlignment = Alignment.Center,
        ) {
            content()
        }
    }
}
