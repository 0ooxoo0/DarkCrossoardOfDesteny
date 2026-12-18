package ru.callaverage.app.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.IntrinsicSize
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Info
import androidx.compose.material.icons.rounded.CalendarMonth
import androidx.compose.material.icons.rounded.DateRange
import androidx.compose.material.icons.rounded.PhoneInTalk
import androidx.compose.material.icons.rounded.Schedule
import androidx.compose.material.icons.rounded.WbSunny
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.AlertDialog
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import ru.callaverage.app.domain.PeriodStats
import ru.callaverage.app.domain.StatsPeriod
import ru.callaverage.app.domain.StatsSnapshot
import ru.callaverage.app.domain.callsCountLabel
import ru.callaverage.app.domain.formatAverage
import ru.callaverage.app.domain.formatTodayLine
import ru.callaverage.app.domain.formatTotalCompact
import ru.callaverage.app.domain.spokenDuration
import ru.callaverage.app.ui.theme.LocalHeroColors
import java.time.ZoneId
import kotlin.math.roundToLong

internal fun periodIcon(period: StatsPeriod): ImageVector = when (period) {
    StatsPeriod.HOUR -> Icons.Rounded.Schedule
    StatsPeriod.DAY -> Icons.Rounded.WbSunny
    StatsPeriod.WEEK -> Icons.Rounded.DateRange
    StatsPeriod.MONTH -> Icons.Rounded.CalendarMonth
}

@Composable
fun AppHeader(
    nowMs: Long,
    zone: ZoneId,
    onInfoClick: () -> Unit,
    modifier: Modifier = Modifier,
) {
    Row(
        modifier = modifier
            .fillMaxWidth()
            .padding(top = 8.dp, bottom = 4.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Box(
            modifier = Modifier
                .size(42.dp)
                .clip(RoundedCornerShape(14.dp))
                .background(MaterialTheme.colorScheme.primary),
            contentAlignment = Alignment.Center,
        ) {
            Icon(
                imageVector = Icons.Rounded.PhoneInTalk,
                contentDescription = null,
                tint = MaterialTheme.colorScheme.onPrimary,
                modifier = Modifier.size(22.dp),
            )
        }
        Spacer(Modifier.width(12.dp))
        Column(modifier = Modifier.weight(1f)) {
            Text(
                text = "Средний звонок",
                style = MaterialTheme.typography.titleLarge,
                color = MaterialTheme.colorScheme.onBackground,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            Spacer(Modifier.height(1.dp))
            Text(
                text = formatTodayLine(nowMs, zone),
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
        }
        IconButton(
            onClick = onInfoClick,
            modifier = Modifier.size(40.dp),
        ) {
            Icon(
                imageVector = Icons.Outlined.Info,
                contentDescription = "Как считается средний звонок",
                tint = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.size(22.dp),
            )
        }
    }
}

@Composable
fun StatsGrid(
    stats: StatsSnapshot,
    modifier: Modifier = Modifier,
) {
    Column(
        modifier = modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(IntrinsicSize.Min),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            StatCard(
                period = StatsPeriod.DAY,
                stats = stats.day,
                modifier = Modifier
                    .weight(1f)
                    .fillMaxHeight(),
            )
            StatCard(
                period = StatsPeriod.HOUR,
                stats = stats.hour,
                modifier = Modifier
                    .weight(1f)
                    .fillMaxHeight(),
            )
        }
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(IntrinsicSize.Min),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            StatCard(
                period = StatsPeriod.WEEK,
                stats = stats.week,
                modifier = Modifier
                    .weight(1f)
                    .fillMaxHeight(),
            )
            StatCard(
                period = StatsPeriod.MONTH,
                stats = stats.month,
                modifier = Modifier
                    .weight(1f)
                    .fillMaxHeight(),
            )
        }
    }
}

@Composable
private fun StatCard(
    period: StatsPeriod,
    stats: PeriodStats,
    modifier: Modifier = Modifier,
) {
    val hero = period == StatsPeriod.DAY
    val colors = MaterialTheme.colorScheme
    val heroColors = LocalHeroColors.current
    val shape = RoundedCornerShape(24.dp)

    val contentColor = if (hero) heroColors.content else colors.onSurface
    val mutedColor = if (hero) heroColors.muted else colors.onSurfaceVariant
    val accentColor = if (hero) heroColors.accent else colors.primary

    val description = if (stats.hasCalls && stats.averageSeconds != null) {
        val average = spokenDuration(stats.averageSeconds.roundToLong())
        "${period.title}: средний звонок $average. ${callsCountLabel(stats.callCount)}, " +
            "всего ${spokenDuration(stats.totalSeconds)}."
    } else {
        "${period.title}: пока нет звонков."
    }

    val baseModifier = if (hero) {
        modifier.shadow(
            elevation = 10.dp,
            shape = shape,
            clip = false,
            ambientColor = heroColors.start.copy(alpha = 0.35f),
            spotColor = heroColors.start.copy(alpha = 0.35f),
        )
    } else {
        modifier
    }

    Box(
        modifier = baseModifier
            .clip(shape)
            .then(
                if (hero) {
                    Modifier.background(Brush.linearGradient(listOf(heroColors.start, heroColors.end)))
                } else {
                    Modifier.background(colors.surface)
                },
            )
            .border(
                width = 1.dp,
                color = if (hero) heroColors.border else colors.outlineVariant.copy(alpha = 0.8f),
                shape = shape,
            )
            .clearAndSetSemantics { contentDescription = description }
            .padding(horizontal = 13.dp, vertical = 12.dp),
    ) {
        Column(modifier = Modifier.fillMaxWidth()) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Icon(
                    imageVector = periodIcon(period),
                    contentDescription = null,
                    tint = accentColor,
                    modifier = Modifier.size(16.dp),
                )
                Spacer(Modifier.width(5.dp))
                Text(
                    text = period.title,
                    style = MaterialTheme.typography.labelMedium.copy(
                        fontWeight = FontWeight.SemiBold,
                        letterSpacing = 0.2.sp,
                    ),
                    color = if (hero) heroColors.content.copy(alpha = 0.94f) else colors.onSurfaceVariant,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                )
            }
            Spacer(Modifier.height(6.dp))
            Text(
                text = stats.averageSeconds?.let(::formatAverage) ?: "—",
                style = MaterialTheme.typography.titleLarge.copy(
                    fontSize = 20.sp,
                    lineHeight = 26.sp,
                    fontWeight = FontWeight.Bold,
                ),
                color = if (stats.hasCalls) {
                    contentColor
                } else {
                    contentColor.copy(alpha = if (hero) 0.65f else 0.45f)
                },
                maxLines = 1,
                overflow = TextOverflow.Ellipsis,
            )
            Spacer(Modifier.height(2.dp))
            Text(
                text = if (stats.hasCalls) {
                    // Non-breaking spaces keep "N звонков" and "X ч Y мин" intact; on very narrow
                    // cards the caption wraps cleanly before the duration.
                    val countPart = callsCountLabel(stats.callCount).replace(' ', '\u00A0')
                    val totalPart = formatTotalCompact(stats.totalSeconds).replace(' ', '\u00A0')
                    "$countPart · $totalPart"
                } else {
                    "пока нет звонков"
                },
                style = MaterialTheme.typography.labelSmall.copy(
                    fontSize = 11.sp,
                    lineHeight = 14.sp,
                    fontWeight = FontWeight.Medium,
                    letterSpacing = 0.sp,
                    fontFeatureSettings = "tnum",
                ),
                color = mutedColor,
                maxLines = 2,
                overflow = TextOverflow.Ellipsis,
            )
        }
    }
}

@Composable
fun InfoDialog(onDismiss: () -> Unit) {
    val colors = MaterialTheme.colorScheme
    AlertDialog(
        onDismissRequest = onDismiss,
        shape = RoundedCornerShape(28.dp),
        containerColor = colors.surface,
        title = {
            Text(
                text = "Как считается",
                style = MaterialTheme.typography.titleLarge,
                color = colors.onSurface,
            )
        },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                StatsPeriod.entries.forEach { period ->
                    Row(verticalAlignment = Alignment.Top) {
                        Box(
                            modifier = Modifier
                                .size(32.dp)
                                .clip(RoundedCornerShape(10.dp))
                                .background(colors.primaryContainer),
                            contentAlignment = Alignment.Center,
                        ) {
                            Icon(
                                imageVector = periodIcon(period),
                                contentDescription = null,
                                tint = colors.primary,
                                modifier = Modifier.size(17.dp),
                            )
                        }
                        Spacer(Modifier.width(10.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = period.title,
                                style = MaterialTheme.typography.titleSmall,
                                color = colors.onSurface,
                            )
                            Text(
                                text = period.description,
                                style = MaterialTheme.typography.bodySmall.copy(lineHeight = 17.sp),
                                color = colors.onSurfaceVariant,
                            )
                        }
                    }
                }
                HorizontalDivider(color = colors.outlineVariant)
                Text(
                    text = "Средний звонок = суммарная длительность звонков за период ÷ количество звонков.",
                    style = MaterialTheme.typography.bodySmall.copy(lineHeight = 17.sp),
                    color = colors.onSurfaceVariant,
                )
            }
        },
        confirmButton = {
            TextButton(onClick = onDismiss) {
                Text(
                    text = "Понятно",
                    fontWeight = FontWeight.SemiBold,
                    color = colors.primary,
                )
            }
        },
    )
}
