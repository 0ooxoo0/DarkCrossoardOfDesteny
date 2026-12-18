package ru.callaverage.app.ui

import android.content.res.Configuration
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SnackbarHostState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.tooling.preview.Preview
import ru.callaverage.app.data.CallRecord
import ru.callaverage.app.domain.DurationParseResult
import ru.callaverage.app.domain.DurationParser
import ru.callaverage.app.domain.computeStats
import ru.callaverage.app.ui.theme.CallAverageTheme
import java.time.Instant
import java.time.LocalDateTime
import java.time.ZoneId

private val previewZone: ZoneId = ZoneId.of("Europe/Moscow")
private val previewNow: Long = LocalDateTime.of(2026, 12, 17, 15, 30)
    .atZone(previewZone)
    .toInstant()
    .toEpochMilli()

private fun previewTimestamp(month: Int, day: Int, hour: Int, minute: Int): Long =
    LocalDateTime.of(2026, month, day, hour, minute)
        .atZone(previewZone)
        .toInstant()
        .toEpochMilli()

private val previewCalls = listOf(
    CallRecord("1", 332, previewTimestamp(12, 17, 15, 18), previewNow - 700_000),
    CallRecord("2", 185, previewTimestamp(12, 17, 14, 5), previewNow - 710_000),
    CallRecord("3", 448, previewTimestamp(12, 17, 11, 40), previewNow - 720_000),
    CallRecord("4", 95, previewTimestamp(12, 17, 9, 15), previewNow - 730_000),
    CallRecord("5", 611, previewTimestamp(12, 16, 18, 20), previewNow - 740_000),
    CallRecord("6", 245, previewTimestamp(12, 15, 10, 5), previewNow - 750_000),
    CallRecord("7", 720, previewTimestamp(12, 10, 12, 30), previewNow - 760_000),
    CallRecord("8", 405, previewTimestamp(12, 3, 9, 0), previewNow - 770_000),
)

@Composable
private fun PreviewScreen(
    darkTheme: Boolean,
    calls: List<CallRecord>,
    rawInput: String,
    selectedTimestamp: Long? = null,
) {
    val stats = computeStats(calls, previewNow, previewZone)
    val today = Instant.ofEpochMilli(previewNow).atZone(previewZone).toLocalDate()
    CallAverageTheme(darkTheme = darkTheme) {
        CallAverageContent(
            calls = calls,
            stats = stats,
            nowMs = previewNow,
            zone = previewZone,
            historyGroups = rememberHistoryGroups(calls, today, previewZone),
            rawInput = rawInput,
            parseResult = DurationParser.parse(rawInput),
            selectedTimestamp = selectedTimestamp,
            snackbarHostState = remember { SnackbarHostState() },
            onInputAction = {},
            onSave = {},
            onTimeChipClick = {},
            onResetTime = {},
            onInfoClick = {},
            onClearAllClick = {},
            onDelete = {},
        )
    }
}

@Preview(name = "Light", widthDp = 360, heightDp = 820, showBackground = true)
@Composable
fun MainLightPreview() {
    PreviewScreen(darkTheme = false, calls = previewCalls, rawInput = "5:32")
}

@Preview(
    name = "Dark",
    widthDp = 360,
    heightDp = 820,
    showBackground = true,
    uiMode = Configuration.UI_MODE_NIGHT_YES,
)
@Composable
fun MainDarkPreview() {
    PreviewScreen(darkTheme = true, calls = previewCalls, rawInput = "5:32")
}

@Preview(name = "Empty", widthDp = 360, heightDp = 820, showBackground = true)
@Composable
fun EmptyLightPreview() {
    PreviewScreen(darkTheme = false, calls = emptyList(), rawInput = "")
}

@Preview(name = "ErrorAndCustomTime", widthDp = 360, heightDp = 820, showBackground = true)
@Composable
fun ErrorAndCustomTimePreview() {
    PreviewScreen(
        darkTheme = false,
        calls = previewCalls,
        rawInput = "5:60",
        selectedTimestamp = previewTimestamp(12, 17, 14, 30),
    )
}

@Preview(name = "SmallPhone", widthDp = 320, heightDp = 640, showBackground = true)
@Composable
fun SmallPhonePreview() {
    PreviewScreen(darkTheme = false, calls = previewCalls, rawInput = "90")
}

@Preview(name = "LongValuesSmall", widthDp = 320, heightDp = 640, showBackground = true)
@Composable
fun LongValuesSmallPreview() {
    val now = previewNow
    val calls = listOf(
        CallRecord("long-1", 86_399, now - 5 * 60_000L, now - 5 * 60_000L),
        CallRecord("long-2", 79_999, now - 10 * 60_000L, now - 10 * 60_000L),
        CallRecord("long-3", 80_000, now - 30 * 3_600_000L, now - 30 * 3_600_000L),
        CallRecord("long-4", 79_500, now - 50 * 3_600_000L, now - 50 * 3_600_000L),
    )
    PreviewScreen(darkTheme = false, calls = calls, rawInput = "23:59:59")
}

@Preview(name = "ScreenWithTimePicker", widthDp = 360, heightDp = 820, showBackground = true)
@Composable
fun ScreenWithTimePickerPreview() {
    PreviewScreen(darkTheme = false, calls = previewCalls, rawInput = "5:32")
    CallAverageTheme(darkTheme = false) {
        CallTimePickerDialog(
            initialHour = 14,
            initialMinute = 30,
            onDismiss = {},
            onConfirm = { _, _ -> },
        )
    }
}

@Preview(name = "InfoDialog", widthDp = 360, heightDp = 820, showBackground = true)
@Composable
fun InfoDialogPreview() {
    CallAverageTheme(darkTheme = false) {
        Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)) {
            InfoDialog(onDismiss = {})
        }
    }
}

@Preview(name = "ClearDialog", widthDp = 360, heightDp = 820, showBackground = true)
@Composable
fun ClearDialogPreview() {
    CallAverageTheme(darkTheme = false) {
        Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)) {
            ClearHistoryDialog(onConfirm = {}, onDismiss = {})
        }
    }
}

@Preview(name = "DateDialog", widthDp = 360, heightDp = 820, showBackground = true)
@Composable
fun DateDialogPreview() {
    CallAverageTheme(darkTheme = false) {
        Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)) {
            CallDatePickerDialog(
                initialDate = previewTimestamp(12, 17, 0, 0).let { Instant.ofEpochMilli(it).atZone(previewZone).toLocalDate() },
                today = Instant.ofEpochMilli(previewNow).atZone(previewZone).toLocalDate(),
                onDismiss = {},
                onDateSelected = {},
            )
        }
    }
}

@Preview(name = "TimeDialog", widthDp = 360, heightDp = 820, showBackground = true)
@Composable
fun TimeDialogPreview() {
    CallAverageTheme(darkTheme = false) {
        Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)) {
            CallTimePickerDialog(
                initialHour = 14,
                initialMinute = 30,
                onDismiss = {},
                onConfirm = { _, _ -> },
            )
        }
    }
}

@Preview(
    name = "TimeDialogDark",
    widthDp = 360,
    heightDp = 820,
    showBackground = true,
    uiMode = Configuration.UI_MODE_NIGHT_YES,
)
@Composable
fun TimeDialogDarkPreview() {
    CallAverageTheme(darkTheme = true) {
        Box(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)) {
            CallTimePickerDialog(
                initialHour = 14,
                initialMinute = 30,
                onDismiss = {},
                onConfirm = { _, _ -> },
            )
        }
    }
}
