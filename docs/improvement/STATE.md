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
- [x] Раунд 2A: прогон EditMode-тестов в Unity (оркестратор) — первый прогон 2A/2B: **443 теста: 441 passed, 2 failed** (оба в новых тестах 2A/2B), импорт новых ассетов прошёл; повторный после первого пост-фикса — **442/443** (`RetentionTests` прошёл, `AutoMapGatheringTests` всё ещё падал на границе `z == 0`).
- [x] Раунд 2B: бриф → `FIX_BRIEF_ROUND_2B.md`; Исправлятель → `FIXER_ROUND_2B_REPORT.md` (R2-4 Done, R2-5 Done, R2-6 Done в объёме недельных целей/вкладки «Путь»/редкого товара; ротация/офлайн-сводка/тост не делались).
- [x] Раунд 2B: пост-фикс №1 после Unity-прогона — исправлены оба падения (`AutoMapGatheringTests.Planner_SkipsWaterAndSteepSlopes`: ожидание 14 → 14+2 станции=16 с проверкой станций; `RetentionTests.AllFourTasks_GrantsSealBonusOnce`: во втором блоке теста 8 кастов вместо 1 для `cast_8` и явная проверка `AreAllTasksComplete`); production-код не менялся, тесты не ослаблены; `dotnet build` Runtime + EditModeTests — 0 ошибок; коммит `d5e3db79`; раздел «Пост-фикс после Unity-прогона» добавлен в отчёт.
- [x] Раунд 2B: пост-фикс №2 после повторного Unity-прогона (442/443) — `AutoMapGatheringTests.Planner_SkipsWaterAndSteepSlopes` падал на `z == 0`: предикаты считали границу валидной (`x < 0` / `z < 0`), а ассерт требовал строго `> 0`; исправлено на `x <= 0f` / `z <= 0f` (валидная зона строго `x > 0, z > 0`), проверки воды/склона/высоты для всех точек и станций сохранены; для единообразия `AutoMapStationsTests` также переведён на `x <= origin.x` / `z <= origin.z` при строгих `>`; production-код не менялся; `dotnet build` Runtime + EditModeTests — 0 ошибок; коммит `45c62178`.
- [x] Повторный прогон EditMode-тестов в Unity (оркестратор) после пост-фикса №2 — **443/443 passed, 0 failed, 0 skipped** (16.8 c; сцена AutoMap; редактор не фокусировался).
- [x] Раунд 3: финальное ревью Критика (2A+2B, удержание, готовность) → `CRITIC_ROUND_3.md`; бриф → `FIX_BRIEF_ROUND_3.md`.
- [x] Раунд 3: Исправлятель → `FIXER_ROUND_3_REPORT.md` — R3-1 Done (лут AutoMap), R3-2 Done (кнопки паузы), R3-3 Done (статус/таймер/онбординг «Знамений»), R3-4 Done (guard `timeScale` + тест паузы); сборка 4 проектов — 0 ошибок.
- [x] Раунд 3: прогон EditMode-тестов в Unity (оркестратор) — первый прогон после раунда 3: **451 тест: 450 passed, 1 failed** (`TutorialPersistenceTests.Content_ExplainsRetentionLoop` ожидал «Лавка…» вместо фактического «Лавке…»); финальная правка теста `2924d208`; повторный прогон — **451/451 passed, 0 failed, 0 skipped** (16.6 c, сцена AutoMap, редактор не фокусировался).
- [x] Раунд 4: финальная приёмка Критика → `CRITIC_ROUND_4.md`: R3-1/S1 Fixed, R3-2/S2 Fixed, R3-3/S3+S4 Fixed, R3-4 Fixed; новых критичных/средних регрессий нет; **вердикт: готово к плейтесту после ручной проверки** по чек-листу (лут/`Recipe_Healing`, клики кнопок паузы, статус/таймер «Знамений», онбординг, сценарии `timeScale`).
- [x] Ручной плейтест в Unity (оркестратор, 19.12.2026, с разрешения пользователя на захват экрана) → `PLAYTEST_ROUND_4.md`: чистый старт и авто-обучение, пауза и раздельные кнопки «Обучение»/«Знамения», панель «Знамения Небес» (вкладки «Сегодня»/«Лавка»/«Путь», тикающий таймер, лимиты/причины), лут с манекена (`WorldLootContainer` → панель → `R` → `res.meat.raw` в инвентаре), печь и `Recipe_Healing` (варка успешна), Алтарь (`E` → культивация, `nearAltar=True`), задание «Печь и трава» (камни 5→17), покупка в лавке (17→11, травы 2→4, статус «Покупка совершена» сбрасывается после закрытия/открытия) — **все PASS, блокеров нет**. Профиль сохранений/PlayerPrefs после теста восстановлен из бэкапа, Play Mode остановлен, дерево чистое. Остаточное наблюдение: предсуществующий шум предупреждений `Animator: Parameter 'Hash 810620209' does not exist` (не блокер).

## Коммиты Раунда 3
- `ae2db15d fix(loot): подключить подбор лута в AutoMap рантайм-бутстрапом`
- `9fcfbc08 fix(loot): не читать параметры аниматора без контроллера`
- `a145cbb6 fix(ui): развести кнопки «Обучение» и «Знамения» в меню паузы`
- `ca068526 fix(retention): исправить статус и таймер панели, добавить онбординг «Знамений»`
- `10dd3b6d fix(tutorial): вынести онбординг «Знамений» в отдельную карточку`
- `f8d9a5ea fix(ui): уважать владельца паузы и убрать остаточный timeScale`
- `docs(improvement): отчёт Исправлятеля Раунда 3 и обновление STATE`

## Коммиты Раунда 2B
- `dfd73d32 feat(retention): добавить ядро удержания «Знамение Небес»`
- `cd358d6c feat(retention): добавить панель и HUD «Знамение Небес»`
- `eb4fcc4a feat(retention): добавить недельные «Испытания Луны» и вкладку «Путь»`
- `639fc68e docs(improvement): отчёт Исправлятеля Раунда 2B и обновление STATE`
- `d5e3db79 fix(tests): исправить ожидания тестов планировщика и печати дня`
- `2a8cf3b0 docs(improvement): пост-фикс Раунда 2B после Unity-прогона и обновление STATE`
- `45c62178 fix(tests): согласовать граничные предикаты планировщика`
- `docs(improvement): обновить пост-фикс Раунда 2B после повторного Unity-прогона`

## Коммиты Раунда 2A
- `7a4e30d9 fix(world): снять софтлок прорыва, автоэкипировать стартовый меч и укрепить сохранение`
- `120c9034 feat(world): добавить ресурсные узлы, манекены и источники материалов в AutoMap`
- `3f4fbc56 feat(world): добавить алхимическую печь и Алтарь у старта AutoMap`
- `docs(improvement): отчёт Исправлятеля Раунда 2A и обновление STATE`

## Проверка сборки (dotnet)
- Финальная 3: `ThirdParty`, `World`, `Runtime`, `EditModeTests` — 0 ошибок (финальный прогон с `-t:Rebuild`; в `Runtime` 1 старое предупреждение `CS0414` `PlayerController.comboQueued`; новые `.cs`/тесты включены в локальные `.csproj`, у новых файлов есть `.meta`).
  - Ожидается +8 новых EditMode-тестов (3 `AutoMapLootWiringTests`, 3 `RetentionUiTests`, 1 `TutorialPersistenceTests`, 1 `UiPauseStackTests`); Unity-прогон — за оркестратором.
- Финальная 2B: `ThirdParty`, `World`, `Runtime`, `EditModeTests` — 0 ошибок.
  - `Runtime`: 1 существующее предупреждение `CS0414` (`PlayerController.comboQueued`).
- Пост-фикс №1 после Unity-прогона: `dotnet build` `Runtime` (0 ошибок, 1 старое предупреждение `CS0414`) и `EditModeTests` (0 ошибок, 0 предупреждений) — успешно.
- Пост-фикс №2: `dotnet build` `Runtime` (0 ошибок, 1 старое предупреждение `CS0414`) и `EditModeTests` (0 ошибок, 0 предупреждений) — успешно.
- Новые файлы Retention и тесты добавлены в локальные `.csproj`; Unity EditMode-прогон 2A/2B: первый — **443 теста, 441 passed, 2 failed**, повторный после пост-фикса №1 — **442/443** (остался граничный случай `z == 0`, исправлен пост-фиксом №2); **финальный повторный прогон после пост-фикса №2 — 443/443 passed, 0 failed** (16.8 c); **после Раунда 3 и правки теста `2924d208` — 451/451 passed, 0 failed** (16.6 c).
- **Посторонние параллельные изменения:** другой процесс параллельно вёл систему книг и правки gameplay; его файлы мы не трогали и не коммитили. В истории репозитория появились его коммиты (`3c01dd8a feat(books): ...`, `0f4454ef fix(gameplay): ...`) — они не относятся к нашим раундам. Наши коммиты содержат только файлы Раунда 2A/2B (и импортированный `Assets/Scripts/Retention/UI.meta`). Финальный Unity-прогон 443/443 прошёл на текущем рабочем дереве (включая эти изменения).

## Заметки
- Основная сцена: `Assets/Scenes/AutoMap.unity`; сцена/префабы не редактировались.
- Раунд 1: 400/400 EditMode passed (369 базовых + 31 новый), 3 базовых падения починены.
- 2A: штраф материалов при провале прорыва по умолчанию выключен; стартовый `sword_item` автоэкипируется; `ItemCatalog` 51/51; `AutoMapPersistenceBootstrap` не трогает сохранение при пустом каталоге; `Capture` не помечает пустой мост; `AutoMapWorldContentBootstrap` создаёт узлы/манекены/станции; таблицы лута покрывают все материалы реалмов и рецептов; тексты туториала обновлены.
- 2B: `Assets/Scripts/Retention/*` + `UI/*` — `RetentionState` (дни/серия/4 омена/4 задания/печать/магазин 12 товаров/перековка/недельные цели), `RetentionStore` (JSON `.tmp/.bak`), `RetentionService` (AutoMap, order -70, хуки событий/медитации/30с смены даты, внешние множители `MeditationController` и `AlchemyService`), `RetentionConfig.asset` в `Resources/Retention`; UI: `RetentionPanelUI` (вкладки «Сегодня»/«Лавка»/«Путь», PauseCoordinator + GameMenuController), `RetentionHudChipUI` (top-right под миникартой), `RetentionPauseMenuHook` (кнопка «Знамения»), `RetentionPanelModel`. `CultivationUIRoot.IsInputBlocked`/`Update` и `CultivationUI.Open` блокируются при открытой панели удержания.
- Недельные опциональные части R2-6 (ротация дневных товаров, офлайн-сводка, тосты) и полная унификация легаси-пауз (N-04) — на следующие раунды.
- 2B пост-фикс: оба падения Unity-прогона — дефекты тестовых ожиданий/данных, не production-кода. `WorldContentPlanner` уже включает печь и Алтарь (`AddStation`): 14 узлов/манекенов + 2 станции = 16, все соблюдают воду/склон/зазор; `RetentionState.TryClaimSeal` корректен — в тесте не хватало 8 кастов для задания `cast_8` во втором блоке.
- 2B пост-фикс №2: причина оставшегося падения `Planner_SkipsWaterAndSteepSlopes` — несогласованность границы в тесте (`x < 0` / `z < 0` считали `0` валидным, ассерт требовал `> 0`). Предикаты исправлены на `x <= 0f` / `z <= 0f` в `AutoMapGatheringTests` и на `x <= origin.x` / `z <= origin.z` в `AutoMapStationsTests`; проверки воды/склона/высоты и станций не ослаблены, `WorldContentPlanner` не менялся.
- 3: R3-1 — новый `AutoMapLootBootstrap` (AfterSceneLoad, только AutoMap, идемпотентный `Wire`, добавление `LootPickupController`/`LootPointerController`, связывание `LootPanelUI`/`LootKeyboardController`/`LootViewArea`, `Configure` в компонентах, тест `AutoMapLootWiringTests`). R3-2 — `PauseMenuButtonLayout` (кнопки 200×200: «Обучение» `(750,150)`, «Знамения» `(750,-150)`), оба хука используют helper, тест геометрии. R3-3 — `RetentionShopStatusModel` + `FormatShopStatusMessage/IsShopStatusSuccess`, статус сбрасывается на Open/SelectTab/Close, ошибка показывает `LastActionReason` выбранного товара, убраны двойные `Refresh`; таймер панели тикает раз в секунду по unscaled-времени без полного Refresh; онбординг — отдельная карточка «Знамения Небес» в `TutorialContent`. R3-4 — `PauseCoordinator.IsPauseActive/CanResumeGameplay` учитывают стек, легаси-панели и открытые «Знамения»; guard в `TutorialController` и `UiManager.CloseUI`, троттлинг ретраев ссылок `RetentionService.Update` (2 с), тест сценария закрытия панели при другом владельце. Прямой `timeScale` остался в `InventoryPanelUI`, `UiManager.OpenUI/OnDestroy`, `PauseMenuController.QuitGame` (осознанно, без большого рефакторинга).

## Раунд 5A (критические баги боя, ввода, лута, камеры, вспышки) — выполнен
- [x] 5A-1 InputActionRegistry: перегенерирован `Assets/Resources/InputActionRegistry.asset` (валидный `m_Script`, 26 действий), мерж недостающих действий в `InputRemapManager.BuildRegistry`, `InputRegistryTests` — Done.
- [x] 5A-2 Животные/пауки: trigger-капсулы животных, `IDamageable` и новое поведение пауков, скрытые группы 2–4 в 16–35 м вне конуса камеры (планировщик + спавнер), лимиты/деспавн, тесты `WorldDamageTests` — Done.
- [x] 5A-3 Лут: слой `Loot` (19), один trigger-коллайдер контейнера, без коллайдера у `ItemEffect`; hover/клавиатурное владение, повторное открытие без reopenDelay для hover, панель держится под курсором, `LootViewArea` расширена у ног; `LootOwnershipTests`, обновлены `LootViewAreaTests`/`AutoMapLootWiringTests` — Done.
- [x] 5A-4 Вспышка/impact: полноэкранный флеш отключён (`flashAlpha=0`), `ImpactEffectNormalizer` нормализует Red Impact/Fire Impact/взрывы снарядов, `hitStopDuration=0.04`; тесты — Done.
- [x] 5A-5 Камера: быстрый поворот без болтанки/полёта на старте, ввод через Look/delta с блокировкой при свободном курсоре, плечевой сдвиг 0.7 м при прицеле, прижим к земле через лимит Baze без рывка поворота, `FollowObjectView` выключен; `CameraRigTests` — Done.
- [x] 5A-6 Манекены: 45 HP + `EnemyHealthBar` + `EnemyHitReaction` + лут, `DamagePopup` крупнее (9 pt / scale 0.28), тест — Done.
- [x] 5A-7 `MoveMode`/`AttackIndex` пишутся только при наличии параметров в контроллере, тест — Done.
- Коммиты 5A: `47928ce4`, `ed4c56f0`, `59e37a14`, `cd69990c`, `99003571`, `c918e0e1`, `b3b0f225`, `7af42cbc`, `af031e01`, `bdacdd14`. Подробности, риски и чек-лист Play — в `docs/improvement/FIXER_ROUND_5A_REPORT.md`.
- Сборка 5A: `ThirdParty`, `World`, `Runtime`, `EditModeTests` — 0 ошибок (в `Runtime` одно старое `CS0414` `PlayerController.comboQueued`). Unity-импорт/EditMode/Play-прогон — за оркестратором; следующий этап — 5B (магия/анимации/хват).
- **Пост-фикс после Unity-прогона 5A** (первый прогон 423/485, 62 failed — две корневые причины + каскад): `82ffa866` — `LootLayer.FallbackMask` в инициализаторах полей `LootPointerController`/`LootViewArea` вместо `NameToLayer`; `0a874f71` — `InputActionRegistry` вынесен в отдельный `Assets/Scripts/Input/InputActionRegistry.cs` (+`.meta`, guid в `InputActionRegistry.asset` обновлён, `.csproj`). Сборка 4 проектов — 0 ошибок; повторный Unity-прогон — за оркестратором.

## Раунд 5B (магия от руки, каст-анимации, взрывы, щиты, трейл, прицел, хват меча) — выполнен
- [x] 5B-1 Магия от руки: `SpellHandAnchor` (SpellMuzzle у `RightHand`), `AbilitySystem.ResolveMuzzle`/`BuildSpellSpec`/`MagicProjectile.Launch`/`CultivationCastController` используют точку от руки; `SpellHandVfx` (Blue Fire, масштаб 0.085, без Smoke/Distortion/Background, maxParticles ≤64, вкл по aiming/касту, выкл в блокировках) — Done (`d936601f`).
- [x] 5B-2 Каст-анимации: исправлены `castAnimation` 4 ассетов на `SpellCast`; в `PlayerCombat.controller` слои `CastAim` (`CastingLoop`) и `Cast` (`SpellCast`) с `UpperBody.mask`; `SpellCastAnimator` кэширует слои, плавно ведёт веса, не подменяет контроллер; `WeaponManager.PlayCastAnimation` кэширует override как фолбэк — Done (`1ffd0a85`, `d0d5386c`).
- [x] 5B-3 Взрывы/щиты/трейл: `Fireball` impact → `Toon Explosion`, профили `Explosion`/`ExplosionBomb` в `ImpactEffectNormalizer`; `ShieldVfxNormalizer` + Self-VFX на игроке (без коллайдеров, масштаб ~1.4 м, замена/смерть/OnDisable); `vfxPrefab` у 5 техник-щитов, 5 Tree-щитов починены (Block/35/5), `Block` не melee в мосте; `WeaponTrailController` (меч — кончик, кулаки — кисти, emitting только в атаке, пересоздание при смене оружия) — Done (`a8ed3cbd`).
- [x] 5B-4 Прицел: `MagicAimPreviewPolicy.RingVisibility`, честный `TrySnapToGround` в `Show`/`DrawRing`, `HasGroundSupport` для GroundArea, `ResolveAimPoint` не подменяет землю под кастером без опоры; `TryCancelAim` и приоритет Esc над паузой; `cancelKey` в `Player.prefab` = 60 (`Key.Escape`; 27 — это `Key.M`), нормализация `None` — Done (`3337f47e`).
- [x] 5B-5 Хват меча: поля калибровки в `WeaponData`, `Sword.asset` (gripPoint/axis/длина/радиус), `WeaponGripMath` (чистая математика + `EstimateFromBounds`), `CreateSword` выравнивает модель по кисти/костям и создаёт `BladeHitbox` вдоль лезвия; `animatorOverride` помечен устаревшим — Done (`4ba9364d`).
- Новые тесты: +23 (`SpellMagicTests` 10, `MagicCombatVfxTests` 5, `MagicAimPolicyTests` 4, `WeaponGripTests` 4) → ожидается 508 EditMode-тестов; `PlayerCombatControllerTests` осмысленно расширен локальным паком клипов каста.
- Сборка 5B: `ThirdParty`, `World`, `Runtime`, `EditModeTests` — 0 ошибок (в `Runtime` одно старое `CS0414`). Unity-импорт/EditMode/Play-прогон — за оркестратором; следующий этап — 5C (Alt-HUD/скрытие HUD).
- Подробности, риски и чек-лист Play — в `docs/improvement/FIXER_ROUND_5B_REPORT.md`.
