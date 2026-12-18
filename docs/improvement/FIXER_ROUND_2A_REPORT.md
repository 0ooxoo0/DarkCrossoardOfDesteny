# Отчёт Исправлятеля — Раунд 2A: «Мир и проходимость AutoMap»

Дата: 18.12.2026. Ветка: текущая (без push). Удержание 2B («Знамение Небес») не начиналось. Сцена `AutoMap.unity` и префабы не редактировались — всё подключено runtime-бутстрапами и `Resources`.

## Итог по задачам

| Задача | Статус | Коммит |
|---|---|---|
| R2-1. Софтлок прорыва, стартовый меч/слот 4, устойчивость сохранения (N-01..N-03) | Done | `7a4e30d9` |
| R2-2. Ресурсные узлы, добыча, манекены и все источники материалов в AutoMap (R1-2a) | Done | `120c9034` |
| R2-3. Алхимическая печь, Алтарь, все 5 рецептов и честные тексты (R1-2b) | Done | `3f4fbc56` |
| Документация (`FIXER_ROUND_2A_REPORT.md`, `STATE.md`) | Done | отдельный `docs(...)` |

---

## R2-1. Снятие софтлока, стартовый меч, устойчивость сохранения

**Что сделано**
- **Штраф материалов при провале выключен по умолчанию.**
  - `CultivationConfig`: добавлено `breakthroughFailureMaterialPenalty` (дефолт `false`), свойство `BreakthroughFailureMaterialPenalty`; поле добавлено в `Assets/Resources/Cultivation/CultivationConfig.asset` (`0`).
  - `CultivationSystem`: `ConfigureBreakthroughFailurePenalty(percent, materialPenalty = false)`, свойство `FailureMaterialPenaltyEnabled`; `GetBreakthroughFailurePenaltyText()` при выключенном флаге пишет только «При провале: −25% опыта ступени» (без материалов), при включённом — как раньше.
  - `CultivationBootstrap`: `ConfigureBreakthroughFailurePenalty(...)` передаётся из конфига в обоих путях; `HandleBreakthroughFailed` вызывает `ApplyFailureMaterialPenaltyIfEnabled(..., Config.BreakthroughFailureMaterialPenalty)` — при дефолте материалы не списываются; успех по-прежнему списывает по 1 материалу за тег (`ApplySuccessMaterialCost`).
- **Автоэкипировка стартового меча.**
  - `InventoryStarterKit.Apply`: после выдачи набора вызывает `EquipStarterWeapon` — находит `sword_item` в сетке и экипирует в `EquipmentSlotType.Weapon` через `Inventory.TryEquip`. Добавлены `StarterWeaponItemId`, публичный `EquipStarterWeapon` с проверкой уже надетого меча.
  - `AutoMapPersistenceBootstrap` подключает `PlayerWeaponEquipBridge` до загрузки/выдачи набора; при `Apply` меч сразу попадает в руки (`OnItemEquipped` → `WeaponManager.EquipWeapon`), а к следующему кадру `CultivationBootstrap.WireNewComponents` видит `CurrentWeapon.type == Sword` и `SelectStarterTechnique` выбирает `sword_1` в слот 4.
- **`CultivationStateCache.Capture`:** `hasTechniqueSlots` выставляется в `true` только если флаг уже был `true` или в `ids` есть непустой id (`HasAnyTechniqueId`). Пустой мост больше не блокирует автоназначение навсегда; ранее выставленный флаг сохраняется.
- **`AutoMapPersistenceBootstrap`:**
  - при `ItemCatalog == null` или пустом списке предметов логирует `LogError` и выходит **до** создания/загрузки `InventorySaveSystem` — существующее сохранение и текущий инвентарь не затрагиваются;
  - `booted = false` сбрасывается в `InitializeOnLoad` (защита от отключённой перезагрузки домена);
  - при загрузке старого сохранения с `equippedWeaponId` `InventorySaveSystem.RestoreWeapon` после восстановления не-кулачного оружия синхронизирует пустой слот `EquipmentSlotType.Weapon` предметом с тем же `weaponData` (`FindItemByWeapon`/`RestoreEquipped`), поэтому последующий `SyncFromEquipment` не возвращает кулаки поверх восстановленного меча.
- **Тесты:**
  - `PersistenceTests`: `ItemCatalog` проверяется на все 51 `ItemData`-ассета через `AssetDatabase.FindAssets("t:ItemData")` и отсутствие дубликатов/пропусков; тест стартового набора учитывает экипированный меч и проверяет восстановление экипировки из сохранения; новый тест `StarterKit_AutoEquipsSword_AndSwordStarterTechniqueFitsSlot4` (Inventory + WeaponManager + AbilitySystem + мосты → меч в руках → `sword_1` в слоте 4); новый тест `LegacySave_WithEquippedWeaponId_RestoresWeaponIntoSlot`.
  - `TechniquePersistenceTests`: новый тест `Capture_EmptyBridge_DoesNotBlockStarterAutoAssign_ButExplicitSlotsStayFlagged`.
  - `CultivationRulesTests`: новый тест `DefaultConfig_FailedBreakthrough_DoesNotConsumeMaterials_AndAllowsRetry` (дефолтный конфиг, −25% опыта, событие один раз, 3 травы остаются, повторная попытка возможна, включённый режим/успех по-прежнему списывают материалы); `FailureMaterialPenalty_ToggleAndOnlyPresentMaterials`; тест текста проверяет отсутствие упоминания материалов при выключенном флаге и наличие при включённом.

**Проверка**: Runtime/EditModeTests собираются без ошибок (см. раздел сборки ниже).

---

## R2-2. Ресурсные узлы, добыча, манекены и все источники материалов

**Что сделано**
- Новый `WorldResourceConfig` (`Assets/Scripts/Drop/WorldResourceConfig.cs`) + ассет `Assets/Resources/Cultivation/WorldResourceConfig.asset` (валидный YAML с GUID-ссылками): таблицы `plantLoot/rockLoot/treeLoot/enemyLoot/animalLoot`, префаб `WorldLootContainer` (`Assets/Scripts/Inventary/Prefabs/WorldLootContainer.prefab`), параметры размещения (дистанции 8–22 м для узлов, 6.5–10 м для манекенов, количества: 4 mortal-травы, 2 spirit-травы, 3 jade-камня, 2 дерева, 3 манекена), задержка респавна 60 с, зазоры/склоны/вода.
- Таблицы лута обновлены:
  - `Loot_Plant`: `herb.mortal` 1–2 гарантированно + `herb.spirit` 1 шт. с шансом 0.6;
  - `Loot_Rock`: `ore.iron` 1–2 гарантированно + `ore.jade` 1 шт. с шансом 0.6;
  - `Loot_Enemy`: `ore.iron` 0.6, `herb.mortal` 0.4, `meat.raw` 1–2 гарантированно, `core.beast` 0.5, `essence.golden` 0.5;
  - `Loot_Tree`/`Loot_Animal` сохранены (`wood.spirit`, `meat.raw`/`pelt`).
  - Итог: все `requiredMaterials` 4 реалмов и все ингредиенты 5 рецептов имеют надёжный источник (≥50% или гарантированно), включая `core.beast` и `meat.raw` (животные без коллайдеров не используются как источник мяса).
- Публичная рантайм-настройка компонентов:
  - `HarvestableObject.Configure(ResourceType, int level, float health, LootTable)`, свойства `MaxHealth`, `CurrentHealth`; `Start` не сбрасывает выставленное здоровье;
  - `EnemyHealth.Configure(LootTable, int experience, bool destroyAfterDeath = true, float deathDelay = 0f, float newMaxHealth = 0f)`, свойства `LootTable`, `ExperienceReward`, `DestroyOnDeath`, `DestroyDelay`; авто-поиск `bodyCollider`;
  - `WorldLootService.Configure(GameObject containerPrefab)`, свойство `ContainerPrefab`; при отсутствии `Instance` назначает себя.
- Новый чистый планировщик `WorldContentPlanner.Plan(...)`: детерминированное (золотой угол, без `Random`) размещение групп вокруг старта по делегатам высоты/склона с проверкой воды (`height >= waterLevel + waterMargin`), склона и минимального расстояния между объектами; поддерживает исключающий делегат; возвращает `List<WorldContentPlacement>` (Kind, Position, Yaw, Index).
- Новый `AutoMapWorldContentBootstrap` (`[DefaultExecutionOrder(-95)]`, `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, только AutoMap/`WorldBootstrap.Active`):
  - ждёт `PlayerController` и `HeightField` (до 5 с), загружает `WorldResourceConfig`, при отсутствии — ошибка и выход;
  - создаёт/настраивает `WorldLootService` с префабом контейнера;
  - расставляет узлы и манекены через `WorldContentPlanner`; корневой коллайдер + визуальный примитив без коллайдера; для трав/руды/дерева — `HarvestableObject.Configure` с профильной таблицей, для манекенов — `EnemyHealth` (45 HP, 12 опыта, `Loot_Enemy`, исчезновение после смерти);
  - отслеживает смерть каждого узла/манекена и возобновляет его через `RespawnDelaySeconds` (60 с), а также страхует исчезновение объекта без события;
  - `booted` сбрасывается в `InitializeOnLoad`/`sceneLoaded`.
- Тесты: `Assets/Tests/EditMode/AutoMapGatheringTests.cs` — валидность конфига/ссылок/префаба, покрытие всех тегов реалмов и ингредиентов 5 рецептов, детерминизм/количества/дистанции/минимальные зазоры планировщика, исключение воды и склонов, конфигурируемость `HarvestableObject`/`EnemyHealth`/`WorldLootService`.

**Проверка**: Runtime/EditModeTests собираются без ошибок.

---

## R2-3. Алхимическая печь, Алтарь, все 5 рецептов и честные тексты

**Что сделано**
- `WorldResourceConfig`/ассет: добавлены настройки станций (`stationDistance = 4`, `alchemyStationAngleDegrees = 35`, `altarAngleDegrees = -35`, `maxStationSlopeDegrees = 18`), свойства `StationDistance`, `AlchemyStationAngleDegrees`, `AltarAngleDegrees`, `MaxStationSlopeDegrees`.
- `WorldContentPlanner`: добавлены виды `AlchemyStation`, `Altar`; `AddStation` размещает станцию на заданной дистанции 3–5 м, при воде/склоне детерминированно пробует соседние направления (`+19°`), соблюдает `minSeparation`.
- `AlchemyStation`: добавлен `Configure(AlchemyConfig, IReadOnlyList<AlchemyRecipe> = null)` с копированием рецептов и конфига (пустой список по-прежнему даёт фолбэк на все рецепты из `CultivationConfig`).
- `AutoMapWorldContentBootstrap`:
  - для `AlchemyStation` создаёт объект с визуальной заглушкой, добавляет `AlchemyStation` и настраивает его конфигом/5 рецептами из `CultivationConfig`;
  - для `Altar` создаёт объект с визуальной заглушкой, `BoxCollider` 3×2×3 (trigger, center y=1), добавляет `Altar` (его `Awake`/`Start` создают Rigidbody/MeditationZone и регистрируют препятствие); станции создаются в `Start` с порядком `-95` — раньше `CultivationBootstrap.WireRespawn`, поэтому `PlayerRespawnService` находит Алтарь;
  - счётчик `SpawnedStationCount` для отладки.
- `TutorialContent` обновлён под факты AutoMap:
  - первый шаг: «Стартовый меч уже в руках, а набор лежит в инвентаре»;
  - лут: «Рядом со стартом стоят алхимическая печь и алтарь Дао: E открывает их»;
  - медитация: «У алтаря Дао у старта действует безопасная зона: бонус ×2 и нет риска…»;
  - прорыв: «При провале теряется 25% опыта ступени, а материалы списываются только за успешный прорыв…» (без материального штрафа за провал);
  - крафт: «У алхимической печи у старта нажмите E — откроется полное окно алхимии со всеми рецептами и бонусом печи. В меню паузы доступен походный крафт…».
- Тесты: `Assets/Tests/EditMode/AutoMapStationsTests.cs` — ровно 5 рецептов и ожидаемые ID, доступность всех ингредиентов (таблицы/стартовый набор), `AlchemyStation.Configure` (5 рецептов/конфиг), настройки станций в конфиге, планировщик ставит печь и Алтарь в 3–5 м, исключает воду/склон, разделяет станции; тексты обучения упоминают печь/Алтарь у старта и не обещают материальный штраф за провал.

**Проверка**: Runtime/EditModeTests собираются без ошибок.

---

## Проверка сборки

- `ThirdParty` — 0 ошибок, 0 предупреждений.
- `World` — 0 ошибок, 0 предупреждений.
- `Runtime` — наши изменения (без чужих файлов) компилируются: 0 ошибок, 1 существующее предупреждение `CS0414` (`PlayerController.comboQueued`). Проверено сборкой копии `Runtime.csproj` с исключёнными посторонними файлами `Assets/Scripts/Books/*`.
- `EditModeTests` — 0 ошибок, 0 предупреждений (все новые/изменённые тесты компилируются; существующие `PersistenceTests`, `TechniquePersistenceTests`, `CultivationRulesTests`, `SkillSystemTests`, `TutorialTests`, `TutorialPersistenceTests`, `UiPauseStackTests` логически сохранены).

**Важно (посторонние параллельные изменения в рабочей папке):** во время работы в рабочем дереве появились незакоммиченные файлы другого разработчика/процесса: `Assets/Scripts/Books/*` (+`Books.meta`), изменения `Assets/Scripts/Inventary/Script/SO/ItemData.cs`, `ItemTypeInfo.cs`, `Assets/Editor/InventorySetup.cs`, `DarkCrossoardOfDesteny.slnx` (система книг). Они **не принадлежат этому раунду и не закоммичены мной**. На момент финальной проверки полный `dotnet build DarkCrossroad.Runtime.csproj` падает на их незавершённых файлах (`Assets/Scripts/Books/BookCatalog.cs(62): error CS0122: BookDefinition.bookId недоступен`, ранее `BookRuntimeBootstrap.cs: BookReaderUI не найден` — файлы активно меняются параллельно). Наши файлы при этом компилируются чисто (проверено сборкой копии `Runtime.csproj` с исключёнными `Assets/Scripts/Books/*`: 0 ошибок, 1 старое предупреждение `CS0414`; `EditModeTests` — 0 ошибок). Нужно, чтобы владелец книжной ветки/оркестратор дособрал или убрал эти файлы; вмешиваться в чужие незакоммиченные файлы я не стал. Коммиты наших задач и документации не содержат чужих файлов.

## Риски и что осталось
- В Unity нужно импортировать новые `.meta`/`WorldResourceConfig.asset` и прогнать EditMode-тесты (новые `AutoMapGatheringTests`, `AutoMapStationsTests`, обновлённые `PersistenceTests`/`TechniquePersistenceTests`/`CultivationRulesTests`/`TutorialPersistenceTests`, а также `TutorialTests`/`SkillSystemTests`).
- Позиционирование узлов/станций использует `HeightField.SampleHeight/SampleSlopeDegrees/WaterLevel`; если в точке старта рельеф окажется полностью невалидным (вода/склон по всему радиусу), планировщик пропустит объекты (безопасное поведение, лог количества в `AutoMapWorldContentBootstrap`).
- `Altar`/`AlchemyStation`/`WorldLootService` создаются в рантайме в `AutoMap`; ручная проверка входа в триггер Алтаря, `E`, безопасной зоны ×2, респавна у Алтаря и открытия 5 рецептов у печи — за оркестратором/пользователем в Unity.
- 2B (удержание «Знамение Небес», UI, магазин, серия) не начинался — следующий шаг.
