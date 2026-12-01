using System.Diagnostics;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Бюджет времени на шаг стриминга: «не начинать новую операцию, если бюджет уже исчерпан».
    /// Операцию нельзя прервать на середине, поэтому проверка идёт ПЕРЕД началом следующей.
    /// </summary>
    public struct FrameBudget
    {
        private readonly double _budgetMs;
        private readonly long _startTicks;

        /// <summary>Запускает отсчёт бюджета в миллисекундах.</summary>
        public FrameBudget(float budgetMs)
        {
            _budgetMs = budgetMs;
            _startTicks = Stopwatch.GetTimestamp();
        }

        /// <summary>Сколько миллисекунд прошло с начала шага.</summary>
        public double ElapsedMs => (Stopwatch.GetTimestamp() - _startTicks) * 1000d / Stopwatch.Frequency;

        /// <summary>true, пока в бюджете осталось время на следующую операцию.</summary>
        public bool HasTimeLeft() => ElapsedMs < _budgetMs;
    }
}
