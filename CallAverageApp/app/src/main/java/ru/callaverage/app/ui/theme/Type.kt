package ru.callaverage.app.ui.theme

import androidx.compose.material3.Typography
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import ru.callaverage.app.R

val GolosText = FontFamily(
    Font(R.font.golos_text_regular, FontWeight.Normal),
    Font(R.font.golos_text_medium, FontWeight.Medium),
    Font(R.font.golos_text_semibold, FontWeight.SemiBold),
    Font(R.font.golos_text_bold, FontWeight.Bold),
)

private fun golos(
    weight: FontWeight,
    size: Int,
    lineHeight: Int,
    letterSpacing: Double = 0.0,
): TextStyle = TextStyle(
    fontFamily = GolosText,
    fontWeight = weight,
    fontSize = size.sp,
    lineHeight = lineHeight.sp,
    letterSpacing = letterSpacing.sp,
)

val AppTypography = Typography(
    displayLarge = golos(FontWeight.Bold, 56, 62, -1.0),
    displayMedium = golos(FontWeight.Bold, 44, 50, -0.8),
    displaySmall = golos(FontWeight.Bold, 34, 40, -0.5),
    headlineLarge = golos(FontWeight.Bold, 30, 36, -0.4),
    headlineMedium = golos(FontWeight.Bold, 26, 32, -0.3),
    headlineSmall = golos(FontWeight.SemiBold, 22, 28, -0.2),
    titleLarge = golos(FontWeight.Bold, 21, 26, -0.2),
    titleMedium = golos(FontWeight.SemiBold, 16, 22),
    titleSmall = golos(FontWeight.SemiBold, 14, 20),
    bodyLarge = golos(FontWeight.Normal, 16, 24),
    bodyMedium = golos(FontWeight.Normal, 14, 20),
    bodySmall = golos(FontWeight.Normal, 12, 16, 0.1),
    labelLarge = golos(FontWeight.Medium, 14, 20),
    labelMedium = golos(FontWeight.Medium, 12, 16, 0.1),
    labelSmall = golos(FontWeight.Medium, 11, 14, 0.2),
)
