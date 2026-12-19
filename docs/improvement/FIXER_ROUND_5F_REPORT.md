# Отчёт Исправителя — Раунд 5F (финальный): закрытие находок Критика C6-01..C6-17 и Playtest Round 5

Основание: `docs/improvement/FIX_BRIEF_ROUND_5F.md`, `CRITIC_ROUND_6.md`, `PLAYTEST_ROUND_5.md`.
Состояние на входе: 573 EditMode-теста (заявлено оркестратором), `dotnet build` 4 проектов — 0 ошибок; 5A–5E, книги/outline и пользовательские правки сохранены.
Дата: 19.12.2026.

## Статусы задач

- **6F-1 (C6-01) — Done.**
- **6F-2 (C6-02) — Done.**
- **6F-3 (C6-03) — Done.**
- **6F-4 (C6-06, C6-07, C6-13) — Done.**
- **6F-5 (C6-04, C6-05) — Done (визуал позы/эффекта — на Play-скриншоты оркестратора).**
- **6F-6 (C6-08) — Done.**
- **6F-7 (C6-09) — Done.**
- **6F-8 (C6-10, C6-11, C6-17) — Done.**
- **6F-9 (C6-12, C6-14, C6-16) — Done (вёрстка — на Play-скриншоты).**
- **6F-10 (C6-15) — Done.**

## P0 — S2

### 6F-1. C6-01 — хват меча: world→local ориентация кисти
- **Коммит:** `3f1c62ec`.
- **Файлы:** `Assets/Scripts/Combat/WeaponGripMath.cs`, `Assets/Scripts/Combat/WeaponManager.cs`, `Assets/Tests/EditMode/WeaponGripTests.cs`.
- **Что сделано:** добавлен `WeaponGripMath.ComputeModelPoseForHand(weapon, hand, worldBladeDirection, worldGuardDirection, ...)`, который переводит мировые направления лезвия/гарды в локальное пространство `rightHand` (`InverseTransformDirection`) до `ComputeModelPose`. `WeaponManager.CreateSword` переведён на этот путь. Позиция рукояти (`gripPointLocal`) и хитбокс `BladeHitbox` считаются в той же локальной системе и остаются в ладони/вдоль лезвия. `Sword.asset` не менялся: при исправленной математике текущие `gripPointLocal (0,-0.12,0)`, `bladeAxis +Y`, `bladeLength 1.16`, `bladeRadius 0.075` логически согласованы (при необходимости точечной калибровки по Play-скриншоту — см. риски).
- **Тесты:** +2 в `WeaponGripTests`: (1) `ComputeModelPoseForHand` с повёрнутой кистью (`Euler(35,70,-25)`) и повёрнутым родителем, мировое лезвие по линии `MiddleProximal - RightHand` (эквивалент — заданный мировой вектор), гарда по линии костяшек, рукоять в origin кисти; (2) `WeaponManager.CreateSword` с нетривиальным поворотом кисти/родителя: fallback-лезвие вдоль мировой `hand.forward`, хитбокс совпадает с лезвием, смена на кулаки и обратно не ломает модель.
- **Осталось на Play:** визуально рукоять в кулаке/лезвие по линии удара, калибровка `gripLocalEulerAngles` при необходимости.

### 6F-2. C6-02 — курсор после инвентаря, открытого с карты/Alt
- **Коммит:** `72023a83`.
- **Файлы:** `Assets/Scripts/Inventary/Script/UI/InventoryPanelUI.cs`, `Assets/Scripts/UI/GameMenuController.cs`, `Assets/Tests/EditMode/HudAltModeTests.cs`.
- **Что сделано:** из `InventoryPanelUI.RestoreGameState` убрано «сырое» восстановление `Cursor.lockState/visible` и сохранённые `previousLockMode/previousCursorVisible`. `Close()` теперь: скрывает окно/снимает контролы/восстанавливает `timeScale`, вызывает `GameMenuController.NotifyClosed`, затем `GameMenuController.RestoreCursorIfIdle()` (учитывает Alt/панели/`MeditationScreen`/карту). `OnDestroy` снимает панель со стека. Для EditMode-тестов добавлен `GameMenuController.CursorSetterForTests` (в редакторе `Cursor.lockState` ненадёжен).
- **Тесты:** `HudAltModeTests.InventoryClose_AfterMapOrAlt_RestoresCursorOnlyWhenAltReleased` — сценарий «карта/Alt → инвентарь → закрыть без Alt» даёт `Locked/visible=false` (не `None`), а при зажатом Alt курсор не захватывается до отпускания. Существующий `I`/пауза не изменены.
- **Осталось на Play:** Alt+миникарта → «Инвентарь» → ×/Esc → `Locked`, камера/бой работают; при зажатом Alt — свободный курсор до отпускания.

### 6F-3. C6-03 — Codex-ссылки под верхней модальной панелью
- **Коммит:** `2e93c148`.
- **Файлы:** `Assets/Scripts/UI/GameMenuController.cs`, `Assets/Scripts/Codex/CodexLinkBinder.cs`, `CodexHoverTarget.cs`, `CodexTooltipUI.cs`, `Assets/Tests/EditMode/CodexTests.cs`.
- **Что сделано:** `GameMenuController` публикует `OpenPanels` и `IsTopPanel`. В `CodexLinkBinder` добавлены `IsOnTopInteractiveLayer(target, openPanels, codexOpen, codexRoot)` (активен только верхний элемент стека; при открытом Codex — только его поддерево), `IsGameObjectOnTopLayer` (+ проверка `CanvasGroup.interactable` предков), `HasInteractableCanvasGroup`. `Update` бидера и `CodexHoverTarget` (`Enter/Exit/Click/Update`) проверяют верхний слой; клики/hover подложки под Codex/другой модалкой не срабатывают. `CodexTooltipUI.Show` принимает `owner` и в `Update` скрывается, если слой владельца больше не верхний или курсор недоступен. После закрытия Codex ссылки подложки снова активны.
- **Тесты:** `CodexTests.CodexLinkLayer_TopModalPanel_BlocksUnderlyingBinders` — приоритет верхней панели, возврат подложки после закрытия, защита без записи в стеке, `CanvasGroup.interactable=false`, null-target.
- **Осталось на Play:** hover/клик из «Настроек Дао», «Знамений», туториала, «Скиллов»/«Древа», «Алхимии»; тултип подложки не появляется поверх Codex.

### 6F-4. C6-06 + C6-07 + C6-13 — безопасная зона Алтаря, агрессия пауков, группы
- **Коммит:** `ff88e500`.
- **Файлы:** `MeditationConsequenceService.cs`, `MeditationController.cs`, `MeditationProgressModel.cs`, `MeditationScreenUI.cs`, `MeditationUI.cs`, `CodexDatabaseBuilder.cs`, `TutorialContent.cs`, `SwarmSpiderSpawnPlanner.cs`, `SwarmSpiderSpawner.cs`, `SwarmSpider.cs`, `Assets/Scenes/AutoMap.unity`, тесты `DaoProgressionTests.cs`, `WorldDamageTests.cs`.
- **Безопасная зона:** `ResolveSeverity` при `wasSafe == true` возвращает 0 для `Damage`/`Threat`/`Manual`; `Apply` выставляет `Applied=false`, `Severity=0`, сообщение `SafeZoneMessage`. `MeditationController.Interrupt` в безопасной зоне (не Death) делает мягкий `ExitMeditation`, ставит `LastInterruption` с текстом «Медитация прервана — безопасная зона Алтаря, без штрафа» и вызывает `OnMeditationInterrupted` (тост без дебафа/блока/потери опыта). `RequestManualStop` в safe zone — мягкий выход с тостом «Медитация завершена — безопасная зона Алтаря, без штрафа». Вне зоны прежние стадии/дебаф/тост с цифрами сохранены. Тексты синхронизированы (`ZoneLine`, `MeditationScreenUI`, оверлей, туториал, Codex `station.altar`).
- **Пауки:** `ClampGroupSize` возвращает 0 при `capacity < max(2, groupSizeMin)` (группы только 2–4). `SwarmSpiderSpawnPlanner` получил `SafeZoneRadius=14` и `IsInsideSafeZone`; `TryFindAnchor/TryPlanGroup` принимают опциональный список safe-зон (Алтарь + стартовая позиция) и отклоняют точки группы/якоря внутри. `SwarmSpiderSpawner`: `_initialDelay=10`, `_maxGroups=2`, `_groupIntervalMin=28`, `_groupIntervalMax=30`, `_safeZoneRadius=14`, кэш safe-зон; параметры продублированы в `AutoMap.unity` (GUID/структура не менялись). `SwarmSpider`: `_biteDamage=2`, `_biteCooldown=2.8`, `_contactSquashDelay=1.2`, `_squashMinPlayerSpeed=0.2`, `_decalLifetime=25`; у медитирующего в безопасной зоне Алтаря пауки не подходят вплотную (3 м) и не кусают. Зоны 16–35 м, группы 2–4, лимиты 12/2, despawn 45 м сохранены.
- **Тесты:** `DaoProgressionTests.MeditationConsequences_SafeZone_ProtectsDamageThreatManual_UnsafeStillPenalizes` (сервис + контроллер: урон/угроза/ручная остановка в safe zone без потери/дебафа/блока; вне зоны — «Срыв Ци», дебаф, потеря опыта); `WorldDamageTests`: `ClampGroupSize(4,11,12,2)==0`, `SpiderSpawnPlanner_ExcludesSafeZone_AndDefaultsSoftenIdleStart` (отклонение точек в safe zone, дефолты spawner/spider в диапазонах, декали 20–30 с, idle-оценка потери HP за 120 с ≤ 40, кусает не более 1 раза до раздавливания).
- **Осталось на Play:** 60–120 с бездействия у старта (HP почти не падает, декали исчезают), у Алтаря при укусе/остановке нет «Срыва Ци», группы приходят редко/издали.

### 6F-5. C6-04 + C6-05 — поза лотоса на `BaseMale` и эффект медитации
- **Коммит:** `8a9b756f` (+ посадка коленей в `39098a7b`).
- **Файлы:** `MeditationPoseMath.cs`, `MeditationController.cs`, `Assets/Resources/Cultivation/CultivationVfxConfig.asset`, `Assets/Tests/EditMode/MeditationPoseTests.cs`.
- **Поза:** `ApplyMeditationPose` переписана на детерминированные целевые позиции в локальных осях персонажа + двухзвенная IK (`ClampTwoBoneTarget`/`SolveTwoBoneJoint`): корпус вертикально с лёгким наклоном (hips 4°, spine 3°+дыхание, chest 1°+дыхание, neck/head −2°), таз на `ground + 0.24`, голени/бёдра через IK к целевым стопам перед тазом (`AnkleHeight 0.085`, `AnkleForward 0.17/0.19`, `AnkleCrossX 0` — стопы сведены к центру, носки направлены к противоположному бедру `FootDirection`), полюс колен `(±1, 0.45, 0.10)` (колени разведены шире бёдер), руки через IK к кистям около коленей (`HandHeight 0.30`, `HandOutward 0.26`, `HandForward 0.35`), локти наружу-назад; кисти/пальцы наследуют локальный поворот. На время медитации `Animator.speed` замораживается (восстанавливается в `ExitMeditation`/`OnDisable`). Плавный вход/выход/возврат base-позы сохранены; fallback-имена пальцев ног дополнены `L_ball_joint`/`R_ball_joint` для `BaseMale`.
- **Эффект:** `CultivationVfxConfig.asset` `meditationLoopPrefab` = `{fileID: 0}` (используются локальные `CreateMeditationMotes`). В `MeditationController.StartMeditationVfx` добавлена защита: `IsMeditationVfxPrefabAllowed` отклоняет префабы с `MeshRenderer`/`SkinnedMeshRenderer`/без частиц, `IsMeditationVfxTooLarge` (>3 м по габаритам) — тогда fallback на локальные частицы.
- **Тесты:** +2: `RealBaseMale_LotusPose_SpreadsKnees_CrossesFeet_SeatsOnGround` (инстанс `BaseMale.prefab`: колени разведены по обе стороны таза и шире бёдер, таз 0.22–0.28, стопы/колени не ниже земли и впереди таза, колено согнуто 95–155°, вес 0→1→0, base-поза восстановлена); `MeditationVfxConfig_DoesNotUseGiantGreenArea_AndRejectsMeshPrefabs` (конфиг не ссылается на Green Area/меш, префаб с `MeshRenderer` отклоняется, particle допустим). Существующие `MeditationPoseTests` (5) сохранены.
- **Осталось на Play:** скриншоты позы спереди/сбоку/сзади, дыхание, отсутствие зелёной рамки, возврат стойки/оружия/боя. Если визуально нужна иная геометрия (ширина/высота колен), править константы `MeditationPoseMath` (IK-математика и тест на реальном префабе это поддержат).

## P1 — S3

### 6F-6. C6-08 — полная нормализация критического `Fire Impact` / `Explosion Bomb`
- **Коммит:** `6ddea94e`.
- **Файлы:** `Assets/Scripts/Combat/ImpactEffectNormalizer.cs`, `Assets/Tests/EditMode/CombatFeedbackTests.cs`.
- **Что сделано:** `CriticalDisabled` дополнен `FadeLight`, `Parent`, `ImpactGlowSphere`, `GlowSphere`; `ExplosionBombDisabled` — `GlowSphere`, `FadeLight`, `Parent`. Для `Critical`/`ExplosionBomb` дополнительно отключаются активные `Light` с `intensity > 1.5` или `range > 6`; для `Critical` отключаются PS с `maxParticles > 300`; для `ExplosionBomb` сохранён `ClampParticles` до 120 (поэтому активных тяжёлых PS не остаётся), `Explosion` не затронут. Поля/ссылки пользователя (`criticalEffect = Fire Impact`) и профили Kill/Explosion/MagicImpact сохранены.
- **Тесты:** `CombatFeedbackTests.ImpactNormalizer_...` расширен: у `Fire Impact` после `Apply(Critical)` неактивны `FadeLight`, `Parent`, `ImpactGlowSphere`, нет активных Light >1.5/>6 и PS >300; добавлен блок `Explosion Bomb` (`ExplosionBomb`): `GlowSphere` выключен, нет активных ярких Light/PS >300, масштаб 0.25–0.30, время жизни 2.0–2.5.
- **Осталось на Play:** скриншот крита/взрыва без яркой вспышки.

### 6F-7. C6-09 — кольцо прицела: высокая цель и опора по радиусу
- **Коммит:** `8dba7ca7`.
- **Файлы:** `Assets/Scripts/Combat/MagicAimPreview.cs`, `Assets/Tests/EditMode/MagicAimPolicyTests.cs`.
- **Что сделано:** `MagicAimPreviewPolicy.RingVisibility` получил `impactOnTarget` (по умолчанию false, совместимо): при попадании в живую цель (`IDamageable` в радиусе 0.75 м от impact) кольцо показывается на земле под целью при `|ΔY| ≤ 2.5 м`, иначе порог 0.9 м. `Show` определяет `IsImpactOnTarget` через `OverlapSphereNonAlloc`; `HasGroundSupport` проверяет 12 точек по всему радиусу (`IsGroundSupportComplete` требует все сэмплы, допуск 2 м), `DrawRing` стал `bool` и возвращает false, если под любым из 32 сегментов нет опоры/слишком высокий скачок — тогда кольцо скрывается, без рисования «в воздухе».
- **Тесты:** `MagicAimPolicyTests`: расширен `RingVisibility_...` (Crosshair/Arc с целью на 1.2–1.3 м true, без цели 1.2 м false, 3.5 м над землёй false, `IsGroundSupportComplete` 12/12 vs 11/12); новый `RingGroundSupport_SnapsUnderRaisedTarget_AndRequiresFullRadiusSupport` (физическая плоскость: точка 1.2 м проецируется на землю, кольцо видно; поддержка по радиусу — центр true, край плоскости false).
- **Осталось на Play:** Q по манекену/кабану — кольцо под ногами; в небо/над пропастью кольца нет.

### 6F-8. C6-10 + C6-11 + C6-17 — окно медитации, подсказка книги, Alt-хоткеи
- **Коммиты:** `edfea9e9`, `39098a7b`.
- **Файлы:** `MeditationScreenUI.cs`, `CultivationUIRoot.cs`, `MeditationUI.cs`, `HudPointerMode.cs`, `InventoryPanelUI.cs`, `PlayerController.cs`, `BookRuntimeBootstrap.cs`, `HudVisibilityController.cs`, тесты `UiPauseStackTests.cs`, `HudAltModeTests.cs`.
- **C6-10:** `MeditationScreenUI` теперь модальное окно: `Open()` регистрирует панель в `GameMenuController.OpenPanel`, берёт `PauseCoordinator.Acquire("MeditationScreenUI")` (timeScale=0), курсор свободен; `Close()`/`OnDisable`/`OnDestroy` снимают панель/паузу, возвращают курсор через `RestoreCursorIfIdle`; статический `MeditationScreenUI.AnyOpen`. Кнопка «Медитировать» (`ToggleMeditation`) сначала закрывает окно/снимает паузу, затем вызывает `EnterMeditation`, при отказе показывает тост/причину. `PlayerController` блокирует движение, прыжок, додж, атаку (`AttackInputBlockedForTests`, `HandleMovement`, `TryJump`, `TryDodge`, `TryAttack`) при `MeditationScreenUI.AnyOpen`. `CultivationUIRoot.Update` не обрабатывает `Tab`/`B` при открытом окне медитации. В `MeditationUI` подсказка: «B — прервать · удерживайте Alt, чтобы нажать кнопку…» (кнопка остаётся кликабельной при свободном курсоре/Alt).
- **C6-11:** `BookRuntimeBootstrap.IsWorldInteractBlocked` (internal) кэширует/ищет `MeditationController` (троттлинг 1 с) и блокирует подсказку при `IsMeditating` и `MeditationScreenUI.AnyOpen`; `HudVisibilityController` при скрытом HUD также hides `BookWorldHintUI` и `LootPanelUI`.
- **C6-17:** `HudPointerMode.GameplayHotkeysBlocked` (= `BlocksCombatInput`: Alt/полная карта). `CultivationUIRoot.Update` и `InventoryPanelUI.Update` не обрабатывают `Tab`/`B`/`I` в Alt-режиме; `InventoryPanelUI.CanProcessHotkey(isOpen, pointerBlocks, meditationOpen, cultivationBlocked, anyPanelOpen, isTopSelf)` дополнительно запрещает открытие под модалками и закрытие по `I`, если инвентарь не верхняя панель (обычный `I`/пауза сохранены).
- **Тесты:** `UiPauseStackTests.MeditationScreenUI_IsModalPauseOwner_BlocksPlayerInput_AndReleasesOnClose` (Open: `IsPaused`, владелец, `Time.timeScale=0`, стек Esc `IsTopPanel`, блокировка атаки/прыжка/доджа/движения; `CloseTopPanel` закрывает и снимает всё); `MeditationScreen_StartButton_ClosesModalThenStartsMeditation` (кнопка закрывает окно/снимает паузу и затем запускает медитацию); `HudAltModeTests.InventoryHotkey_IsBlockedInAltAndModals_ButAllowedForTopInventoryAndPause`; `HudAltModeTests.BookWorldInteractBlocked_WhenMeditating_AndReturnsAfterExit`; расширен `PointerMode_StaticFlag_TracksStateAndResets` (`GameplayHotkeysBlocked`); исправлен вызов `Awake` у тестового `GameMenuController` в тесте курсора.
- **Осталось на Play:** HP → окно: `timeScale=0`, WASD/Tab/I не работают; «Медитировать» закрывает и стартует; Esc/× возвращают Locked; в медитации нет `[E] Прочитать`/подсказки Алтаря; Alt блокирует B/Tab/I; кнопка «ПРЕРВАТЬ» при Alt.

### 6F-9. C6-12 + C6-14 + C6-16 — вёрстка «Техник»/медитации, тултип, пустые слоты
- **Коммит:** `a2c79e0a`.
- **Файлы:** `SkillListUI.cs`, `MeditationUI.cs`, `CultivationStateCache.cs`, `InventoryTooltipUI.cs`, `InventoryPanelUI.cs`, тесты `TechniquePersistenceTests.cs`, `CodexIntegrationTests.cs`, `DaoProgressionTests.cs`.
- **C6-12:** `SkillListUI.rowHeight` 96 → 124; левая колонка (имя/школа/описание) растягивается с отступом `DescriptionRightInset = 344+12+8 = 364`, описание с `overflowMode=Ellipsis`, `maxVisibleLines=3`, переносами; правая колонка 344 px: статус (сверху), эффект/требования (2 строки), кнопки слотов 4–5 в ряд 160×26, ниже «Изучить» 84×26 и «Снять» 84×26; подписи занятых слотов сокращены до «(занято)», длинное предупреждение `foreignDao` сокращено до «… (сменить — у Алтаря, E)». `MeditationUI`: вертикальные позиции разнесены (Experience 172, XpBar 138, Dao 98, DaoBar 66, Comprehension 26, Rates −12, Session −48, PointsHint −84, NextStep −136), контраст comprehension/rate/session повышен до `TextMain`/светлого; `MeditationUiModel`/строки не менялись.
- **C6-14:** принят честный вариант из брифа — `InventoryTooltipUI.FormatName` возвращает обычное имя без `<link>`-разметки; добавлены `CodexHint = "? — статья"` и `FormatPriceLine` (цена + «? — статья»), футер инвентаря подсказывает «? — открыть статью»; кнопка «?» рядом с закрытием уже открывает статью `item.<id>` через `CodexPanelUI.Open`.
- **C6-16:** `CultivationStateCache.Capture` при `bridge != null` всегда ставит `hasTechniqueSlots = true` (даже если все слоты пусты после снятия техник); старые сейвы без поля (`false`) мигрируют как раньше — стартовая техника автоназначается.
- **Тесты:** `TechniquePersistenceTests.Capture_WithBridge_FlagsExplicitSlots_AndUnassignAllPersistsWithoutAutoAssign` (переписан осмысленно: пустой мост → флаг true; назначил→снял→Capture→Restore → слоты пусты, `RegisteredCount=0`, автоназначения нет; старый сейв false → автоназначение true); `CodexIntegrationTests.InventoryTooltipText...` обновлён (имя без `<link`/`codex:`, есть «?»/«статья»); `DaoProgressionTests.SkillListLayout_ReservesRightColumn_AndMeditationOverlayHasVerticalGaps` (rowHeight 112–124, ширина описания/зазор правой колонки, зазоры между строками/шкалами оверлея ≥6 px, контраст строк).
- **Осталось на Play:** скриншоты «Настройки Дао» → «Техники» (16:9/4:3/гость 1220×800), оверлея медитации, тултипа инвентаря; кнопка «?» и drag&drop.

## P2 — S4

### 6F-10. C6-15 — панель лута под модалками + кэш `LootViewArea`
- **Коммит:** `6504877e`.
- **Файлы:** `LootInteractionRules.cs`, `LootPointerController.cs`, `LootKeyboardController.cs`, `LootViewArea.cs`, `HudVisibilityController.cs`, тесты `LootViewAreaTests.cs`, `LootOwnershipTests.cs`, `HudVisibilityTests.cs`.
- **Что сделано:** `LootInteractionRules.IsPanelBlockedByModal(...)` (чистое правило) и `IsModalActiveNow()` (HUD hidden / PauseCoordinator / MeditationScreen / GameMenuController panel/pause). `LootPointerController.Update` и `LootKeyboardController.Update` в самом начале скрывают панель/выделение при активной модалке, не полагаясь на `Time.deltaTime` (работает при `timeScale=0`). `HudVisibilityController` при `hidden` вызывает `lootPanel.Hide()` (и `bookWorldHint.Hide()`). В Alt без меню модалки нет — панель работает как раньше. `LootViewArea` кэширует контейнеры и пересобирает их через `FindObjectsByType` не чаще раза в 0.35 с (`RefreshInterval=0.35`), внутри интервала только дешёвая чистка видимых; добавлены `ForceRefresh()`, `CacheRebuildCount` (internal, для тестов), интервал 0.2–0.5 с.
- **Тесты:** `LootViewAreaTests.Refresh_ThrottlesContainerSearch_AndForceRefreshRebuilds` (повторный Refresh в интервале не увеличивает счётчик пересборок; `ForceRefresh` пересобирает; интервал 0.2–0.5); `LootOwnershipTests.LootPanel_IsHiddenByModals_ButNotInAltWithoutMenu` (правило для всех случаев) и `Pointer_HidesPanel_UnderModalPause_WithoutWaitingForDeltaTime`; `HudVisibilityTests.Controller_HidesLootPanel_WhenHudHiddenByMenu` (реальная панель скрывается при скрытии HUD).
- **Осталось на Play:** Alt-наведение/повторное открытие/«Забрать»; при открытии любого меню панель лута исчезает.

## Как проверено
- `dotnet build` всех 4 проектов (`DarkCrossroad.ThirdParty.csproj`, `DarkCrossroad.World.csproj`, `DarkCrossroad.Runtime.csproj`, `DarkCrossroad.EditModeTests.csproj`) с `-p:BuildProjectReferences=false` — **0 ошибок**; в `Runtime` единственное старое предупреждение `CS0414` (`PlayerController.comboQueued`), новых предупреждений нет.
- Новых production-файлов не создавалось; новые `.meta`/`.csproj` не требовались. Правки YAML минимальны: `CultivationVfxConfig.asset` (1 ссылка → `{fileID: 0}`), `AutoMap.unity` (только параметры `SwarmSpiderSpawner` + `_safeZoneRadius`), GUID/структура сохранены.
- Чужие файлы (`LiberationSans SDF - Fallback.asset`, `Assets/Scripts/World/POI/TestEffects*`, `POI/Editor*`) не трогались и не коммитились. Книги/outline не откатывались; в `BookRuntimeBootstrap` точечно добавлены только проверка `MeditationController.IsMeditating`/`MeditationScreenUI.AnyOpen` и троттлинг поиска.
- Ожидается **591 EditMode-тест** (573 прежних + 18 новых методов: WeaponGripTests +2, HudAltModeTests +3, CodexTests +1, DaoProgressionTests +2, WorldDamageTests +1, MeditationPoseTests +2, MagicAimPolicyTests +1, UiPauseStackTests +2, LootViewAreaTests +1, LootOwnershipTests +2, HudVisibilityTests +1; существующие тесты расширены/обновлены осмысленно без удаления проверок).

## Риски и что осталось на Play-проверку оркестратора
- **Визуал (требует скриншотов):** поза лотоса на реальном `BaseMale` (спереди/сбоку/сзади), дыхание, возврат стойки/оружия/боя; отсутствие зелёной рамки/эффект не перекрывает «ПРЕРВАТЬ»; хват меча (рукоять в кулаке, лезвие по линии удара, хитбокс) и при необходимости подстройка `Sword.asset.gripLocalEulerAngles`; вёрстка `SkillListUI`/`MeditationUI`; критический `Fire Impact`/`Explosion Bomb` без яркой вспышки; кольцо прицела по манекену/кабану и отсутствие кольца в небе/у обрыва.
- **Тест на реальном `BaseMale.prefab`** (`MeditationPoseTests.RealBaseMale_...`) зависит от импорта FBX в Unity; если в текущем проекте имя/иерархия костей или ориентация префаба отличатся от ожидаемой (мы сверили `BaseMale.fbx.meta` и эталонный prefab), тест нужно будет скорректировать по фактическим костям, не ослабляя проверки (колени разведены, стопы не ниже земли/впереди таза, вес/восстановление).
- **Поза:** из-за пропорций `BaseMale` (бедро ~0.51 м, бёдра ±0.168 м) геометрически достижимые колени при скрещённых к центру стопах получились ~±0.29 м (шире бёдер, y ~0.12, z ~0.47) при тазе 0.24 м; стопы сведены к центру, носки направлены к противоположному бедру. Если на Play поза будет читаться недостаточно «лотосом», крутить `MeditationPoseMath` константы (`LotusSeatHeight`, `AnkleCrossX`, `AnkleTargetOffset`, `KneePole`, `Hand*`).
- **Плейтест-чеклист Критика (§6)** остаётся за оркестратором: инвентарь с карты/Alt курсор; Codex поверх «Настроек Дао»/«Знамений»/туториала/«Скиллов»/«Древа»/«Алхимии»; окно медитации (пауза/ввод/кнопка/Alt); подсказка книги; пауки 60–120 с у старта/Алтаря; Alt-хоткеи; лут под меню; сохранение явно снятых слотов после перезапуска.
- **Возможные слепые зоны:** `MeditationScreenUI`/`LootPanelUI`/`SkillListUI` проверены логически и частично через EditMode-объекты; фактическая вёрстка TMP (переносы, пересечения в 1220×800/16:9/4:3) — только скриншоты Play. `BookRuntimeBootstrap.IsWorldInteractBlocked` проверен тестом с рефлексией `IsMeditating`; живой сценарий книги у Алтаря — Play.

## Коммиты этапа
- `3f1c62ec` — fix(combat): переводить мировые направления кисти в локальное пространство при хвате меча (6F-1)
- `72023a83` — fix(ui): возвращать захват курсора после закрытия инвентаря с карты или Alt (6F-2)
- `2e93c148` — fix(codex): изолировать ссылки подложки под верхней модальной панелью (6F-3)
- `ff88e500` — fix(meditation): безопасная зона без штрафа и мягкий спавн пауков у старта (6F-4)
- `8a9b756f` — fix(meditation): детерминированная лотос-поза через IK и локальный эффект без Green Area (6F-5)
- `6ddea94e` — fix(combat): полностью нормализовать критический Fire Impact и Explosion Bomb (6F-6)
- `8dba7ca7` — fix(aim): показывать кольцо под целью на земле и проверять опору по всему радиусу (6F-7)
- `edfea9e9` — fix(ui): сделать окно медитации модальным, скрыть подсказку книги и заблокировать Alt-хоткеи (6F-8)
- `a2c79e0a` — fix(ui): вёрстка строк техник и окна медитации, честный тултип и явные пустые слоты (6F-9)
- `6504877e` — fix(loot): скрывать панель лута под модалками и кэшировать область обзора (6F-10)
- `39098a7b` — fix(ui): уточнить троттлинг проверки медитации и посадку коленей лотоса (финальные правки 6F-5/6F-8)
- docs-коммит отчёта/STATE — отдельный `docs(improvement)`.
