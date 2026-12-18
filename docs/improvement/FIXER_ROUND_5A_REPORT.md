# Исправлятель — Раунд 5A: отчёт

Дата: 19.12.2026. Объём: только этап 5A (`FIX_BRIEF_ROUND_5A.md`, задачи 5A-1..5A-7). 5B–5E не начинались.
Правки пользователя (`f2faa072`: криты/impact-эффекты/`Player.prefab`/`PlayerDamageFeedback` и др.) и параллельные правки книг/контура (`91b659e0`: `OwnsOutline`/`HideOutlineOnly`/outline книг/лута) сохранены и продолжены поверх.
Чужие файлы (`Assets/TextMesh Pro/.../LiberationSans SDF - Fallback.asset`, неотслеживаемые `Assets/Scripts/World/POI/TestEffects.cs`, `POI/Editor*`) не менялись и не коммитились.

## Статусы задач

### 5A-1. InputActionRegistry — Done
- `Assets/Resources/InputActionRegistry.asset` перегенерирован: валидный `m_Script` (guid `7795422b67714014ea5009a48a0394b2`, `fileID: 11500000`), все 26 действий `InputActionIds`/`CreateDefault()` (движение, бой, Ability1..5, Inventory, Map, TechniquePanel, Meditation, LootTakeAll/One/Next/Prev, Zoom, Look) с корректными primary/secondary/типами.
- `Assets/Scripts/Input/InputRemapManager.cs`: `BuildRegistry` дополняет старый/частичный реестр недостающими действиями из `CreateDefault()` (одно предупреждение со списком id), не сбрасывая уже существующие привязки; временные ScriptableObject-реестры корректно уничтожаются в Play/EditMode.
- Новый `Assets/Tests/EditMode/InputRegistryTests.cs` (+ `.meta`, добавлен в `DarkCrossroad.EditModeTests.csproj`): загрузка ресурса, полнота/уникальность/primary, видимость менеджером игровых действий, мерж пустого и частичного реестра.
- Коммит: `47928ce4 fix(input): починить реестр действий и дополнить его недостающими по умолчанию`.

### 5A-2. Животные и пауки — Done
- `Assets/Scripts/Enemy/AnimalAI.cs`: вместо сноса всех коллайдеров — один trigger `CapsuleCollider` на корне (`hitRadius = 0.4`, `hitHeight = 1.1`, центр по половине высоты), прочие коллайдеры модели убираются. Движение/камера/земля используют `QueryTriggerInteraction.Ignore`, урон — `Collide`.
- `Assets/Scripts/Enemy/SwarmSpider.cs`: реализует `IDamageable` (`Team = Neutral`, `DamageRoot`, `TakeDamage` → `Squash()` с декалом без двойного срабатывания), добавлен trigger-CapsuleCollider с мировым размером (пересчёт после масштабирования спавнером), убраны орбита/отбег: идёт к игроку, лёгкий wander на подходе, при контакте кусает (`PlayerHealth.TakeDamage` с кулдауном), движущийся игрок раздавливает сразу (`_squashMinPlayerSpeed = 0.05`), стоящий — после `_contactSquashDelay`; анимация `Walk` сохранена.
- `Assets/Scripts/Enemy/SwarmSpiderSpawnPlanner.cs` (+ `.meta`, `.csproj`): чистый планировщик скрытых зон/групп (дистанция 16–35 м, вне горизонтального конуса камеры ≥80°, вода/склон <30°/исключения дорог и POI, группы 2–4 в радиусе 1.5–3 м, лимиты групп/особей, интервал 8–15 с).
- `Assets/Scripts/Enemy/SwarmSpiderSpawner.cs`: спавн группых скрытых зон, лимиты (`_maxAlive = 12`, `_maxGroups = 4`), деспавн >45 м, авто-создание и `SwarmSpiderConfig` сохранены.
- `Assets/Scripts/World/Core/WorldBootstrap.cs`: публичный `IsExcludedLocation(x,z)` (POI + дорожный коридор) для спавнера.
- `Assets/Scenes/AutoMap.unity`: обновлены сериализованные параметры `SwarmSpiderSpawner` (12 особей, 4 группы, 8–15 с, 16–35 м, 80°, 30°, группы 2–4, деспавн 45).
- `Assets/Scripts/Drop/HarvestableObject.cs`: уничтожение в `Die` работает и в EditMode (`DestroyImmediate`), чтобы тест проверял выпадение лута.
- Тесты: новый `Assets/Tests/EditMode/WorldDamageTests.cs` (+ `.meta`, `.csproj`): trigger-капсула животного, урон `CombatHitbox` + дроп `WorldLootService`, `MagicCollision.TrySweep`, `SwarmSpider.TakeDamage`, коллайдер паука, планировщик (скрытые зоны/группы/лимиты/вода/склон/POI).
- Коммиты: `ed4c56f0 fix(combat): сделать животных и пауков уязвимыми, переделать спавн пауков в скрытые группы`, `af031e01 test(combat): стабилизировать EditMode-проверки урона и параметров аниматора` (часть по `WorldDamageTests`).

### 5A-3. Лут: коллайдеры, hover/клавиатура, повторное открытие — Done
- `Assets/Effects/ItemEffect.prefab`: удалён `SphereCollider` (у визуала предмета нет физического коллайдера).
- `Assets/Scripts/Inventary/Prefabs/WorldLootContainer.prefab`: слой `Loot` (19), один trigger `SphereCollider` r=0.6, center y=0.4. В `Assets/Scenes/Game.unity` аналогично обновлён стартовый контейнер `[Loot] Starter`.
- `ProjectSettings/TagManager.asset`: добавлен слой `Loot` (индекс 19).
- `Assets/Scripts/Inventary/Script/World/LootInteractionRules.cs` (+ `.meta`, `.csproj`): `LootLayer` (маска/резолв/изоляция `Physics.IgnoreLayerCollision`), `LootInputMode`, чистые правила владения (`ResolveMode`, `CanShowHover`, `ShouldKeepPanelForPointer`, `IsAutoShowSuppressed`, тестовое переопределение курсора).
- `LootPointerController.cs`: `rayMask` только слой `Loot`, hover работает при свободном курсоре и в Locked уступает клавиатуре; `reopenDelay` для hover снят; панель не скрывается/не переключается, пока курсор над ней (`LootPanelUI.ContainsScreenPoint`/`CurrentContainer`); повторное наведение открывает панель каждый раз; `IsPointerHovering`/`CanShowHover`.
- `LootKeyboardController.cs`: `TrackMouse` по `Mouse.current.delta.ReadValue()` (работает в Locked), автоподавление панели после подхода (`reopenDelay` теперь здесь) сбрасывается движением мыши и сменой контейнера; при свободном курсоре клавиатура уступает pointer-режиму, в Locked — основной; `ReleaseSelection` не гасит чужую pointer-панель.
- `LootViewArea.cs`: маска только `Loot`, фильтр по слою, `nearHalfExtent = 2 м` (лут у ног/под камерой видим), `ContainerMask`.
- `LootPanelUI.cs`: `ContainsScreenPoint`, `CurrentContainer`.
- `CombatHitbox.cs`: небоевые триггеры без `IDamageable` тихо пропускаются (лут больше не вызывает warning).
- `PlayerInteraction.cs`: луч лута по маске `Loot`, прицел игнорирует слой `Loot`.
- `WorldLootService.cs`: `SnapToGround` исключает слой `Loot`.
- `AutoMapLootBootstrap.cs`: изоляция слоя `Loot` при загрузке.
- `Assets/Player.prefab`, `Assets/Scenes/Game.unity`: `containerMask`/`rayMask` = `Loot` (524288), `nearHalfExtent: 2`, поля `LootKeyboardController` (`reopenDelay`), удалены устаревшие значения; `LootRow.prefab` уже имеет кликабельную кнопку «Забрать».
- Тесты: обновлён `LootViewAreaTests` (слой Loot + лут у ног + чужой слой), `AutoMapLootWiringTests` (маски Loot), новый `LootOwnershipTests` (слой/маски, YAML-коллайдеры префабов, правила владения, переключение режимов, панель не гасится другим режимом, hover после недавнего подхода, сброс автоподавления, `ContainsScreenPoint`).
- Коммиты: `59e37a14 fix(loot): вынести лут на слой Loot с trigger-коллайдером и починить наведение/переоткрытие панели`, `7af42cbc fix(loot): брать режим курсора через правила владения с тестовым переопределением`, `bdacdd14 fix(loot): скрывать панель наведения в Locked-курсоре без клавиатурного владельца`.

### 5A-4. Полноэкранная вспышка и impact-эффекты — Done
- `PlayerDamageFeedback.cs`: `flashEnabled = false`, `flashAlpha = 0`, `flashDuration = 0.15` по умолчанию; при выключенной вспышке Canvas не создаётся, `HandleDamaged` не запускает заливку; blink-логика не тронута. `Player.prefab`: `flashEnabled: 0`, `flashAlpha: 0`, `flashDuration: 0.15`.
- Новый `Assets/Scripts/Combat/ImpactEffectNormalizer.cs` (+ `.meta`, `.csproj`): чистые профили (`Impact` scale 0.32/0.9 с + отключение `ImpactSmoke`; `Critical` scale 0.2/0.7 с + отключение `ImpactGlow`/`ImpactGlowLight`/`ImpactFlare`/`ImpactSmoke`; `Kill` без ужатия; `MagicImpact` scale 0.22/1.5 с + отключение тяжёлых PS).
- `CombatFeedback.cs`: `hitStopDuration = 0.04`, выбор профиля по тем же правилам, применение нормализатора и его времени жизни в `SpawnEffect`; периодические тики по-прежнему без VFX/хит-стопа; `CombatAudio` на игроке сохранён (`Player.prefab`).
- `MagicProjectile.cs`: impact-префабы (`Fire Impact` у Fireball, `Explosion Bomb` у MagicBurst) нормализуются через `ApplyMagicImpact`.
- Тесты: `CombatFeedbackTests` (+ проверка prefab `flashAlpha`/`hitStopDuration`/`CombatAudio`, нормализация Red Impact/Fire Impact/MagicImpact), `PlayerDamageFeedbackBlinkTests` (+ урон не запускает вспышку).
- Коммит: `cd69990c fix(combat): убрать полноэкранную вспышку и нормализовать масштаб impact-эффектов`.

### 5A-5. Камера: отзывчивый поворот, без болтанки, shoulder-offset — Done
- `BazeCharacterRotation.cs`: вынесена чистая `CameraRigMath`; один слой быстрого следования за целью (`pivotFollowSpeed = 35`), прямой расчёт позиции/мгновенный `LookRotation` (`rotationSmoothTime = 0`), телепорт-снап, старт сразу из орбитальной позиции (без полёта из префаба); ввод — `InputRemapManager.GetVector2(InputActionIds.Look)` / `Mouse.current.delta.ReadValue()` с fallback на `Input.GetAxis` (масштаб 0.1 как у legacy-осей), mouse-look заблокирован при `Cursor.lockState != Locked`; `aimShoulderOffset = 0.7`, `aimBlend` `MoveTowards` 10/с по `MagicAimController.IsAiming` (кэш, сдвиг `-cameraRight * offset * blend` к позиции и lookPoint); внешний лимит дистанции с плавным возвратом; `ApplyClampedCameraPosition(clamped, keepRotation = true)` по умолчанию не переписывает поворот; runtime-отключение `FollowObjectView`.
- `CameraOcclusionDissolve.cs`: клэмп считается по `UnclampedCameraPosition` (полной орбитальной позиции), передаёт лимит в Baze (`ApplyExternalDistanceLimit(anchor, smoothedGroundDistance)`) и двигает позицию без скачка поворота; сброс лимита в ветках без клэмпа/отключения/OnDisable.
- `Assets/Scenes/AutoMap.unity`: `FollowObjectView.m_Enabled = 0`.
- `Assets/Scripts/Player/Camera/CameraContainer.prefab`: `sensitivity: 3`, `pivotFollowSpeed: 35`, `rotationSmoothTime: 0`, `aimShoulderOffset: 0.7`, `aimBlendSpeed: 10` (вместо `smoothTime`).
- `InputActionDefinition.cs`: добавлены `InputActionIds.Zoom`/`Look`, `CreateDefault` использует их; `MagicAimController.SetAimingForTests`.
- Тесты: новый `Assets/Tests/EditMode/CameraRigTests.cs` (+ `.meta`, `.csproj`): поворот на 90° без задержки, старт без полёта, плечевой сдвиг/плавный возврат, чистая математика сдвига, прижим к дистанции без рывка поворота, отключение `FollowObjectView`.
- Коммит: `99003571 fix(camera): сделать поворот отзывчивым, убрать болтанку и добавить плечевой сдвиг при прицеле`.

### 5A-6. Манекены: обратная связь по урону + HP-бар — Done
- `AutoMapWorldContentBootstrap.cs`: выделен `ConfigureTrainingDummy` — 45 HP, `EnemyLoot`, `EnemyHealthBar.Initialize(health, go.transform)` (world-space полоса), `EnemyHitReaction.Configure(visualRenderer, 0)` (вспышка без отскока); `AddVisual` возвращает `Renderer`.
- `EnemyHitReaction.cs`: добавлен `Configure(renderers, knockbackDistance, knockbackDuration)` для бутстрапа/тестов.
- `DamagePopup.cs`: `FontSize` 6 → 9, `WorldScale` 0.22 → 0.28.
- Тест: `WorldDamageTests.TrainingDummy_HasHealthBarReaction_Loot_AndDiesInExpectedHits` (healthBar/reaction не null, 45 HP, бар появляется после урона, 3 удара по 20 или 2 фаербола по 35 убивают, `LootTable == EnemyLoot`).
- Коммит: `c918e0e1 fix(world): добавить манекенам HP-бар и реакцию на урон, увеличить цифры урона`.

### 5A-7. Убрать спам `Animator: Parameter 'Hash 810620209'` — Done
- `PlayerController.cs`: в `InitializeLocomotionParameters` определяются `hasMoveModeParameter`, `hasAttackIndexParameter`, `hasAttackTriggerParameter`, `hasComboTriggerParameter`; `HasParameter` проверяет наличие контроллера; `UpdateDirectionalLocomotion` пишет `MoveMode` только при наличии параметра; `AdvanceCombo`/`StartAttack` проверяют `AttackIndex` и триггеры.
- Тест: `PlayerCombatControllerTests.PlayerController_WithoutMoveModeParameter_DoesNotWriteItToAnimator` (на `PlayerCombat.controller` без `MoveMode` проверяет отсутствие записи/предупреждений про параметр).
- Коммит: `b3b0f225 fix(player): не писать в аниматор отсутствующие параметры MoveMode и AttackIndex`.

## Сборка (dotnet)
Финальный прогон всех 4 проектов (`-p:BuildProjectReferences=false`):
- `DarkCrossroad.ThirdParty.csproj` — 0 ошибок, 0 предупреждений.
- `DarkCrossroad.World.csproj` — 0 ошибок, 0 предупреждений.
- `DarkCrossroad.Runtime.csproj` — 0 ошибок, 1 старое предупреждение `CS0414` (`PlayerController.comboQueued`, строка сдвинулась на 114).
- `DarkCrossroad.EditModeTests.csproj` — 0 ошибок, 0 предупреждений.
Новые `.cs`/тесты добавлены в локальные `.csproj` (файлы `.csproj` в `.gitignore`), у новых скриптов/тестов есть `.meta`.

## Что проверить в Unity (оркестратор)
1. **Импорт/Refresh** перед тестами: изменены `ProjectSettings/TagManager.asset` (слой `Loot`, индекс 19), `Player.prefab`, `CameraContainer.prefab`, `ItemEffect.prefab`, `WorldLootContainer.prefab`, `AutoMap.unity`, `Game.unity`. Если редактор уже открыт — дождаться импорта/переимпорта `TagManager`.
2. **EditMode**: ожидаются новые тесты `InputRegistryTests`, `WorldDamageTests`, `LootOwnershipTests`, `CameraRigTests` (+ обновлённые `LootViewAreaTests`, `AutoMapLootWiringTests`, `CombatFeedbackTests`, `PlayerDamageFeedbackBlinkTests`, `PlayerCombatControllerTests`); `WorldPrefabColliderTests.AnimalPrefabs_HaveNoColliders` должен остаться зелёным (коллайдер животным добавляется в `Awake`, префабы не менялись). `CameraOcclusionDissolveTests` — путь без `BazeCharacterRotation` сохранён.
3. **Play Mode (AutoMap)**:
   - управление после нового реестра: WASD, ЛКМ, ПКМ-блок, 1–5, Q, B, R/E, Tab/M/I;
   - удар/фаербол по кабану/овце/лошади → убегает/умирает → контейнер `Loot_Animal`; удар/магия по пауку убивает; пауки появляются группами 2–4 сбоку/сзади в 16–35 м, идут к игроку, кусают/раздавливаются;
   - лут: навёл (свободный курсор) → отвёл → снова навёл (панель открывается каждый раз), курсор к панели не скрывает её, R/E в Locked, кнопка «Забрать»; снаряд/удар/игрок больше не цепляют коллайдер контейнера;
   - вспышка при уроне по игроку отсутствует, локальный impact/крит ≤ ~2 м, цифры крупнее, звук попадания есть;
   - камера: резкий поворот без болтанки/задержки, старт без полёта из позиции префаба, Q → камера плавно сдвигается влево и возвращается, нет рывка на склонах/клемпе, `FollowObjectView` не двигает контейнер;
   - манекен: виден HP-бар после удара, вспышка, 3 удара мечом (20) или 2 фаербола (35) → смерть и лут;
   - консоль без `Animator: Parameter 'Hash 810620209' does not exist`.

## Риски и ограничения
- Проверка Unity-импорта, EditMode- и PlayMode-прогона в этом субагенте не выполнялась по правилам (только `dotnet build`).
- `LootKeyboardController`/`LootInteractionRules` используют `Cursor.lockState` в рантайме; для EditMode-тестов добавлено `CursorLockOverrideForTests` (вне тестов `null` → реальный `Cursor.lockState`). Если в реальном Play курсор окажется не `Locked` (например, на информационном шаге обучения), обзор мышью намеренно заблокирован до захвата курсора.
- Ввод обзора через InputSystem `delta` масштабируется `0.1` (как `sensitivity: 0.1` у осей `Mouse X/Y` в `InputManager.asset`), чувствительность камеры — 3. Если в Play ощущается иная скорость, менять `MouseAxisScale` в `BazeCharacterRotation.cs`.
- Животные в префабах остаются на слое `CameraOccluder` (18) — как было; триггер-капсула не блокирует камеру/землю/движение (там `QueryTriggerInteraction.Ignore`), боевые системы используют `Collide` и `IDamageable`.
- `CombatHitbox.TryDamage` теперь молча пропускает любые триггеры без `IDamageable` (не только лут) — это убирает ложные warning'и от зон/лута.
- `InputResolution`/`MagicAimController.cancelKey` (сейчас 60 в `Player.prefab`), cast-анимации, muzzle от руки, огонь в руке, щиты, trail оружия, кольцо прицела без опоры, хват меча, Alt-HUD, поза медитации, Дао/семена и Codex — не входили в 5A и оставлены на 5B–5E.
- Новые `.csproj`-записи локальны и не коммитятся (`.csproj` в `.gitignore`); при перегенерации проекта Unity подхватит файлы по `.meta`.

## Пост-фикс после Unity-прогона 5A

Первый Unity EditMode-прогон после 5A: 423/485 passed, 62 failed. Две корневые причины (остальное — каскад):
1. **`NameToLayer` в инициализаторах полей MonoBehaviour** (`LootPointerController.rayMask = LootLayer.Mask`, `LootViewArea.containerMask = LootLayer.Mask`): Unity бросал `UnityException: NameToLayer is not allowed to be called from a MonoBehaviour constructor (or instance field initializer)`.
   - Исправлено в `LootInteractionRules.cs`: добавлена compile-time константа `LootLayer.FallbackMask = 1 << 19` (524288); в `LootPointerController.cs` и `LootViewArea.cs` инициализаторы полей используют `LootLayer.FallbackMask`. `NameToLayer`/`ResolveMask`/`LootLayer.Mask`/`Index` остались только в `Awake`/`Configure`/`Refresh`/рантайм-методах. Остальные вхождения `NameToLayer`/`GetMask` проверены — в инициализаторах полей MonoBehaviour их нет (только `Initialize`/`Awake`).
   - Коммит: `82ffa866 fix(loot): не вызывать NameToLayer в инициализаторах полей MonoBehaviour`.
2. **`InputActionRegistry.asset` не загружался** (`'InputActionDefinition' is missing the class attribute 'ExtensionOfNativeClass'!`, `Resources.Load<InputActionRegistry>` = null): `InputActionRegistry : ScriptableObject` был объявлен внутри `InputActionDefinition.cs`, а Unity требует совпадения имени файла и класса ScriptableObject.
   - Класс `InputActionRegistry` (включая `CreateDefault()`) вынесен в новый `Assets/Scripts/Input/InputActionRegistry.cs` с новым `.meta` (`guid: 5f6e7d8c9b0a1f2e3d4c5b6a7f8e9d0c`), добавлен в `DarkCrossroad.Runtime.csproj`; `InputActionDefinition`/`InputActionIds` остались в `InputActionDefinition.cs`. В `Assets/Resources/InputActionRegistry.asset` обновлён `m_Script` на guid нового файла (`DarkCrossroad.Runtime::InputActionRegistry` сохранён).
   - Коммит: `0a874f71 fix(input): вынести InputActionRegistry в отдельный файл ScriptableObject`.

Финальная сборка после пост-фикса: `ThirdParty`, `World`, `Runtime`, `EditModeTests` — 0 ошибок (в `Runtime` одно старое `CS0414` `PlayerController.comboQueued`). Unity-прогон после пост-фикса — за оркестратором.
