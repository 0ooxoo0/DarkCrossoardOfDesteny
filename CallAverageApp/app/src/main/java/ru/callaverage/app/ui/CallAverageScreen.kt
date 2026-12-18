package ru.callaverage.app.ui

import android.app.Application
import android.content.res.Configuration
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Snackbar
import androidx.compose.material3.SnackbarDuration
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.SnackbarResult
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.tooling.preview.Preview
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.compose.viewModel
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import ru.callaverage.app.data.CallRecord
import ru.callaverage.app.domain.DurationInputAction
import ru.callaverage.app.domain.DurationInputReducer
import ru.callaverage.app.domain.DurationParseResult
import ru.callaverage.app.domain.DurationParser
import ru.callaverage.app.domain.StatsSnapshot
import ru.callaverage.app.domain.computeStats
import ru.callaverage.app.domain.formatExact
import ru.callaverage.app.ui.theme.CallAverageTheme
import java.time.Instant
import java.time.LocalDate
import java.time.LocalDateTime
import java.time.LocalTime
import java.time.ZoneId

@Composable
fun CallAverageScreen(
    viewModel: MainViewModel = viewModel(
        factory = MainViewModel.productionFactory(
            LocalContext.current.applicationContext as Application,
        ),
    ),
) {
    val calls by viewModel.calls.collectAsStateWithLifecycle()
    val zone = ZoneId.systemDefault()
    val scope = rememberCoroutineScope()
    val snackbarHostState = remember { SnackbarHostState() }

    var nowMs by remember { mutableLongStateOf(System.currentTimeMillis()) }
    var rawInput by rememberSaveable { mutableStateOf("") }
    var selectedTimestamp by rememberSaveable { mutableStateOf<Long?>(null) }

    var showInfo by rememberSaveable { mutableStateOf(false) }
    var showClearDialog by rememberSaveable { mutableStateOf(false) }
    var showDatePicker by rememberSaveable { mutableStateOf(false) }
    var showTimePicker by rememberSaveable { mutableStateOf(false) }
    var pendingDateEpochDay by rememberSaveable { mutableStateOf<Long?>(null) }

    // Keeps rolling windows ("за час") and date boundaries fresh while the app is on screen.
    LaunchedEffect(Unit) {
        while (true) {
            val current = System.currentTimeMillis()
            nowMs = current
            delay(10_000L - (current % 10_000L))
        }
    }

    val stats = remember(calls, nowMs, zone) { computeStats(calls, nowMs, zone) }
    val today = remember(nowMs, zone) { Instant.ofEpochMilli(nowMs).atZone(zone).toLocalDate() }
    val historyGroups = rememberHistoryGroups(calls, today, zone)
    val parseResult = remember(rawInput) { DurationParser.parse(rawInput) }

    fun showUndoSnackbar(
        message: String,
        actionLabel: String,
        onUndo: () -> Unit,
    ) {
        scope.launch {
            snackbarHostState.currentSnackbarData?.dismiss()
            val result = snackbarHostState.showSnackbar(
                message = message,
                actionLabel = actionLabel,
                withDismissAction = false,
                duration = SnackbarDuration.Long,
            )
            if (result == SnackbarResult.ActionPerformed) onUndo()
        }
    }

    fun deleteCall(id: String) {
        val removed = viewModel.deleteCall(id) ?: return
        nowMs = System.currentTimeMillis()
        showUndoSnackbar("Звонок удалён", "Вернуть") {
            viewModel.restoreCall(removed)
            nowMs = System.currentTimeMillis()
        }
    }

    fun saveCall() {
        val duration = (parseResult as? DurationParseResult.Valid)?.seconds ?: return
        val currentNow = System.currentTimeMillis()
        nowMs = currentNow
        val timestamp = selectedTimestamp
        if (timestamp != null && timestamp > currentNow) return

        val record = viewModel.addCall(duration, timestamp) ?: return
        // The ViewModel stamps "Сейчас" with its own clock reading; make sure the rolling windows
        // immediately include the new record even if the millisecond ticked in between.
        nowMs = maxOf(System.currentTimeMillis(), record.timestampMs)
        rawInput = ""
        selectedTimestamp = null
        showUndoSnackbar("Записано: ${formatExact(duration)}", "Отменить") {
            viewModel.deleteCall(record.id)
            nowMs = System.currentTimeMillis()
        }
    }

    CallAverageContent(
        calls = calls,
        stats = stats,
        nowMs = nowMs,
        zone = zone,
        historyGroups = historyGroups,
        rawInput = rawInput,
        parseResult = parseResult,
        selectedTimestamp = selectedTimestamp,
        snackbarHostState = snackbarHostState,
        onInputAction = { action -> rawInput = DurationInputReducer.reduce(rawInput, action) },
        onSave = ::saveCall,
        onTimeChipClick = {
            nowMs = System.currentTimeMillis()
            pendingDateEpochDay = null
            showDatePicker = true
        },
        onResetTime = { selectedTimestamp = null },
        onInfoClick = { showInfo = true },
        onClearAllClick = { showClearDialog = true },
        onDelete = ::deleteCall,
    )

    if (showInfo) {
        InfoDialog(onDismiss = { showInfo = false })
    }

    if (showClearDialog) {
        ClearHistoryDialog(
            onConfirm = {
                showClearDialog = false
                val previous = viewModel.clearAll()
                nowMs = System.currentTimeMillis()
                if (previous.isNotEmpty()) {
                    showUndoSnackbar("История очищена", "Вернуть") {
                        viewModel.restoreAll(previous)
                        nowMs = System.currentTimeMillis()
                    }
                }
            },
            onDismiss = { showClearDialog = false },
        )
    }

    if (showDatePicker) {
        val initialDate = selectedTimestamp
            ?.let { Instant.ofEpochMilli(it).atZone(zone).toLocalDate() }
            ?: today
        CallDatePickerDialog(
            initialDate = initialDate,
            today = today,
            onDismiss = { showDatePicker = false },
            onDateSelected = { date ->
                pendingDateEpochDay = date.toEpochDay()
                showDatePicker = false
                showTimePicker = true
            },
        )
    }

    if (showTimePicker) {
        val baseDate = pendingDateEpochDay?.let(LocalDate::ofEpochDay) ?: today
        val selectedMoment = selectedTimestamp?.let { Instant.ofEpochMilli(it).atZone(zone) }
        val nowTime = LocalTime.now(zone)
        CallTimePickerDialog(
            initialHour = selectedMoment?.hour ?: nowTime.hour,
            initialMinute = selectedMoment?.minute ?: nowTime.minute,
            onDismiss = {
                showTimePicker = false
                pendingDateEpochDay = null
            },
            onConfirm = { hour, minute ->
                selectedTimestamp = baseDate
                    .atTime(hour, minute)
                    .atZone(zone)
                    .toInstant()
                    .toEpochMilli()
                nowMs = System.currentTimeMillis()
                showTimePicker = false
                pendingDateEpochDay = null
            },
        )
    }
}

@Composable
internal fun CallAverageContent(
    calls: List<CallRecord>,
    stats: StatsSnapshot,
    nowMs: Long,
    zone: ZoneId,
    historyGroups: List<HistoryGroup>,
    rawInput: String,
    parseResult: DurationParseResult,
    selectedTimestamp: Long?,
    snackbarHostState: SnackbarHostState,
    onInputAction: (DurationInputAction) -> Unit,
    onSave: () -> Unit,
    onTimeChipClick: () -> Unit,
    onResetTime: () -> Unit,
    onInfoClick: () -> Unit,
    onClearAllClick: () -> Unit,
    onDelete: (String) -> Unit,
) {
    Scaffold(
        modifier = Modifier.fillMaxSize(),
        containerColor = MaterialTheme.colorScheme.background,
        contentWindowInsets = WindowInsets(0, 0, 0, 0),
        snackbarHost = {
            SnackbarHost(
                hostState = snackbarHostState,
                modifier = Modifier.padding(horizontal = 12.dp),
            ) { data ->
                Snackbar(
                    snackbarData = data,
                    shape = RoundedCornerShape(16.dp),
                    containerColor = MaterialTheme.colorScheme.inverseSurface,
                    contentColor = MaterialTheme.colorScheme.inverseOnSurface,
                )
            }
        },
        bottomBar = {
            InputDock(
                rawInput = rawInput,
                parseResult = parseResult,
                selectedTimestamp = selectedTimestamp,
                nowMs = nowMs,
                zone = zone,
                onInputAction = onInputAction,
                onSave = onSave,
                onTimeChipClick = onTimeChipClick,
                onResetTime = onResetTime,
            )
        },
    ) { innerPadding ->
        LazyColumn(
            modifier = Modifier
                .fillMaxSize()
                .padding(innerPadding)
                .statusBarsPadding(),
            contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 0.dp, bottom = 12.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            item(key = "header") {
                AppHeader(
                    nowMs = nowMs,
                    zone = zone,
                    onInfoClick = onInfoClick,
                )
            }
            item(key = "stats") {
                StatsGrid(stats = stats)
            }
            item(key = "history_header") {
                HistoryHeader(
                    count = calls.size,
                    onClearAll = onClearAllClick,
                )
            }
            if (calls.isEmpty()) {
                item(key = "history_empty") {
                    EmptyHistory()
                }
            } else {
                historyGroups.forEach { group ->
                    item(key = "day_${group.date}") {
                        DayHeader(label = group.label)
                    }
                    items(
                        items = group.calls,
                        key = { call -> call.id },
                    ) { call ->
                        CallRow(
                            call = call,
                            zone = zone,
                            onDelete = { onDelete(call.id) },
                        )
                    }
                }
            }
            item(key = "bottom_space") {
                Spacer(Modifier.height(2.dp))
            }
        }
    }
}

@Preview(showBackground = true, widthDp = 360, heightDp = 820, name = "Light")
@Composable
private fun CallAverageScreenPreview() {
    val zone = ZoneId.of("Europe/Moscow")
    val now = LocalDateTime.of(2026, 12, 17, 15, 30).atZone(zone).toInstant().toEpochMilli()
    val calls = listOf(
        CallRecord("1", 332, now - 12 * 60_000L, now - 11 * 60_000L),
        CallRecord("2", 185, now - 3 * 3_600_000L, now - 3 * 3_600_000L),
        CallRecord("3", 448, now - 26 * 3_600_000L, now - 26 * 3_600_000L),
        CallRecord("4", 95, now - 27 * 3_600_000L, now - 27 * 3_600_000L),
        CallRecord("5", 611, now - 50 * 3_600_000L, now - 50 * 3_600_000L),
    )
    val stats = computeStats(calls, now, zone)
    val today = Instant.ofEpochMilli(now).atZone(zone).toLocalDate()
    CallAverageTheme(darkTheme = false) {
        CallAverageContent(
            calls = calls,
            stats = stats,
            nowMs = now,
            zone = zone,
            historyGroups = rememberHistoryGroups(calls, today, zone),
            rawInput = "5:32",
            parseResult = DurationParser.parse("5:32"),
            selectedTimestamp = null,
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

@Preview(showBackground = true, widthDp = 360, heightDp = 820, name = "Dark", uiMode = Configuration.UI_MODE_NIGHT_YES)
@Composable
private fun CallAverageScreenDarkPreview() {
    val zone = ZoneId.of("Europe/Moscow")
    val now = LocalDateTime.of(2026, 12, 17, 15, 30).atZone(zone).toInstant().toEpochMilli()
    val calls = listOf(
        CallRecord("1", 332, now - 12 * 60_000L, now - 11 * 60_000L),
        CallRecord("2", 185, now - 3 * 3_600_000L, now - 3 * 3_600_000L),
        CallRecord("3", 448, now - 26 * 3_600_000L, now - 26 * 3_600_000L),
    )
    val stats = computeStats(calls, now, zone)
    val today = Instant.ofEpochMilli(now).atZone(zone).toLocalDate()
    CallAverageTheme(darkTheme = true) {
        CallAverageContent(
            calls = calls,
            stats = stats,
            nowMs = now,
            zone = zone,
            historyGroups = rememberHistoryGroups(calls, today, zone),
            rawInput = "",
            parseResult = DurationParseResult.Empty,
            selectedTimestamp = null,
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
