# Исправитель — Раунд 5D: отчёт (прогрессия Дао, медитация, поза лотоса, семена, тексты)

Дата: 19.12.2026. Объём: только этап 5D (`FIX_BRIEF_ROUND_5D.md`, задачи 5D-1..5D-4). 5E (Codex) не начинался.
Чужие файлы (`Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Fallback.asset`, неотслеживаемые `Assets/Scripts/World/POI/TestEffects.cs`/`Editor*`) не трогались и не коммитились.

## Статусы задач

### 5D-1. Понятная прогрессия Дао и скиллов — Done
- **Стартовые техники и очки:**
  - `Technique_sword_1.asset` / `Technique_fist_1.asset`: явно добавлены `unlockCost: 0`, `prerequisiteIds: []`, `starter: 1` — первые узлы Меча и Кулака бесплатны и изучаются с 0 очков.
  - `CultivationConfig.cs` + `CultivationConfig.asset`: добавлено `startingDaoPoints` (10 в ассете, 10 в runtime-default); свойство `StartingDaoPoints`.
  - `CultivationBootstrap.cs`: `ShouldGrantStartingDaoPoints(hasSavedState, startingDaoPoints)` и `GrantStartingDaoPoints()` — очки выдаются активному пути только новому игроку (без сохранения), до `TryRestore`; старые сейвы v2–v5 не получают добавку и восстанавливаются как раньше. `AutoRegisterStarterTechnique()` доназначает бесплатный стартовый узел через `TryUnlockTechnique`, чтобы автопостановка в слот 4 работала и на старом сейве без изученной `sword_1`.
- **`CultivationAbilityBridge`:** `AssignTechnique` запрещает неизученную технику (`dao.HasLearnedTechnique`) с сообщением «Сначала изучите технику: …»; `RestoreAssignments` восстанавливает старые слоты через `AssignTechniqueInternal(..., allowUnlearned: true)`, чтобы старые сейвы не теряли назначения.
- **`AbilitySystem.ValidateCultivation`:** убрано жёсткое требование `ActiveDao == requiredDao`; техника требует открытый путь (`IsDaoUnlocked`) + уровень Дао/реалм/Ци/оружие. Активный Дао остался для медитации/аур/бонусов.
- **`DaoSystem`:** `IsTechniqueAvailable` проверяет `IsDaoUnlocked`; `GetAvailableTechniques()` возвращает техники всех открытых путей (обе стартовые школы видны сразу), плюс изученные свитками.
- **`SkillListUI`:**
  - кнопка **«Изучить»** для доступных по требованиям/очкам техник (через `GetUnlockBlockReason`/`TryUnlockTechnique`), после изучения список перестраивается;
  - кнопки «В слот 4/5» и «Снять» активны только для изученных техник; попытка назначить неизученную даёт подсказку «Сначала изучите технику…»;
  - статусы: «Изучено» (зелёный), «Доступно — N очк./бесплатно» (золото), причина блокировки (красный);
  - 51 `Technique_Tree_*` скрыты в кнопке «Эксперимент (N): показать/скрыть», счётчик показывает реальные техники и скрытые экспериментальные;
  - подсказка про другую школу больше не пугает «не сработает»: поясняет, что активный Дао копит очки медитации, техника работает без смены Дао.
- **`DaoTreeUI`:**
  - реальные техники (ранги 1–3) по умолчанию; `Tree_*` — по кнопке «Эффекты (N): показать/скрыть»;
  - заголовок с «свободно очков: N · Медитация (B) даёт +2 очка/с активному пути, у Алтаря ×2»;
  - для закрытого пути — явная подсказка «Путь закрыт. Открыть: Семя Дао Огня/Тела/Грома (Лавка Знамений, 60 камней; использовать в инвентаре)»;
  - кнопка «Сделать активным» (у Алтаря / `canSwitchAnywhere`; иначе подсказка «Смена активного Дао — у Алтаря (E)»); «Стартовая · бесплатно» для цены 0.
- **`DaoProgressionModel.cs`** (новый, чистый): `IsExperimentalTechnique`, `DescribeTechnique` (статус/тон/CanLearn/цена), `GetSeedUnlockHint`, `DescribeTreeHeader`, `DescribeActiveDaoHint`.
- **Семена и лавка:**
  - `Seed_Fire/Body/Thunder.asset`: имена «Семя Дао Огня/Тела/Грома», описания «Открывает Путь … Используйте в инвентаре, чтобы открыть путь навсегда».
  - цена семян снижена **120 → 60** в `RetentionConfig.cs` (CreateDefault) и `RetentionConfig.asset`; лимит `OncePerSave` сохранён.
  - `RetentionPanelModel`: `SeedUsageHint` («Открывает новый путь Дао навсегда; после покупки используйте в инвентаре»), `SeedPurchaseMessage`, `Hint` в строке товара, `SetPurchaseResult(..., successMessage)`.
  - `RetentionPanelUI`: подсказка в строке seed-товара, после покупки семени — сообщение «Покупка совершена · Семя в инвентаре — используйте его, чтобы открыть путь Дао».
- **Тексты:** `CultivationUI.cs:585` — нормальная подсказка про семя/лавку/инвентарь, карточка пути показывает «свободно N», убраны developer-сообщения «Промт B» из `TechniqueListUI`/`CultivationCastController` (пользовательские строки) и tooltip `DaoSystem`.
- **Тесты:** обновлены `SkillSystemTests` (изучение перед назначением + 4 новых: запрет неизученной, бесплатные стартовые узлы/стартовые очки, закрытый путь/обе школы, активация Fist без активного Дао), `TechniquePersistenceTests`, `RetentionAssetTests` (цены 60 + локализация семян), `RetentionTests` (цена 60). Новый `DaoProgressionTests.cs`: статусы/тон, стартовые узлы, фильтр Tree, подсказки, legacy-слот, seed-подсказки, отсутствие «Промт B» в `CultivationUI.cs`.
- **Коммит:** `76fd99b6 feat(cultivation): сделать прогрессию Дао и скиллов понятной`.

### 5D-2. Медитация: прогресс, прерывание без «бури», причина блокировки — Done
- **Чистая модель `MeditationProgressModel.cs`** (`MeditationProgressInput` → `MeditationProgressSnapshot`):
  - строки `Опыт Ци: current / next (+rate/с, до следующей ступени ~X с)`, `Очки Дао · Путь: всего M (уровень L) · свободно F (+rate/с, до следующего уровня ~Y с)`, `Прозрение: V (+0.05/с, до +1 ~Z с)`, `Сейчас: +XP/с, +Дао/с, Прозрение +/мин, Ци +/с`, `За сессию: опыт/Дао/Прозрение/Ци`;
  - плашка «Опыт ступени заполнен! Откройте культивацию (Tab) → Прорыв», подсказка «Доступны очки Дао — откройте Древо Дао/Скиллы (Tab)», строки безопасной зоны «У Алтаря: ×2.0, без штрафа за остановку» / «Вне зоны Алтаря: … «Срыв Ци»»;
  - `FormatInterruptionMessage(stage, lostExperience)` — «Медитация прервана: −15% опыта сессии …; Срыв Ци 30 с: реген Ци −25%, урон −10%, HP −10%; медитация недоступна 5 с. Совет: медитируйте у Алтаря — там ×2 и остановка без штрафа».
- **`MeditationController`:**
  - `EnterMeditation(out string reason)` + `LastBlockReason`; причина при блокировке последствиями/смерти/отсутствии системы; `StartMeditation()`/старый вызов сохранены;
  - `ApplyTick` вынесен из `TickRoutine`: при cap опыта Дао и Прозрение продолжают начисляться; в сессию пишется фактический прирост опыта/Дао/Прозрения (не переполнение) и фактически восстановленное Ци (`Session.AccumulatedQi`); дробная часть Прозрения сохраняется в аккумуляторе;
  - `ComprehensionPerSecond`/`ComprehensionAccumulator`, `GetProgressSnapshot()`/`BuildProgressInput()`, `RestoreQi` вынесен и покрыт тестовым хуком;
  - `Interrupt` сохраняет `LastInterruption` (стадия/потеря/текст) из `MeditationConsequenceService.LastResult`.
- **`MeditationConsequenceService`:** возвращает/хранит `MeditationInterruptionResult` (`LastResult`, событие `OnConsequencesApplied`) с текстом для тоста; `MeditationSession` получил `AccumulatedQi`.
- **VFX прерывания:** `CultivationVfxConfig.asset` — `qiSurgePrefab: {fileID: 0}` (Blue Tornado убран); `CultivationVfxBridge.Play` для `QiSurge` всегда играет локальный `CultivationVfxFactory.CreateCastBurst(..., 0.65)`, а не префаб-торнадо; остальные стадии (QiDeviation/Severing) как раньше.
- **UI:**
  - `CultivationToastUI.cs` (новый) — тост с автозакрытием (unscaled), не перехватывает клики; встроен в `CultivationUIRoot` (`Toast`, `ShowToast`, `OpenCultivationPanel`).
  - `MeditationUI` — переработан оверлей: шкалы опыта и Дао, строки опыта/Дао/Прозрения/скоростей/сессии, подсказка об очках, плашка «Опыт ступени заполнен → Прорыв», зона Алтаря; при прерывании показывает тост с цифрами (через `LastInterruptionMessage`).
  - `MeditationScreenUI` — те же строки/ETA через модель, кнопка «Открыть культивацию» при заполненном опыте, безопасная зона «без штрафа за остановку», причина отказа через `EnterMeditation(out reason)` + тост.
  - `CultivationUIRoot` (B) и `CultivationUI` (кнопка) при отказе показывают причину/тост вместо тишины.
- **Тесты (`DaoProgressionTests`):** строки/шкалы прогресса и ETA; плашка при cap и кнопка; текст прерывания с цифрами и без «торнадо»; `QiSurgePrefab` не `Blue Tornado`; `EnterMeditation` возвращает причину при блокировке; при cap 21 тик продолжает копить Дао/Прозрение (+1) и учитывает Ци за сессию.
- **Коммиты:** `4f07789a fix(meditation): показывать прогресс, причину блокировки и убрать «бурю» при прерывании`, `d9bb4417 fix(meditation): уточнить тосты, подсказки Дао и тестовые хуки`.

### 5D-3. Поза медитации «лотос» + скрытие оружия — Done
- **`MeditationPoseMath.cs`** (новый, чистый): направления бёдер/голеней/стоп/рук в локальных осях персонажа (бёдра — сгиб вперёд + разведение наружу, голени — сгиб колена внутрь к противоположному бедру, стопы — на противоположное бедро, руки — опущены/чуть вперёд с локтем ~58°), `KneeAngleDegrees`, `ElbowAngleDegrees`, `ComputeBreathAngle` (0.18 Гц), `AdvanceWeight` (3.5/с вход, 4.0/с выход), `ComputeSeatDrop`, `ClampSeatDropForHipHeight`.
- **`MeditationController` (поза переписана):**
  - кости дополнены стопами и пальцами (19 суставов), fallback-поиск работает и без Animator (Humanoid-аватар + имена `pelvis_joint/waist_joint/…`, добавлены `Spine1/Spine1_M/Chest`, `L_ankle_joint`, toes);
  - `ApplyMeditationPose` строит целевую позу в **bone-local** осях относительно rest-позы (`FromToRotation` по базовому направлению кости к анатомическому вектору), без yaw-«штопора» на 120°; таз/спина/голова — малые наклоны вокруг правой оси персонажа + дыхание `sin(unscaledTime·2π·0.18)` (Spine ±1.4°, Chest ±1.0°, Head ±0.6°);
  - посадка на землю: временно применяется полная поза, ищется минимум Y среди таза, коленей, стоп, пальцев, `seatDrop` опускает таз так, чтобы минимум был `groundY + 0.035`, с защитой `hips ≥ ground + 0.20`; земля — `WorldBootstrap.Active.HeightField.SampleHeight(x,z)` → raycast вниз с игнором своих коллайдеров → `transform.position.y`;
  - base-поза фиксируется один раз при входе (не накапливается), вход/выход плавные через `weight` (`MoveTowards`), после выхода локальные повороты возвращаются к сохранённым;
  - `ResolveWeaponManager`/`SetWeaponHidden`: при входе оружие/кулаки скрываются и хитбокс выключается, при выходе/`OnDisable`/смерти возвращаются.
  - тестовые хуки `ResolveAndCapturePoseForTests`, `ApplyPoseForTests`, `AdvancePoseForTests`, `RestorePoseForTests`, `GetPoseJointForTests`, `PoseWeightForTests`, `WeaponHiddenForTests`.
- **`WeaponManager`:** `WeaponVisualHidden`, `SetWeaponVisualVisible(bool)` — скрывает/показывает модель и кулаки, выключает хитбокс, сохраняет скрытость при `EquipWeapon` (модель/кулаки не показываются раньше времени).
- **Тесты (`MeditationPoseTests.cs`, 5):** направления/углы лотоса и отсутствие yaw-штопора; дыхание/плавный вес 0→1→0; посадка таза; синтетический скелет — колени разведены, стопы внутрь/над землёй, таз 0.22–0.38 м, локоть согнут, повторное применение не копит позу, выход возвращает rest; вход в медитацию скрывает меч и хитбокс, выход возвращает.
- **Коммит:** `311414a7 feat(meditation): поза лотоса с дыханием, посадкой на землю и скрытием оружия`.

### 5D-4. Тексты туториала/подсказок/семян — Done
- `TutorialContent.cs`:
  - «Культивация и Дао» — короткая цепочка «Медитируй (B) → очки Дао → Скиллы/Древо Дао → Изучить → В слот 4–5 → испытай», бесплатные стартовые техники, Семена Дао из «Лавки Скитальца Дао» (60 камней, использовать в инвентаре), смена активного пути у Алтаря;
  - «Медитация» — оверлей/шкалы, Алтарь ×2 и остановка без штрафа, последствия вне зоны («Срыв Ци» с цифрами), прерывание уроном, Прорыв при заполненном опыте;
  - «Техники и пассивы» — экран «Скиллы», «Изучить» → «В слот 4»/«В слот 5», скрытые экспериментальные эффекты, активный Дао и другие школы;
  - «Лут и взаимодействие» — Alt-режим/курсор, «Забрать», R/E;
  - новая информационная карточка «Alt-режим и HUD» — свободный курсор, карта/«Настройки Дао»/Инвентарь, клики по HP/Ци/Дао/чипу/слотам, скрытие HUD в меню;
  - «Знамения Небес» — упоминание Семян Дао (60 камней) и использования в инвентаре;
  - убраны «Навыки» и «слот 1–5», нет «Промт B».
- Семена и подсказки лавки обновлены в 5D-1 (`Seed_*.asset`, `RetentionPanelUI`, `RetentionPanelModel`).
- `TutorialPersistenceTests`: добавлена проверка `Content_MatchesDaoMeditationAltAndSeedUx` (нет «Промт»/«слот 1–5»/«Навыки»; есть «Скиллы», «Изучить», «слот 4», «слот 5», «Семена Дао», «60», «Alt», «Забрать», «Срыв Ци», «без штрафа», «Древо Дао»); существующие проверки сохранены.
- **Коммит:** `fa4bc3d0 fix(tutorial): обновить тексты Дао, медитации, семян и Alt-режима`.

## Сборка (dotnet)
Финальный прогон всех 4 проектов (`--nologo -v:q -p:BuildProjectReferences=false`):
- `DarkCrossroad.ThirdParty.csproj` — 0 ошибок, 0 предупреждений.
- `DarkCrossroad.World.csproj` — 0 ошибок, 0 предупреждений.
- `DarkCrossroad.Runtime.csproj` — 0 ошибок, 1 старое предупреждение `CS0414` (`PlayerController.comboQueued`).
- `DarkCrossroad.EditModeTests.csproj` — 0 ошибок, 0 предупреждений.

Новые `.cs` добавлены в локальные `.csproj` (файлы `.csproj` в `.gitignore`):
- Runtime: `DaoProgressionModel.cs`, `MeditationProgressModel.cs`, `CultivationToastUI.cs`, `MeditationPoseMath.cs`.
- EditModeTests: `DaoProgressionTests.cs`, `MeditationPoseTests.cs`.
У всех новых файлов есть `.meta` с уникальными guid.

## Тесты
Ожидается **534 + 23 = 557** EditMode-тестов:
- `SkillSystemTests` +4 (11);
- `RetentionAssetTests` +1 (3);
- `DaoProgressionTests` — 12 новых (включая 5D-2);
- `MeditationPoseTests` — 5 новых (5D-3);
- `TutorialPersistenceTests` +1 (8).
Существующие тесты обновлены осмысленно (изучение перед назначением, цена семян 60, тексты) и не ослаблены. Unity-импорт/EditMode/Play-прогон — за оркестратором (в субагенте не выполнялись по правилам).

## Коммиты 5D
- `76fd99b6 feat(cultivation): сделать прогрессию Дао и скиллов понятной`
- `4f07789a fix(meditation): показывать прогресс, причину блокировки и убрать «бурю» при прерывании`
- `311414a7 feat(meditation): поза лотоса с дыханием, посадкой на землю и скрытием оружия`
- `fa4bc3d0 fix(tutorial): обновить тексты Дао, медитации, семян и Alt-режима`
- `d9bb4417 fix(meditation): уточнить тосты, подсказки Дао и тестовые хуки`
- отдельный `docs(...)` коммит с этим отчётом и `STATE.md`.

## Риски и что проверить в Unity/Play Mode
- **Unity-импорт YAML:** изменены только минимальные поля: `Technique_sword_1.asset`/`Technique_fist_1.asset` (`unlockCost: 0`, `prerequisiteIds: []`, `starter: 1`), `CultivationConfig.asset` (`startingDaoPoints: 10`), `CultivationVfxConfig.asset` (`qiSurgePrefab: {fileID: 0}`), `RetentionConfig.asset` (цены семян 60), `Seed_*.asset` (русские имена/описания). GUID сохранены. После Refresh проверить, что `sword_1`/`fist_1` в инспекторе имеют «Стартовая» и цену 0, а `CultivationConfig` — 10 стартовых очков.
- **Стартовые очки:** 10 очков активному пути дают уровень 2 по формуле `startingLevel 1 + points/10`; новый игрок может изучить `sword_1` (0) и `sword_2` (2, ур. 2) сразу, а для `fist_2` нужно покачать Кулак медитацией. Если по балансу 10 слишком много — уменьшить `startingDaoPoints` в `CultivationConfig.asset` (например, 5), код и тесты (`>= 5`) это допускают.
- **Поза лотоса:** направление костей подобрано по анатомическим векторам и проверено на синтетическом скелете; в Play Mode нужно визуально проверить на `BaseMale` (особенно стопы/кисти и посадку на склоне/траве через `HeightField`), при необходимости подправить константы в `MeditationPoseMath.cs` (направления/clearance) или углы торса/дыхания в `MeditationController`.
- **Оружие при медитации:** скрывается `WeaponModelInstance`/`fistWeapon`; проверить в Play с мечом и кулаками, что после выхода модели и трейл (`WeaponTrailController`) возвращаются, а смена оружия во время/после медитации не ломает видимость.
- **UI-вёрстка:** `MeditationUI` переработан (новые строки/шкалы), `MeditationScreenUI` (кнопка «Открыть культивацию», блок NextStep, уменьшены высоты полей), `SkillListUI` (кнопка «Изучить», «Эксперимент»), `DaoTreeUI` (кнопка «Сделать активным», «Эффекты», сужены вкладки), `RetentionPanelUI` (строка подсказки семян). В EditMode-тестах TMP-вёрстка не строится; проверить читаемость/пересечения в Play Mode (особенно в гостевом режиме «Настройки Дао»).
- **Тосты:** `CultivationToastUI` создаётся в `CultivationUIRoot` под Canvas и показывается при отказе медитации/прерывании; проверить, что он не перекрывает критичные элементы и виден при открытом `MeditationUI`/`MeditationScreenUI`.
- **Fallback позы без Humanoid-аватара:** основной путь — Humanoid + fallback по именам костей (`pelvis_joint/waist_joint/...`), отдельный `HumanPoseHandler` не добавлялся (для `BaseMale` Humanoid-аватар есть). Если появится модель без Humanoid и без этих имён костей, поза просто не применится (как и раньше).
- **Тесты:** новые тесты не запускались в Unity (только компиляция). Наиболее чувствительные к среде: `DaoProgressionTests.MeditationController_BlockedEnterReason_AndCapTickKeepsDaoAndComprehension` (создаёт `ParticleSystem` VFX медитации в EditMode; `StopMeditationVfx` теперь использует `DestroyImmediate` вне Play), `MeditationPoseTests.Meditation_HidesWeaponOnEnter_AndRestoresOnExit` (создаёт меч в EditMode, как `WeaponGripTests`).
