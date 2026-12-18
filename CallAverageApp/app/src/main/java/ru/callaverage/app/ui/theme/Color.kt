package ru.callaverage.app.ui.theme

import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color

@Immutable
data class HeroColors(
    val start: Color,
    val end: Color,
    val content: Color,
    val muted: Color,
    val accent: Color,
    val border: Color,
)

val LightHeroColors = HeroColors(
    start = Color(0xFF11735E),
    end = Color(0xFF0A4F42),
    content = Color(0xFFFFFFFF),
    muted = Color(0xFFD5EEE6),
    accent = Color(0xFFFFC56B),
    border = Color(0x00000000),
)

val DarkHeroColors = HeroColors(
    start = Color(0xFF1C7C67),
    end = Color(0xFF10463A),
    content = Color(0xFFF4FCF8),
    muted = Color(0xFFC4E3D9),
    accent = Color(0xFFFFC56B),
    border = Color(0x14FFFFFF),
)

val LocalHeroColors = staticCompositionLocalOf { LightHeroColors }
