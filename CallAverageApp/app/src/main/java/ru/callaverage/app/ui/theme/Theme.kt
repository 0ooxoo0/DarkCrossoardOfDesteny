package ru.callaverage.app.ui.theme

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.graphics.Color

private val LightColors = lightColorScheme(
    primary = Color(0xFF0E6B57),
    onPrimary = Color(0xFFFFFFFF),
    primaryContainer = Color(0xFFCFEFE4),
    onPrimaryContainer = Color(0xFF063A2E),
    secondary = Color(0xFFB05B1A),
    onSecondary = Color(0xFFFFFFFF),
    secondaryContainer = Color(0xFFFFE2CC),
    onSecondaryContainer = Color(0xFF462200),
    tertiary = Color(0xFF3B6470),
    onTertiary = Color(0xFFFFFFFF),
    tertiaryContainer = Color(0xFFBFE9F5),
    onTertiaryContainer = Color(0xFF0D3440),
    error = Color(0xFFB3261E),
    onError = Color(0xFFFFFFFF),
    errorContainer = Color(0xFFFFDAD6),
    onErrorContainer = Color(0xFF410002),
    background = Color(0xFFF3F6F2),
    onBackground = Color(0xFF12201B),
    surface = Color(0xFFFFFFFF),
    onSurface = Color(0xFF12201B),
    surfaceVariant = Color(0xFFE2EBE6),
    onSurfaceVariant = Color(0xFF55655E),
    outline = Color(0xFF87978F),
    outlineVariant = Color(0xFFD8E3DD),
    scrim = Color(0xFF000000),
    inverseSurface = Color(0xFF25332D),
    inverseOnSurface = Color(0xFFEDF5F0),
    inversePrimary = Color(0xFF8AD9C2),
    surfaceDim = Color(0xFFD7DFDA),
    surfaceBright = Color(0xFFF9FBF9),
    surfaceContainerLowest = Color(0xFFFFFFFF),
    surfaceContainerLow = Color(0xFFF8FAF8),
    surfaceContainer = Color(0xFFEDF2EE),
    surfaceContainerHigh = Color(0xFFE6EEE9),
    surfaceContainerHighest = Color(0xFFDEE8E2),
)

private val DarkColors = darkColorScheme(
    primary = Color(0xFF74DFC2),
    onPrimary = Color(0xFF00382C),
    primaryContainer = Color(0xFF1B4E41),
    onPrimaryContainer = Color(0xFFB7F3E0),
    secondary = Color(0xFFFFB77A),
    onSecondary = Color(0xFF4D2600),
    secondaryContainer = Color(0xFF6A3A0E),
    onSecondaryContainer = Color(0xFFFFDCC2),
    tertiary = Color(0xFFA5CDD9),
    onTertiary = Color(0xFF0D3440),
    tertiaryContainer = Color(0xFF274C57),
    onTertiaryContainer = Color(0xFFC1E9F5),
    error = Color(0xFFFFB4AB),
    onError = Color(0xFF690005),
    errorContainer = Color(0xFF93000A),
    onErrorContainer = Color(0xFFFFDAD6),
    background = Color(0xFF0B1210),
    onBackground = Color(0xFFE3EDE8),
    surface = Color(0xFF121C18),
    onSurface = Color(0xFFE3EDE8),
    surfaceVariant = Color(0xFF2A3A34),
    onSurfaceVariant = Color(0xFFA4B5AC),
    outline = Color(0xFF6F8178),
    outlineVariant = Color(0xFF2C3C36),
    scrim = Color(0xFF000000),
    inverseSurface = Color(0xFFE3EDE8),
    inverseOnSurface = Color(0xFF25332D),
    inversePrimary = Color(0xFF0E6B57),
    surfaceDim = Color(0xFF0B1210),
    surfaceBright = Color(0xFF2D3B35),
    surfaceContainerLowest = Color(0xFF070D0B),
    surfaceContainerLow = Color(0xFF121C18),
    surfaceContainer = Color(0xFF19251F),
    surfaceContainerHigh = Color(0xFF223029),
    surfaceContainerHighest = Color(0xFF2B3B34),
)

@Composable
fun CallAverageTheme(
    darkTheme: Boolean = isSystemInDarkTheme(),
    content: @Composable () -> Unit,
) {
    val colorScheme = if (darkTheme) DarkColors else LightColors
    val heroColors = if (darkTheme) DarkHeroColors else LightHeroColors
    CompositionLocalProvider(LocalHeroColors provides heroColors) {
        MaterialTheme(
            colorScheme = colorScheme,
            typography = AppTypography,
            content = content,
        )
    }
}
