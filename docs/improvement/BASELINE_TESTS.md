# Базовый прогон EditMode-тестов (до изменений)

Дата: 18.12.2026, Unity 6000.2.10f1, сцена AutoMap, запуск через Unity MCP `run_tests(mode="EditMode")`.

Итог: **369 тестов: 366 passed, 3 failed, 0 skipped** (33.1 c).

Падения на старте (не регрессии Исправлятеля, но стоит починить в Раунде 1):
1. `MagicSpellTests.DotEffect_TicksTotalDamageInPortions` — `Expected: not null, But was: null`.
   Вывод: `Can't add script behaviour 'MagicTestDamageable' because it is an editor script. To attach a script it needs to be outside the 'Editor' folder.`
   Файл: `Assets/Tests/EditMode/MagicSpellTests.cs:123`, `Assets/Tests/EditMode/MagicTestDamageable.cs`.
2. `RoadCorridorIndexTests.BuildFromPoints_UsesDistanceToSegment_NotOnlyEndpoints` — `Expected: True, But was: False` (`Assets/Tests/EditMode/RoadCorridorIndexTests.cs:47`).
3. `TutorialTests.Constructor_RejectsInvalidArguments` — ожидается `ArgumentException`, получено `ArgumentNullException` (`TutorialProgress.cs:60`, `TutorialTests.cs:67`; `Assert.Throws<T>` требует точный тип).
