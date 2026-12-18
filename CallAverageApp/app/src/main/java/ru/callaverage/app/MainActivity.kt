package ru.callaverage.app

import android.content.Context
import android.content.res.Configuration
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import ru.callaverage.app.ui.CallAverageScreen
import ru.callaverage.app.ui.theme.CallAverageTheme
import java.util.Locale

class MainActivity : ComponentActivity() {

    /**
     * The UI is Russian-only, so force Russian resources (including month names and Material
     * date-picker labels) even when the device language is different.
     */
    override fun attachBaseContext(newBase: Context) {
        val locale = Locale.forLanguageTag("ru")
        Locale.setDefault(locale)
        val configuration = Configuration(newBase.resources.configuration)
        configuration.setLocale(locale)
        super.attachBaseContext(newBase.createConfigurationContext(configuration))
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            CallAverageTheme {
                CallAverageScreen()
            }
        }
    }
}
