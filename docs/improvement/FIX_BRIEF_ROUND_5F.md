# Бриф Исправителя — Раунд 5F (финальный): устранение находок Критика C6-01..C6-17 и недочётов Playtest

Основано на `docs/improvement/CRITIC_ROUND_6.md` (C6-01..C6-17, план P0/P1/P2) и `docs/improvement/PLAYTEST_ROUND_5.md` (п. 1–7). Этапы 5A–5E завершены; Unity EditMode — **573/573 passed**, `dotnet build` 4 проектов 0 ошибок. Цель 5F — закрыть все S2 (P0), важные S3 (P1) и S4 (P2), затем оркестратор повторит EditMode + ручной Play Mode-чеклист и запустит финальное ревью Критика (Round 7).

## Важное про репозиторий и правила
- Чужие незакоммиченные файлы (`Assets/TextMesh Pro/.../LiberationSans SDF - Fallback.asset`, `Assets/Scripts/World/POI/TestEffects.cs`/`Editor/`) не трогай и не коммить; параллельный процесс (книги/outline) мог оставить коммиты — сохраняй его правки (`OwnsOutline`, `BookRuntimeBootstrap`/`BookWorldHintUI`, книги), не перетирай; в `BookRuntimeBootstrap` можно точечно добавить проверку `MeditationController.IsMeditating` (C6-11), не откатывая книги.
- Никаких GUI/desktop/Unity MCP — проверка через `dotnet build` 4 проектов (ThirdParty, World, Runtime, EditModeTests; 0 ошибок; старое `CS0414` в Runtime допустимо). Unity-импорт/EditMode/Play Mode делает оркестратор после этапа.
- Сохраняй 573 EditMode-теста зелёными логически; затронутые обновляй осмысленно (не удалять проверки), добавляй новые. Новые `.cs` — в `<Compile Include>` `.csproj` и с `.meta` (guid 32 hex). Правки `.asset`/`.prefab`/`.unity` YAML — минимальные, аккуратные, GUID сохраняй.
- Не откатывай 5A–5E и правки пользователя (криты, `Red/Blue/Fire Impact`, `Player.prefab`). Не коммить чужие файлы. Коммиты атомарные, conventional commits на русском, без push.
- В конце `docs/improvement/FIXER_ROUND_5F_REPORT.md` (по C6-01..C6-17: статус, файлы, коммиты, как проверено, что осталось на Play-проверку) + обновить `STATE.md`, закоммить docs.

---

## P0 — S2 (обязательно)

### 6F-1. C6-01 — хват меча: world→local ориентация кисти
- `WeaponManager.CreateSword` сейчас передаёт **мировые** направления `ResolveHandBladeDirection/ResolveHandGuardDirection` в `WeaponGripMath.ComputeModelPose`, а результат ставит в `localRotation` ребёнка `rightHand`; на реальном Humanoid-риге меч повёрнут на rotation кисти.
- Исправь: переводи мировые направления в локальное пространство `rightHand` (`rightHand.InverseTransformDirection(...)`) до `ComputeModelPose` **или** вычисляй целевую мировую ориентацию и ставь `weaponModelInstance.transform.rotation = targetWorldRotation` (тогда позицию/локальный поворот считать согласованно; проверь, что рукоять остаётся в ладони). Перекалибруй `Sword.asset` (`gripLocalEulerAngles`/`gripPointLocal`/`bladeAxis`) при необходимости по логике/Play-скриншоту; хитбокс `BladeHitbox` должен совпадать с лезвием.
- Тест `WeaponGripTests`: добавить случай с **нетривиальным поворотом кисти** и вложенным родителем (например, `hand.localRotation = Quaternion.Euler(35,70,-25)`, родитель тоже повёрнут), проверить мировую ось лезвия по направлению `MiddleProximal - RightHand` (или эквивалент), а не по `hand.forward` при identity; проверить кулаки/смену оружия.
- Приёмка: тест с повёрнутой кистью зелёный; Play — рукоять в кулаке, лезвие по линии удара/предплечья, хитбокс по лезвию; кулаки/смена оружия не ломаются.

### 6F-2. C6-02 — курсор после инвентаря, открытого с карты/Alt
- `InventoryPanelUI.RestoreGameState` безусловно возвращает `previousLockMode` (`None`), сохранённый при открытии из карты/Alt, и после `NotifyClosed` курсор остаётся свободным, ломая камеру/бой.
- Убери «сырое» восстановление курсора из `RestoreGameState`; после `NotifyClosed`/закрытия окна вызывай `GameMenuController.Instance?.RestoreCursorIfIdle()` (учитывает Alt/панели/MeditationScreen/карту) или проверяй `HudPointerMode`/`CursorRestoreBlockedByAlt`; при зажатом Alt курсор остаётся свободным до отпускания. `Time.timeScale` при желании переведи на `PauseCoordinator` аккуратно (не ломая инвентарь из паузы/`I`).
- Тест (EditMode/`HudAltModeTests`/новый UI-тест): открыть карту/Alt → инвентарь → закрыть без Alt → курсор `Locked/visible=false`; с зажатым Alt → `None/visible=true`; обычный `I`/пауза не регрессируют.
- Приёмка: Play — Alt+миникарта → «Инвентарь» → закрыть ×/Esc → `Locked`, камера/бой работают; при зажатом Alt — свободный курсор до отпускания.

### 6F-3. C6-03 — Codex-ссылки под верхней модальной панелью
- `CodexLinkBinder.Update`/`CodexHoverTarget` срабатывают под открытой верхней панелью (Codex/другой модалкой): подложка показывает тултип поверх Codex (`CodexTooltipUI sortingOrder 650 > CodexPanelUI 600`) и перехватывает клики.
- Исправь: в `CodexLinkBinder` и `CodexHoverTarget` проверяй, что целевой текст/панель — на верхнем интерактивном слое (например, `EventSystem.RaycastAll`/верхний GraphicRaycaster, `CanvasGroup.interactable`, либо при открытии модальной панели отключать/блокировать binders у панелей ниже верхней и включать обратно при закрытии; проверяй `GameMenuController` верхнюю панель/`CodexPanelUI.IsOpen`). `CodexTooltipUI` не должен рисоваться поверх `CodexPanelUI`/верхней панели (сортировка/скрытие при смене слоя). Тексты подложки не должны кликаться/ховаться, пока сверху Codex/другая модалка.
- Тест (EditMode): чистая логика «какой binder активен»/приоритет верхнего слоя; Play-проверка из «Настроек Дао», «Знамений», туториала, «Скиллов»/«Древа», «Алхимии».
- Приёмка: Play — под открытым Codex наведение/клик по видимой панели Codex работает, ссылки подложки не дают тултип/клик; после закрытия Codex ссылки подложки снова работают.

### 6F-4. C6-06 + C6-07 + C6-13 — безопасная зона Алтаря, агрессия пауков, группы
- **Безопасная зона:** `MeditationConsequenceService.ResolveSeverity` учитывает `wasSafe` только для `Manual`. Сделай: в безопасной зоне Алтаря (`wasSafe == true`) прерывания `Damage`/`Threat`/`Manual` **не дают** потери опыта/дебафа/блока (severity 0, `Applied=false`); в `MeditationController` при `IsInSafeZone` и прерывании по урону/угрозе — мягкий выход с понятным тостом «Медитация прервана — безопасная зона Алтаря, без штрафа» (или без штрафа, но факт прерывания показать); вне зоны — прежний штраф и тост с цифрами. Синхронизируй тексты `MeditationProgressModel`/`MeditationScreenUI`/туториал/Codex `station.altar`.
- **Пауки у старта/Алтаря:** `SwarmSpiderSpawnPlanner`/`SwarmSpiderSpawner` не спавнят точки в радиусе безопасной зоны Алтаря/стартовой площадки (~12–15 м) и/или рядом с игроком при бездействии; смягчи параметры (в `AutoMap.unity` и дефолтах): `_initialDelay` 8–12 с, `_maxGroups` 2–3, `_groupIntervalMin/Max` 18–30 с, `_biteDamage` 2–3, `_biteCooldown` 2.5–3 с, `_contactSquashDelay`/`_squashMinPlayerSpeed` — чтобы бездействующий игрок у старта не терял HP постоянным потоком; `SwarmSpider._decalLifetime` = 20–30 с (декали исчезают). Сохрани зоны 16–35 м, группы 2–4, лимиты, despawn 45 м, скрытость от камеры.
- **C6-13:** `SwarmSpiderSpawnPlanner.ClampGroupSize` при `capacity < max(2, groupSizeMin)` должен возвращать 0 (ждать освобождения слотов), а не 1; группы только 2–4.
- Тесты: `MeditationConsequenceService.Apply(Damage, session, wasSafe:true)` → нет потери/дебафа, `wasSafe:false` → применяется; планировщик отклоняет точки у старта/Алтаря, не создаёт группу из 1 при capacity=1, лимиты/интервалы; idle-симуляция/проверка дефолтов (HP не падает от постоянного потока).
- Приёмка: Play — 60–120 с бездействия у старта: HP не падает (или незначительно), декали исчезают; у Алтаря при укусе/остановке нет «Срыва Ци»; вне зоны штраф и тост сохраняются; группы приходят редко/издали, не из Алтаря/кадра.

### 6F-5. C6-04 + C6-05 — поза лотоса на реальном `BaseMale` и эффект медитации
- **Поза:** текущая поза на реальном риге не читается как лотос (сидит на коленях/под себя, колени не разведены/не скрещены — см. `PLAYTEST_ROUND_5.md` п. 1). Перепиши `MeditationPoseMath`/`MeditationController.ApplyMeditationPose` на детерминированную лотос-позу: лучше через **two-bone IK/целевые позиции в локальном пространстве корня игрока** (или явные локальные кватернионы для костей `BaseMale`):
  - таз на земле (`ground + 0.22–0.28`), корпус вертикально, лёгкий наклон вперёд;
  - колени разведены в стороны-вперёд (L-колено ~`(-0.35..-0.45, 0.10..0.18, +0.18..0.30)`, R-колено зеркально `(+0.35..+0.45, ...)` относительно локального forward/right персонажа), стопы у противоположных бёдер/голеней (скрещены перед тазом, не под тазом), стопы/голени не ниже земли;
  - руки на коленях/мудра (кисти около коленей, локти чуть согнуты/в стороны), спина/голова ровно;
  - дыхание `sin` 0.18 Гц ±1–2°, плавный вход/выход, base-поза не накапливается; на время медитации игнорируй/останавливай запись Animator (если Animator перезаписывает кости — `animator.speed=0`/отключение записи с восстановлением после выхода, проверив, что движение/бой/каст после выхода работают); оружие скрыто/возвращено.
  - Проверь математику на реальном скелете: добавь EditMode-тест на реальном префабе/костях `BaseMale` (или эталонных локальных осях), проверяющий, что в позе колени разведены по обе стороны от таза (L/R X-координаты относительно локального right), стопы не ниже земли и не под тазом, вес 0→1→0, оружие скрыто. Если тест на реальном префабе невозможен — добавь публичный/`internal` метод расчёта позы и проверь на заранее снятых локальных осях `BaseMale` (можно задокументировать оси в коде/тесте).
- **C6-05 эффект:** `CultivationVfxConfig.asset` `meditationLoopPrefab` сейчас `Green Area.prefab` (3 MeshRenderer, scale 3.1391 → гигантская зелёная рамка). Замени на `{fileID: 0}` (тогда используется `CultivationVfxFactory.CreateMeditationMotes`) или лёгкий локальный particle-префаб; в `MeditationController.StartMeditationVfx` добавь защиту: если префаб содержит MeshRenderer/габарит > ~2–3 м — не использовать или нормализовать/отключать; тест: конфиг не указывает на `Green Area`/не создаёт гигантский MeshRenderer. Проверь, что эффект не перекрывает кнопку «ПРЕРВАТЬ»/UI.
- Приёмка: Play — персонаж сидит в читаемом лотосе (скриншоты спереди/сбоку/сзади), дышит, оружие скрыто, нет зелёной рамки, выход возвращает стойку/оружие/бой.

---

## P1 — S3

### 6F-6. C6-08 — полная нормализация критического `Fire Impact`/`Explosion Bomb`
- `ImpactEffectNormalizer.CriticalDisabled` отключает не всё: остаются `FadeLight` (Light intensity 5, range 15), `Parent` (PS max 1000), `ImpactGlowSphere`; у `Explosion Bomb` — `GlowSphere`. Дополни: отключай `FadeLight`, `Parent`, `ImpactGlowSphere`, все `Light` с intensity > ~1.5/range > ~6 (или ослабляй intensity ≤1/range ≤6), тяжёлые PS (`maxParticles` > ~300) для профиля `Critical`/`ExplosionBomb`; сохраняй поля/ссылки пользователя (`criticalEffect = Fire Impact`). Тест: после `Apply(Critical)` в инстансе нет активных Light с intensity >1.5/range >6 и тяжёлых PS; аналогично ExplosionBomb; обнови `CombatFeedbackTests`.

### 6F-7. C6-09 — кольцо прицела: высокая цель и опора по радиусу
- `MagicAimPreview.Show` для `Crosshair` скрывает кольцо при цели выше 0.9 м (манекен/враг ~1.0–1.4 м), а `GroundArea`/`DrawRing` проверяют опору только в 4 точках/рисуют сегменты в воздух. Исправь: если `impact` попал в `IDamageable`/цель на земле — определяй опору по земле под целью (`TrySnapToGround` под точкой/нижней точкой коллайдера) и показывай кольцо на земле под ногами цели, а не скрывай из-за `heightDelta`; для `GroundArea` проверяй опору по всему радиусу (8–16 сэмплов/сегментов) — при отсутствии опоры сегмент/кольцо скрывать; в небе/над пропастью кольца нет. Обнови `MagicAimPreviewPolicy`/тесты (`RingVisibility` + случай «цель на 1.2 м над землёй»)/`MagicAimPolicyTests`.
- Приёмка: Play — Q по манекену/кабану: кольцо под ногами; в небо: кольца нет, путь/крестик есть; на землю: кольцо на земле.

### 6F-8. C6-10 + C6-11 + C6-17 — окно медитации (пауза/ввод/кнопка), подсказка книги, Alt-хоткеи
- **`MeditationScreenUI`:** при `Open()` ставь паузу через `PauseCoordinator.Acquire("MeditationScreenUI")` и регистрируй панель в `GameMenuController.OpenPanel(gameObject)` (или эквивалент), при `Close()`/`OnDestroy` освобождай/`NotifyClosed`; блокируй движение/прыжок/додж/атаку и `Tab`/`I`/`B`-конфликты, пока окно открыто (добавь в `PlayerController`/`CultivationUIRoot.IsInputBlocked`/`InventoryPanelUI` проверку; либо `PauseCoordinator.IsPauseActive` + открытая панель). Кнопка «Медитировать» в окне должна **закрыть окно** (освободить паузу/курсор) и только потом запустить медитацию; если `EnterMeditation` отказал — показать причину/тост. `MeditationUIRoot`/`CultivationUIRoot.Update`: `Tab` не открывает `CultivationPanel`, если `MeditationScreenUI.IsOpen`/`IsInputBlocked`; `B` при открытом окне не запускает медитацию поверх.
- **Кнопка «ПРЕРВАТЬ» в `MeditationUI`:** при старте медитации по `B` курсор Locked → кнопка недоступна. Либо освобождай курсор/разрешай клик по кнопке через Alt/свободный курсор, либо явно показывай хоткей `B — прервать` как основной способ и не рисуй недоступную кнопку-обманку (лучше: оставить кнопку, работающую при свободном курсоре/Alt, и подпись «B — прервать»). Проверь, что `Alt` в медитации не ломает оверлей.
- **C6-11 подсказка книги/взаимодействий:** в `BookRuntimeBootstrap.IsWorldInteractBlocked` добавь проверку `MeditationController.IsMeditating` (найти/кэшировать) и/или скрывай `BookWorldHintUI` через `HudVisibilityController` при медитации/меню; аналогично проверь подсказку `[E]` у Алтаря/печи/лута — контекстные подсказки не должны висеть поверх `MeditationUI`/модалок.
- **C6-17 Alt-хоткеи:** в `CultivationUIRoot.Update` не обрабатывать `Tab`/`B` при `HudPointerMode.BlocksCombatInput`/`IsActive`; в `InventoryPanelUI.Update` не открывать/закрывать инвентарь по `I` в Alt-режиме/при модальных панелях (когда Alt зажат, мышь — для кликов; `I` вне Alt работает). Добавь тест на блокировку.
- Тесты: `MeditationScreenUI` open/close pausa/владелец/блокировка ввода (EditMode с `PauseCoordinator`), `HudPointerMode` блокирует B/Tab/I (чистая проверка/рефлексия), `BookRuntimeBootstrap.IsWorldInteractBlocked` при `IsMeditating` (если тестируемо).
- Приёмка: Play — HP → окно: `timeScale=0`, WASD/Tab/I не работают; «Медитировать» закрывает окно и запускает медитацию; Esc/× закрывают, курсор возвращается; в медитации нет подсказки книги/Алтаря поверх оверлея; Alt блокирует B/Tab/I.

### 6F-9. C6-12 + C6-14 + C6-16 — вёрстка «Техник»/медитации, тултип инвентаря, пустые слоты
- **C6-12:** `SkillListUI` rowHeight 96 → 112–124 (или адаптивно), description с `overflowMode=Ellipsis`/maxVisibleLines 2–3 и шириной с учётом правой колонки, кнопки «Изучить»/«В слот 4/5»/«Снять» — в отдельную правую колонку/на 2 строки, длинное предупреждение `foreignDao` сократить/в тултип/статус; проверь гостевой режим «Настройки Дао» (1220×800, контент 1172×660) и обычный 16:9/4:3 — текст не наезжает на кнопки и соседние строки. В `MeditationUI` разнеси по вертикали `daoLabel`/`daoBar`, `rateLabel`/`sessionLabel`/`pointsHintLabel`, чуть повысь контраст (Playtest п. 7); не ломай `MeditationUiModel` строки/тесты. Добавь Play-скриншот/при необходимости тест на пересечение rect'ов (по возможности).
- **C6-14:** `InventoryTooltipUI.FormatName` оформляет имя как ссылку `<link="codex:...">`, но hover/клик не работает. Сделай честно: либо привяжи `CodexLinkBinder`/`CodexHoverTarget` к `nameText` и обеспечь hover/клик (панель/тултип не должна исчезать при наведении; в Editor/Play проверить), либо убери link-стиль и оставь кнопку «?» с явной подсказкой «? — открыть статью». Предпочтительно — рабочий hover/клик через binder/кнопку; тест: наведение/клик открывает Codex/тултип, drag&drop/инвентарь не ломаются.
- **C6-16:** `CultivationStateCache.Capture`: при `bridge != null` всегда сохраняй `hasTechniqueSlots = true`, чтобы явно снятые все техники не перезаписывались автоназначением после загрузки; старые сейвы без поля — миграция как раньше. Тест: снять все техники → Capture → Restore → слоты пусты, автоназначения нет; существующие тесты слотов/сейвов зелёные.
- Приёмка: build; тесты; Play — строки «Техник» без наложений, тултип инвентаря честный/рабочий, снятые слоты переживают перезапуск.

---

## P2 — S4-полировка

### 6F-10. C6-15 — панель лута под модалками + кэш `LootViewArea`
- При любом модальном меню/медитации/паузе скрывай `LootPanelUI` (`Hide()`/`LootPointerController.HideCurrent()`); в Alt без меню панель работает как раньше. Например, в `HudVisibilityController` при `hidden` вызывать `lootPanel.Hide()`, либо в `LootPointerController.Update` проверять `HudVisibilityController.CurrentHudHidden`/`PauseCoordinator.IsPaused` и скрывать (учесть `Time.timeScale=0` — не полагаться на `Time.deltaTime`).
- `LootViewArea.Refresh`/`LootKeyboardController` не должны делать `FindObjectsByType<WorldLootContainer>` + сортировку **каждый кадр**: замени на кэш/регистрацию контейнеров (`WorldLootService`/`WorldLootContainer.OnEnable/OnDisable`) или обновление по таймеру ~0.2–0.5 с/по изменению; сохрани корректность `Visible`, тесты `LootViewAreaTests`/`LootOwnershipTests` зелёные. Тест: при скрытом HUD/открытом меню панель лута скрыта; Alt без меню — видна; `LootViewArea` не вызывает `FindObjectsByType` каждый кадр (по коду/счётчику).
- Приёмка: build; тесты; Play — Alt-наведение/повторное открытие/«Забрать» работают; при открытии любого меню панель лута исчезает.

---

## Порядок работы
1. Прочитай `CRITIC_ROUND_6.md` (§3.1–3.2, план §4), `PLAYTEST_ROUND_5.md`, `FIXER_ROUND_5A..5E_REPORT.md`/`STATE.md`.
2. Выполняй 6F-1 → 6F-10; после каждой задачи `dotnet build` 4 проектов + атомарный коммит (`fix(...)`/`feat(...)`/`test(...)`), без push.
3. Тесты обновляй осмысленно, добавляй регрессионные из отчёта Критика; новые `.cs` — в `.csproj` и с `.meta`. В конце `FIXER_ROUND_5F_REPORT.md` + `STATE.md`, коммит docs. Верни краткое резюме: статусы 6F-1..6F-10, коммиты, сборка, риски/что проверить в Play.
