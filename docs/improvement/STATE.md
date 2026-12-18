# STATE — улучшение игры (критик ↔ исправлятель)

Обновляется после каждого шага. Нужен для продолжения после перезапуска сервера.

## Текущий этап
- [x] Извлечён свежий текст описания из вложения → `docs/improvement/design_brief_full.md` (42 docx).
- [x] Написан контекст и мастер-промты → `docs/improvement/00_CONTEXT.md`, `PROMPT_CRITIC.md`, `PROMPT_FIXER.md`.
- [x] Раунд 1: Критик — полный аудит → `CRITIC_ROUND_1.md`.
- [x] Раунд 1: бриф → `FIX_BRIEF_ROUND_1.md`.
- [x] Раунд 1: Исправлятель → `FIXER_ROUND_1_REPORT.md` (R1-0, R1-1, R1-3, R1-4, R1-5, R1-7 — Done; R1-2/R1-6 вне рамок).
- [x] Раунд 1: прогон EditMode-тестов в Unity (оркестратор) — **400/400 passed, 0 failed**.
- [x] Раунд 2: повторное ревью Критика → `CRITIC_ROUND_2.md`.
- [x] Раунд 2A: бриф → `FIX_BRIEF_ROUND_2A.md`; Исправлятель → `FIXER_ROUND_2A_REPORT.md` (R2-1, R2-2, R2-3 — Done).
- [ ] Раунд 2A: прогон EditMode-тестов в Unity (оркестратор) — новые `AutoMapGatheringTests`, `AutoMapStationsTests`, обновлённые тесты.
- [ ] Раунд 2B: удержание «Знамение Небес» (R2-4/R2-5, опционально R2-6) — не начинать до зелёного 2A.
- [ ] Финальная проверка и итог пользователю.

## Коммиты Раунда 2A
- `7a4e30d9 fix(world): снять софтлок прорыва, автоэкипировать стартовый меч и укрепить сохранение`
- `120c9034 feat(world): добавить ресурсные узлы, манекены и источники материалов в AutoMap`
- `3f4fbc56 feat(world): добавить алхимическую печь и Алтарь у старта AutoMap`
- `docs(improvement): отчёт Исправлятеля Раунда 2A и обновление STATE`

## Проверка сборки (dotnet)
- `ThirdParty`, `World` — 0 ошибок, 0 предупреждений.
- `Runtime` (наши изменения, без посторонних файлов) — 0 ошибок, 1 существующее предупреждение `CS0414` (`PlayerController.comboQueued`).
- `EditModeTests` — 0 ошибок, 0 предупреждений.
- **Посторонние параллельные изменения:** в рабочем дереве есть незакоммиченные `Assets/Scripts/Books/*` + правки `ItemData.cs`/`ItemTypeInfo.cs`/`InventorySetup.cs`/`slnx` (система книг, не наши). На момент отчёта полный `dotnet build DarkCrossroad.Runtime.csproj` падает на их незавершённом `BookCatalog.cs` (`bookId` недоступен; файлы активно меняются параллельно). Наши файлы компилируются чисто (проверено копией `Runtime.csproj` без `Books`: 0 ошибок, 1 старое предупреждение; `EditModeTests` — 0 ошибок). Не коммитить и не править чужие файлы; владельцу/оркестратору нужно дособрать или убрать их.
- Unity EditMode-тесты после 2A ещё не запускались (запустит оркестратор).

## Заметки
- Основная сцена: `Assets/Scenes/AutoMap.unity`; сцена/префабы не редактировались.
- Раунд 1: 400/400 EditMode passed (369 базовых + 31 новый), 3 базовых падения починены.
- 2A: штраф материалов при провале прорыва по умолчанию выключен (`breakthroughFailureMaterialPenalty = false`); стартовый `sword_item` автоэкипируется; `ItemCatalog` 51/51; `AutoMapPersistenceBootstrap` не трогает сохранение при пустом каталоге; `Capture` не помечает пустой мост как сохранённые слоты.
- 2A: `WorldResourceConfig` в `Resources/Cultivation`, `AutoMapWorldContentBootstrap` (order -95) создаёт 4 травы смертного, 2 духовные травы, 3 нефритовых камня, 2 дерева, 3 манекена с респавном 60 с, `WorldLootService`; там же — `AlchemyStation` (5 рецептов) и `Altar` (3×2×3 trigger, MeditationZone ×2, респавн у Алтаря) в 4 м от старта; таблицы лута покрывают все материалы реалмов и рецептов; тексты туториала обновлены.
- Ключевые новые точки 2A: `WorldResourceConfig.asset`, `WorldContentPlanner`, `AutoMapWorldContentBootstrap`, `AlchemyStation.Configure`, `HarvestableObject.Configure`, `EnemyHealth.Configure`, `WorldLootService.Configure`.
- Из «Плана на ближайшую разработку» ещё не сделаны/не проверены: удержание 2B (R2-4/R2-5/R2-6), крафт (кроме алхимии), нормальная боевка/эффект нажатия, полет на мече.
