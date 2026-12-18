package ru.callaverage.app.ui

import androidx.compose.ui.semantics.SemanticsActions
import androidx.compose.ui.test.SemanticsMatcher
import androidx.compose.ui.test.SemanticsNodeInteraction
import androidx.compose.ui.test.assertCountEquals
import androidx.compose.ui.test.assertIsEnabled
import androidx.compose.ui.test.assertIsNotEnabled
import androidx.compose.ui.test.hasAnyAncestor
import androidx.compose.ui.test.hasClickAction
import androidx.compose.ui.test.hasContentDescription
import androidx.compose.ui.test.hasScrollAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.isDialog
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onAllNodesWithContentDescription
import androidx.compose.ui.test.onAllNodesWithText
import androidx.compose.ui.test.onNodeWithContentDescription
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollToKey
import androidx.compose.ui.test.performScrollToNode
import androidx.compose.ui.test.performSemanticsAction
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import org.junit.Assert.assertEquals
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import ru.callaverage.app.data.CallRecord
import ru.callaverage.app.data.CallStore
import ru.callaverage.app.ui.theme.CallAverageTheme

/** Isolated store so tests do not depend on Robolectric's process-wide SharedPreferences cache. */
private class InMemoryCallStore : CallStore {
    private val _calls = MutableStateFlow<List<CallRecord>>(emptyList())
    override val calls: StateFlow<List<CallRecord>> = _calls.asStateFlow()

    override fun add(record: CallRecord) {
        _calls.value = (_calls.value + record).sortedWith(CallRecord.NEWEST_FIRST)
    }

    override fun delete(id: String): CallRecord? {
        val existing = _calls.value.firstOrNull { it.id == id } ?: return null
        _calls.value = _calls.value.filterNot { it.id == id }
        return existing
    }

    override fun restore(record: CallRecord) {
        _calls.value = (_calls.value.filterNot { it.id == record.id } + record)
            .sortedWith(CallRecord.NEWEST_FIRST)
    }

    override fun replaceAll(records: List<CallRecord>) {
        _calls.value = records.sortedWith(CallRecord.NEWEST_FIRST)
    }
}

/**
 * End-to-end UI tests: render the real screen + ViewModel, type on the custom keypad and verify
 * that the statistics cards, history, dialogs and undo react to real state.
 * (The SharedPreferences-backed store itself is covered by CallStoreTest.)
 */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [34], qualifiers = "ru-rRU-w360dp-h800dp-xhdpi")
class CallAverageScreenTest {

    @get:Rule
    val rule = createComposeRule()

    private lateinit var viewModel: MainViewModel

    @Before
    fun setUp() {
        viewModel = MainViewModel(InMemoryCallStore())
        rule.setContent {
            CallAverageTheme(darkTheme = false) {
                CallAverageScreen(viewModel = viewModel)
            }
        }
    }

    private fun tapDigit(digit: String) {
        rule.onNode(hasText(digit) and hasClickAction()).performClick()
    }

    private fun tapColon() {
        rule.onNodeWithContentDescription("Двоеточие — минуты и секунды").performClick()
    }

    private fun tapBackspace() {
        rule.onNodeWithContentDescription("Стереть").performClick()
    }

    private fun type(vararg keys: String) {
        keys.forEach { key ->
            if (key == ":") tapColon() else key.forEach { digit -> tapDigit(digit.toString()) }
        }
    }

    private fun save() {
        rule.onNodeWithText("Записать звонок").performClick()
    }

    /** Scrolls the history LazyColumn to a node and returns it (lazy items may not exist yet). */
    private fun scrollTo(matcher: SemanticsMatcher): SemanticsNodeInteraction {
        rule.onNode(hasScrollAction()).performScrollToNode(matcher)
        return rule.onNode(matcher)
    }

    /** The stats grid is item "stats" of the LazyColumn; bring it back before asserting cards. */
    private fun scrollToStats() {
        rule.onNode(hasScrollAction()).performScrollToKey("stats")
        rule.waitForIdle()
    }

    /** Every statistics card exposes one accessible description with its average. */
    private fun assertCardsAverage(spokenAverage: String, expectedCount: Int = 4) {
        rule.waitUntil(timeoutMillis = 5_000) {
            rule.onAllNodesWithContentDescription("средний звонок $spokenAverage.", substring = true)
                .fetchSemanticsNodes().size == expectedCount
        }
        rule.onAllNodesWithContentDescription("средний звонок $spokenAverage.", substring = true)
            .assertCountEquals(expectedCount)
    }

    private fun assertCardsEmpty() {
        rule.waitUntil(timeoutMillis = 5_000) {
            rule.onAllNodesWithContentDescription("пока нет звонков", substring = true)
                .fetchSemanticsNodes().size == 4
        }
        rule.onAllNodesWithContentDescription("пока нет звонков", substring = true)
            .assertCountEquals(4)
    }

    @Test
    fun emptyState_showsPlaceholdersAndDisabledSave() {
        assertCardsEmpty()
        rule.onNodeWithText("мин или мм:сс").assertExists()
        rule.onNodeWithText("Записать звонок").assertIsNotEnabled()
        scrollTo(hasText("Пока пусто")).assertExists()
    }

    @Test
    fun enteringDuration_updatesPreviewAndSavesIntoAllStats() {
        rule.onNodeWithText("Записать звонок").assertIsNotEnabled()

        type("5", ":", "3", "2")

        rule.onNodeWithText("= 5 мин 32 с").assertExists()
        rule.onNodeWithText("Записать звонок").assertIsEnabled()

        save()

        // Four cards: 5 min 32 s average, 1 call, 5 min 32 s total.
        assertCardsAverage("5 минут 32 секунды")
        rule.onNodeWithContentDescription(
            "За час: средний звонок 5 минут 32 секунды. 1 звонок, всего 5 минут 32 секунды.",
        ).assertExists()
        scrollTo(hasText("5 мин 32 с")).assertExists()

        rule.onNodeWithText("мин или мм:сс").assertExists() // input cleared after saving
        rule.onNodeWithText("Записать звонок").assertIsNotEnabled()
        rule.onNodeWithText("Пока пусто").assertDoesNotExist()
    }

    @Test
    fun invalidSeconds_disableSaveUntilBackspaceFixesInput() {
        type("5", ":", "6", "0")

        rule.onNodeWithText("Секунды: 0–59").assertExists()
        rule.onNodeWithText("Записать звонок").assertIsNotEnabled()

        tapBackspace() // "5:6"
        rule.onNodeWithText("= 5 мин 6 с").assertExists()
        rule.onNodeWithText("Записать звонок").assertIsEnabled()

        tapBackspace() // "5:"
        rule.onNodeWithText("= 5 мин").assertExists()
        save()

        assertCardsAverage("5 минут")
        scrollTo(hasText("5 мин")).assertExists()
    }

    @Test
    fun twoCalls_averageIsComputedAndDeleteCanBeUndone() {
        type("10")
        rule.onNodeWithText("= 10 мин").assertExists()
        save()

        type("5", ":", "3", "0")
        rule.onNodeWithText("= 5 мин 30 с").assertExists()
        save()

        // (10 min + 5 min 30 s) / 2 = 7 min 45 s on all four cards.
        assertCardsAverage("7 минут 45 секунд")
        scrollTo(hasText("5 мин 30 с")).assertExists()
        scrollTo(hasText("10 мин")).assertExists()

        // Delete the 10-minute call and undo it. The semantics action is used because the save
        // confirmation snackbar visually overlaps the bottom of the list right now.
        scrollTo(
            hasContentDescription("Удалить звонок: 10 минут", substring = true),
        ).performSemanticsAction(SemanticsActions.OnClick)

        rule.waitUntil(timeoutMillis = 5_000) {
            rule.onAllNodesWithText("Вернуть").fetchSemanticsNodes().isNotEmpty()
        }
        assertEquals(listOf(330L), viewModel.calls.value.map { it.durationSeconds })
        scrollToStats()
        assertCardsAverage("5 минут 30 секунд")
        scrollTo(hasText("5 мин 30 с")).assertExists()
        rule.onNodeWithText("10 мин").assertDoesNotExist()

        rule.onNodeWithText("Вернуть").performClick()

        rule.waitUntil(timeoutMillis = 5_000) {
            viewModel.calls.value.size == 2
        }
        scrollToStats()
        assertCardsAverage("7 минут 45 секунд")
        scrollTo(hasText("10 мин")).assertExists()
    }

    @Test
    fun clearAll_requiresConfirmation_andCanBeUndone() {
        type("7")
        save()
        assertCardsAverage("7 минут")

        scrollTo(hasText("Очистить")).performClick()
        rule.onNodeWithText("Очистить историю?").assertExists()

        rule.onNode(hasText("Очистить") and hasAnyAncestor(isDialog())).performClick()

        rule.waitUntil(timeoutMillis = 5_000) {
            viewModel.calls.value.isEmpty()
        }
        assertCardsEmpty()
        scrollTo(hasText("Пока пусто")).assertExists()

        rule.onNodeWithText("Вернуть").performClick()

        rule.waitUntil(timeoutMillis = 5_000) {
            rule.onAllNodesWithText("Пока пусто").fetchSemanticsNodes().isEmpty()
        }
        scrollToStats()
        assertCardsAverage("7 минут")
        scrollTo(hasText("7 мин")).assertExists()
        rule.onNodeWithText("Пока пусто").assertDoesNotExist()
    }

    @Test
    fun hoursInput_acceptsFullHoursMinutesSeconds() {
        type("1", ":", "0", "5", ":", "3", "2")
        rule.onNodeWithText("= 1 ч 5 мин 32 с").assertExists()
        save()

        assertCardsAverage("1 час 5 минут 32 секунды")
        scrollTo(hasText("1 ч 5 мин 32 с")).assertExists()
    }
}
