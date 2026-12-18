package ru.callaverage.app

import androidx.lifecycle.ViewModelProvider
import androidx.test.core.app.ActivityScenario
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import org.robolectric.annotation.GraphicsMode
import ru.callaverage.app.ui.MainViewModel

/** Smoke test for the real launcher Activity and its production ViewModel factory. */
@RunWith(RobolectricTestRunner::class)
@GraphicsMode(GraphicsMode.Mode.NATIVE)
@Config(sdk = [34], qualifiers = "en-rUS-w360dp-h800dp-xhdpi")
class MainActivityTest {

    @Test
    fun activityLaunches_andForcesRussianLocaleForUiResources() {
        ActivityScenario.launch(MainActivity::class.java).use { scenario ->
            scenario.onActivity { activity ->
                assertEquals("ru", activity.resources.configuration.locales[0].language)
                assertEquals("Средний звонок", activity.getString(R.string.app_name))

                // The Compose screen has already asked for MainViewModel through its production
                // factory; requesting the same default key returns that existing instance.
                val viewModel = ViewModelProvider(
                    activity,
                    MainViewModel.productionFactory(activity.application),
                )[MainViewModel::class.java]
                assertNotNull(viewModel)
            }
        }
    }
}
