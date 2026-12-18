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
- [x] Раунд 2B: бриф → `FIX_BRIEF_ROUND_2B.md`; Исправлятель → `FIXER_ROUND_2B_REPORT.md` (R2-4 Done, R2-5 Done, R2-6 Done в объёме недельных целей/вкладки «Путь»/редкого товара; ротация/офлайн-сводка/тост не делались).
- [ ] Раунд 2B: прогон EditMode-тестов в Unity (оркестратор) — `RetentionTests`, `RetentionAssetTests`, `RetentionUiTests` + существующие; ручная проверка UI.
- [ ] Финальная проверка и итог пользователю.

## Коммиты Раунда 2B
- `dfd73d32 feat(retention): добавить ядро удержания «Знамение Небес»`
- `cd358d6c feat(retention): добавить панель и HUD «Знамение Небес»`
- `eb4fcc4a feat(retention): добавить недельные «Испытания Луны» и вкладку «Путь»`
- `docs(improvement): отчёт Исправлятеля Раунда 2B и обновление STATE`

## Коммиты Раунда 2A
- `7a4e30d9 fix(world): снять софтлок прорыва, автоэкипировать стартовый меч и укрепить сохранение`
- `120c9034 feat(world): добавить ресурсные узлы, манекены и источники материалов в AutoMap`
- `3f4fbc56 feat(world): добавить алхимическую печь и Алтарь у старта AutoMap`
- `docs(improvement): отчёт Исправлятеля Раунда 2A и обновление STATE`

## Проверка сборки (dotnet)
- Финальная 2B: `ThirdParty`, `World`, `Runtime`, `EditModeTests` — 0 ошибок.
  - `Runtime`: 1 существующее предупреждение `CS0414` (`PlayerController.comboQueued`).
- Новые файлы Retention и тесты добавлены в локальные `.csproj`; Unity-тесты после 2A/2B ещё не запускались (запустит оркестратор).
- **Посторонние параллельные изменения:** в рабочем дереве остаются незакоммиченные файлы другого процесса (Books/книги: `Assets/Scripts/Books/*`, `Assets/Books/*`, `BookSystemTests.cs`, правки `ItemData.cs`, `ItemTypeInfo.cs`, `InventorySetup.cs`, `Altar.cs`, `PlayerInteraction.cs`, `LootPointerController.cs`, камер, `PersistenceTests.cs`, `TutorialContent.cs`, `slnx`, TMP-шрифта). Не коммитить/не править их; наши коммиты содержат только файлы Раунда 2B/2A. Финальная сборка 4 проектов с ними прошла (0 ошибок).

## Заметки
- Основная сцена: `Assets/Scenes/AutoMap.unity`; сцена/префабы не редактировались.
- Раунд 1: 400/400 EditMode passed (369 базовых + 31 новый), 3 базовых падения починены.
- 2A: штраф материалов при провале прорыва по умолчанию выключен; стартовый `sword_item` автоэкипируется; `ItemCatalog` 51/51; `AutoMapPersistenceBootstrap` не трогает сохранение при пустом каталоге; `Capture` не помечает пустой мост; `AutoMapWorldContentBootstrap` создаёт узлы/манекены/станции; таблицы лута покрывают все материалы реалмов и рецептов; тексты туториала обновлены.
- 2B: `Assets/Scripts/Retention/*` + `UI/*` — `RetentionState` (дни/серия/4 омена/4 задания/печать/магазин 12 товаров/перековка/недельные цели), `RetentionStore` (JSON `.tmp/.bak`), `RetentionService` (AutoMap, order -70, хуки событий/медитации/30с смены даты, внешние множители `MeditationController` и `AlchemyService`), `RetentionConfig.asset` в `Resources/Retention`; UI: `RetentionPanelUI` (вкладки «Сегодня»/«Лавка»/«Путь», PauseCoordinator + GameMenuController), `RetentionHudChipUI` (top-right под миникартой), `RetentionPauseMenuHook` (кнопка «Знамения»), `RetentionPanelModel`. `CultivationUIRoot.IsInputBlocked`/`Update` и `CultivationUI.Open` блокируются при открытой панели удержания.
- Недельные опциональные части R2-6 (ротация дневных товаров, офлайн-сводка, тосты) и полная унификация легаси-пауз (N-04) — на следующие раунды.
