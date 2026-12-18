# STATE — улучшение игры (критик ↔ исправлятель)

Обновляется после каждого шага. Нужен для продолжения после перезапуска сервера.

## Текущий этап
- [x] Извлечён свежий текст описания из вложения → `docs/improvement/design_brief_full.md` (42 docx).
- [x] Написан контекст и мастер-промты → `docs/improvement/00_CONTEXT.md`, `PROMPT_CRITIC.md`, `PROMPT_FIXER.md`.
- [x] Раунд 1: Критик — полный аудит → `CRITIC_ROUND_1.md`.
- [x] Раунд 1: бриф → `FIX_BRIEF_ROUND_1.md`.
- [x] Раунд 1: Исправлятель → `FIXER_ROUND_1_REPORT.md` (R1-0, R1-1, R1-3, R1-4, R1-5, R1-7 — Done; R1-2/R1-6 вне рамок).
- [x] Раунд 1: прогон EditMode-тестов в Unity (оркестратор) — **400/400 passed, 0 failed** (15.3 c; 369 базовых + 31 новый; 3 базовых падения починены). Unity импортировал новые `.meta`/`ItemCatalog.asset`; редактор остался в фоне (`is_focused:false`).
- [ ] Раунд 2: повторное ревью Критика → `CRITIC_ROUND_2.md`.
- [ ] Раунд 2: бриф + Исправлятель (в т.ч. R1-2: добыча/манекены/печь/Алтарь в AutoMap; R1-6: удержание «Знамение Небес»).
- [ ] Финальная проверка и итог пользователю.

## Коммиты Раунда 1
- `d47b09c5 fix(tests): починить три базовых падения EditMode-тестов`
- `2c70b395 feat(persistence): сохранить инвентарь и культивацию в AutoMap с резервными копиями`
- `6e263263 fix(combat): восстанавливать слоты техник 4–5 и вооружать оружием из инвентаря`
- `ab6c9c8f fix(cultivation): сделать провал прорыва платным и починить дерево Дао`
- `e49cb9ba fix(ui): единый стек паузы, штраф за ручную остановку медитации и скрытый debug HUD`
- `b0831595 feat(tutorial): авто-старт и сохранение обучения, честные тексты карточек`
- `docs(improvement): отчёт Исправлятеля Раунда 1 и обновление STATE`

## Проверка сборки (dotnet)
- Финальная: `ThirdParty`, `World`, `Runtime`, `EditModeTests` — 0 ошибок.
  - `Runtime`: 1 существующее предупреждение `CS0414` (`PlayerController.comboQueued`).
- `dotnet test` не запускает Unity Test Framework; EditMode-тесты проверены компиляцией.
- **Unity EditMode (MCP): 400/400 passed, 0 failed** (18.12.2026, 15.3 c). Новые `PersistenceTests`, `TechniquePersistenceTests`, `CultivationRulesTests`, `UiPauseStackTests`, `TutorialPersistenceTests` прошли; 3 базовых падения починены. Unity сгенерировал `.meta` для папок `Assets/Resources/Items` и `Assets/Scripts/Combat/Testing` (закоммичены).
- `.csproj` генерируемые/gitignored: локально новые `.cs` добавлены для `dotnet build`; в git — `.cs` + `.meta` + `Assets/Resources/Items/ItemCatalog.asset`.

## Заметки
- Unity Editor был подключён к MCP (`DarkCrossoardOfDesteny@430780951c306dcb`, сцена AutoMap). Тесты запускает оркестратор через `unityMCP.run_tests` (EditMode) и `get_test_job`.
- Базовый прогон EditMode до изменений: 369 тестов — 366 passed, 3 failed (см. `BASELINE_TESTS.md`). Все 3 падения исправлены в R1-0 (причина: `MagicTestDamageable` в editor-only сборке; тестовые точки дороги в XY вместо XZ; контракт `ArgumentNullException` для `null` в `TutorialProgress`).
- Основная сцена: `Assets/Scenes/AutoMap.unity`; сцена/префабы в Раунде 1 не редактировались — сохранение инвентаря, мост оружия и авто-старт обучения подключены runtime-бутстрапами.
- Ключевые новые точки: `AutoMapPersistenceBootstrap`, `ItemCatalog.asset` (Resources/Items), `InventorySaveStorage`, `PlayerWeaponEquipBridge`, `PauseCoordinator`/`PauseStack`, `TutorialPersistence`.
- Из «Плана на ближайшую разработку» ещё не сделаны/не проверены: крафт (кроме алхимии), сбор дерева/камня в AutoMap, полет на мече, удержание/ежедневки/валюта/магазин, нормальная боевка/эффект нажатия.
