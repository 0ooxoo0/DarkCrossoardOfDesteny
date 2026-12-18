# Отчёт Исправлятеля — Раунд 1: «Ядро и стабильность»

Дата: 18.12.2026. Ветка: текущая (без push). За рамками брифа (R1-2, R1-6, баланс темпа, стартовая магия/Дао, перевод боевых тестов на AutoMap) ничего не менялось.

## Итог по задачам

| Задача | Статус | Коммит |
|---|---|---|
| R1-0. Починка 3 базовых падений EditMode-тестов | Done | `d47b09c5` |
| R1-1. Сохранение прогресса AutoMap (C-01) | Done | `2c70b395` |
| R1-3. Слоты техник 4–5, стартовая техника, экипировка оружия (C-04) | Done | `6e263263` |
| R1-4. Риск прорыва и дерево Дао (C-05, C-06) | Done | `ab6c9c8f` |
| R1-5. Пауза/стек, медитация, WorldDebugHUD (C-10, C-13) | Done | `e49cb9ba` |
| R1-7. Онбординг: авто-старт, сохранение, тексты (C-11) | Done | `b0831595` |
| Документация (`FIXER_ROUND_1_REPORT.md`, `STATE.md`) | Done | отдельный `docs(...)` |

---

## R1-0. Базовые падения EditMode-тестов

**Что сделано**
- `MagicSpellTests.DotEffect_TicksTotalDamageInPortions`: `MagicTestDamageable` перенесён из `Assets/Tests/EditMode` в runtime-сборку `Assets/Scripts/Combat/Testing/MagicTestDamageable.cs` и обёрнут в `#if UNITY_INCLUDE_TESTS`, чтобы тестовый MonoBehaviour не попадал в обычный билд, но мог добавляться через `AddComponent` в EditMode. GUID `.meta` сохранён. Обновлены `DarkCrossroad.Runtime.csproj` / `DarkCrossroad.EditModeTests.csproj`.
- `RoadCorridorIndexTests.BuildFromPoints_UsesDistanceToSegment_NotOnlyEndpoints`: это была ошибка тестовых данных, а не индекса — третья точка задавалась как `(10, 10, 0)` (Y=10, Z=0), тогда как индекс работает в плоскости XZ. Исправлено на `(10, 0, 10)`. Логика `RoadCorridorIndex` корректна и не ослаблялась.
- `TutorialTests.Constructor_RejectsInvalidArguments`: закреплён явный контракт: `null` → `ArgumentNullException`, пустой список/невалидные поля → `ArgumentException`. Тест обновлён на `Assert.Throws<ArgumentNullException>` для `null`.

**Проверка**: `dotnet build` Runtime/EditModeTests — 0 ошибок.

---

## R1-1. Сохранение прогресса AutoMap (C-01)

**Что сделано**
- Новый чистый слой `InventorySaveStorage` (`Assets/Scripts/Inventary/Script/Json/InventorySaveStorage.cs`):
  - атомарная запись: `.tmp` → `File.Replace(temp, path, .bak)`, fallback через копирование;
  - чтение: основной файл → при повреждении `.bak`; повреждённый основной файл откладывается в `.corrupt` (не затирает `.bak`), основной восстанавливается из `.bak`; если битые оба — `false` (пустое состояние), без исключений.
- `InventorySaveSystem`:
  - добавлен `Configure(...)` для рантайм-настройки (инвентарь, `WeaponManager`, список `ItemData`/`WeaponData`, путь сохранения);
  - `LoadInventory()` возвращает `bool` (найдено/загружено ли сохранение);
  - подписка на `Inventory.OnInventoryChanged` с дебаунсом 2 с в `Update`; принудительное сохранение на `OnApplicationQuit`, `OnApplicationPause(true)`, `OnApplicationFocus(false)`;
  - защита от записи до окончания загрузки (`ready`/`loading`), чтобы `OnApplicationFocus(false)` на старте не создал пустое сохранение и не отменил стартовый набор;
  - `DeleteSave`/`SaveExists` учитывают `.bak`/`.corrupt`.
- Новый каталог предметов для игрока: `ItemCatalog` + ассет `Assets/Resources/Items/ItemCatalog.asset` (все 51 уникальный `ItemData` из проекта). Рантайм берёт `allItems` из `Resources/Items/ItemCatalog`, не полагаясь на `FindObjectsOfTypeAll` в билде.
- Новый `AutoMapPersistenceBootstrap` (`[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`): только для `AutoMap`/`WorldBootstrap`, ждёт появления `Inventory`, находит `WeaponManager`/`WeaponSlotUI`, настраивает `InventorySaveSystem`, загружает сохранение; если сохранения нет — выдаёт стартовый набор и сохраняет. Сцена `AutoMap.unity` не редактировалась.
- `InventoryStarterKit`: `sword_item` ×1, `pill.healing.normal` ×2, `pill.qi.return.normal` ×2, `res.herb.mortal` ×3 (реальные `itemId` ассетов). Повторно не выдаётся, если сохранение загрузилось.
- `Inventory.ClearAllSlots()` теперь вызывает `EnsureInitialized()` — надёжная загрузка/тесты в EditMode.
- `CultivationBootstrap`: периодический `Persist()` каждые 20 с (`PeriodicPersistLogic` в `SubscribeStateCapture`) + `OnApplicationFocus(false)`. Респавн (`PlayerRespawnService`) снимок не перезагружает, конфликта с периодической записью нет.
- `CultivationStateCache`:
  - в `CultivationSnapshot` добавлено поле `version` (текущая v5), старые JSON без поля читаются и мигрируют;
  - добавлен резервный ключ `Cultivation.Save.v2.bak` (копируется только предыдущее валидное сохранение) и `Cultivation.Save.v2.corrupt` для повреждённого JSON; при ошибке чтения — предупреждение + попытка `.bak`, без тихого вайпа; основные ключи PlayerPrefs не менялись.
- Тесты: `Assets/Tests/EditMode/PersistenceTests.cs` (round-trip слотов/экипировки/оружия, чтение `.bak` при битом основном файле, битые оба файла, наличие стартовых ID в каталоге, одноразовый стартовый набор без дублирования при повторной загрузке, совместимость снимков культивации с версией и без).

**Проверка**: сборка 4 проектов — 0 ошибок.

---

## R1-3. Слоты техник 4–5, стартовая техника, экипировка оружия (C-04)

**Что сделано**
- `CultivationBootstrap`: порядок изменён — `SetupTechniqueOutput()` (создание/`Initialize` моста) выполняется до `CultivationStateCache.TryRestore(..., Bridge)` в обоих путях (`WireNewComponents`, `BindExistingComponents`), поэтому `RestoreAssignments` реально восстанавливает слоты 4–5.
- `CultivationStateCache`: добавлен флаг снимка `hasTechniqueSlots` (v5); сохранённые явные слоты (даже пустые) не перезаписываются автоназначением. `CultivationBootstrap.ShouldAutoAssignStarter(...)` — чистое правило, покрыто тестом.
- `CultivationAbilityBridge`: `ResolveRequiredWeapon` открыт как `internal`; добавлены `IsTechniqueCompatibleWithWeapon` и `SelectStarterTechnique` — стартовая техника выбирается только активная и совместимая с текущим оружием (с кулаками `sword_1` не назначается).
- Новый `PlayerWeaponEquipBridge` (Runtime): слушает `Inventory.OnItemEquipped/OnItemUnequipped` для слота `Weapon`, вызывает `WeaponManager.EquipWeapon(item.weaponData)` / `EquipUnarmed()`; `SyncFromEquipment()` синхронизирует оружие в руках с надетым предметом. Подключается в `AutoMapPersistenceBootstrap` на игрока до загрузки сохранения и синхронизируется после.
- `WeaponManager`: добавлен `EquipUnarmed()` и запоминание `fistsWeaponData`; в `EquipUnarmed` создаётся runtime-фолбэк кулаков, если `startingWeapon` не задан.
- `EquipmentSlotUI`: `Awake` находит `WeaponManager`, если ссылка не назначена; при снятии оружия без `unarmedWeapon` вызывает `WeaponManager.EquipUnarmed()` (вместо предупреждения).
- `AbilitySystem.IsWeaponCompatible`: ленивый поиск `WeaponManager` на том же объекте (устойчиво к порядку инициализации/EditMode-тестам).
- Тесты: `Assets/Tests/EditMode/TechniquePersistenceTests.cs` (восстановление слотов 4–5 через `TryRestore` после `Initialize` моста, выбор стартовой техники под оружие, правило автоназначения при сохранённых слотах, мост `Inventory` + `SwordItem` → меч → снятие → кулаки, доступность `sword_1` в `AbilitySystem` только с мечом).

**Проверка**: сборка 4 проектов — 0 ошибок.

---

## R1-4. Риск прорыва и дерево Дао (C-05, C-06)

**Что сделано**
- `CultivationSystem`:
  - штраф провала по умолчанию `experienceLossOnFail = 0.25` (25% текущего опыта ступени, не ниже 0), `ConfigureBreakthroughFailurePenalty`, `GetBreakthroughFailurePenaltyText()`;
  - новое событие `OnBreakthroughFailed` (реалм попытки), вызывается ровно один раз при провале; опыт списывается через `LoseExperiencePercent` (с `OnExperienceLost`);
  - детерминированный overload `internal TryBreakthrough(float roll)` для тестов, публичный использует `Random.value`;
  - успех по-прежнему вызывает только `OnBreakthroughSucceeded`, штраф провала не применяется.
- `CultivationConfig`: поле `breakthroughFailureExperienceLoss` (дефолт 0.25), добавлено в `CultivationConfig.asset`; применяется в `CultivationBootstrap`.
- `CultivationBootstrap.WireInventory`: подписка на `OnBreakthroughFailed`; при провале списывается по 1 материалу за каждый тег реалма, только если материал есть (`Inventory.RemoveItemsByTags`, отсутствующие не уходят в минус). Успех списывает материалы как раньше. Отписка в `OnDestroy`.
- `BreakthroughSequence.BuildMessage` и `BreakthroughUI` (старт/результат): явно показывают последствия провала («При провале: −25% опыта ступени и по 1 материалу за тег (если есть)»).
- Дерево Дао (`DaoSystem`):
  - уровень считается от заработанных очков (`GetPoints`), а не от свободных; трата в `TryUnlockTechnique` уровень не пересчитывает и не снижает; при `RestoreState` старые сейвы с потраченными очками мигрируют к уровню от заработанных;
  - `TryUnlockTechnique` и `GetUnlockBlockReason` проверяют `RequiredDaoLevel` и `RequiredRealmIndex` (`MeetsTreeRequirements`);
  - при пустых предпосылках для рангов 2–3 автоматически требуется хотя бы одна техника предыдущего яруса того же Дао (`FindMissingPrerequisiteId`);
  - `TechniqueData.UnlockCost`: для ассетов с дефолтной ценой 1 ранг 2 стоит 2, ранг 3 — 4 (явные цены/стартовые узлы сохраняются).
- `DaoTreeUI.BuildNode`: учитывает `MeetsTreeRequirements` и блокировку по предпосылкам/цене.
- Тесты: `Assets/Tests/EditMode/CultivationRulesTests.cs` (провал −25% и одно событие, успех без повторного штрафа, списание материалов при провале/успехе ровно по разу и только имеющихся, текст последствий, уровень Дао не падает после траты, требования уровня/реалма, цены/предпосылки рангов 2–3). Существующие `SkillSystemTests` учтены (формула уровня с `startingLevel=1`, `RestoreState` сохраняет переданный уровень).

**Проверка**: сборка 4 проектов — 0 ошибок.

---

## R1-5. Пауза/стек панелей, медитация и WorldDebugHUD (C-10, C-13)

**Что сделано**
- Новый `Assets/Scripts/UI/PauseStack.cs`:
  - чистый `PauseStack` (владельцы паузы: `Push`/`Remove`/`RemoveTop`/`Contains`/`Clear`, повторные вызовы идемпотентны);
  - `PauseCoordinator` — единая точка `Time.timeScale` для панелей: пауза держится, пока стек не пуст; возобновление только после последнего владельца и с учётом внешних пауз (`UiManager.IsOpen`, `InventoryPanelUI.IsOpen`).
- `CultivationUI`, `SkillListUI`, `DaoTreeUI`, `AlchemyPanelUI` переведены на `PauseCoordinator` (убраны локальные `pausedByUs` и безусловный `Time.timeScale = 1f`):
  - `OpenFromPanel` дочерних панелей тоже регистрирует владельца (родитель + ребёнок);
  - `CultivationUI.Close()` сначала закрывает дочерние `DaoTree`, `Skills`, `TechniqueList`;
  - `SkillListUI.Close()` закрывает дерево; `OnDestroy` освобождает владельца.
- `CultivationUIRoot`:
  - `Tab` закрывает только верхнюю панель (дерево/навыки/техники) и не переключает `CultivationPanel`, пока открыт дочерний оверлей; сценарий `Tab → Культивация → Техники → Tab` больше не оставляет игру идущей под оверлеем;
  - медитация по `B` использует `RequestManualStop()` (fallback-клавиша приведена к `B`, как в `InputActionDefinition`).
- `MeditationController.RequestManualStop()`: в безопасной зоне — мягкий `ExitMeditation()`, вне зоны — `Interrupt(Manual)` со штрафом (`ManualStopAppliesPenalty` — чистая функция). Используется в `CultivationUIRoot` (B), `CultivationUI` (кнопка), `MeditationScreenUI`, `MeditationUI`. Мягкий выход оставлен для смерти (`StopMeditationForDeath`), туториала, прорыва (`BreakthroughSequence`) и каста (`CultivationCastController`).
- `WorldDebugHUD`: по умолчанию скрыт (`_visible = false`), `Update`/`OnGUI` ничего не рисуют и не перехватывают ввод; переключение по `F9` (`ToggleVisibility`), `IsVisible` для теста. Сцена `AutoMap.unity` не редактировалась — `DebugHUD` остаётся в сцене, но невидим до F9.
- Тесты: `Assets/Tests/EditMode/UiPauseStackTests.cs` (пустой стек, родитель/ребёнок, закрытие родителя при открытом ребёнке, идемпотентность, `RemoveTop`, `PauseCoordinator`, правило `RequestManualStop`, скрытый по умолчанию HUD).

**Проверка**: сборка 4 проектов — 0 ошибок.

**Риски/что осталось**: легаси-панели (`UiManager`, `InventoryPanelUI`) по-прежнему управляют `Time.timeScale` сами (они учтены как внешняя пауза в `PauseCoordinator`, но не переведены в стек); `TutorialController` тоже сам сохраняет/восстанавливает `timeScale`. Полная миграция всех владельцев паузы — кандидат на следующий раунд.

---

## R1-7. Онбординг: авто-старт, сохранение обучения, честные тексты (C-11)

**Что сделано**
- Новый `TutorialPersistence` (`Assets/Scripts/Tutorial/TutorialPersistence.cs`) + `TutorialSaveState`: версия, `currentIndex`, `finished`, `dismissed`, массив `completed`; захват/JSON-сериализация/разбор с обратной совместимостью; чистые правила `ShouldAutoStart`, `HasProgress`, `RestoreProgress`; PlayerPrefs-ключи `dcod.tutorial.v1.done` и `dcod.tutorial.v1.progress`.
- `TutorialProgress`: добавлены `OpenAt(index, completedFlags)` и `CopyCompleted()` (существующий `Open()` не изменён).
- `TutorialController`:
  - авто-старт через `ScheduleAutoStart(delay)` / корутину (0.5–1 с, ждёт появления игрока до 5 с), только если `ShouldAutoStart` (обучение не закрыто и не завершено);
  - сохранение прогресса при отметке шага, переходах, закрытии (F3/крестик/кнопка) и завершении; закрытие/завершение выставляет флаг, чтобы повторно не навязывать;
  - повторное открытие кнопкой «Обучение» в паузе: незавершённое продолжается с сохранённого шага с отметками, завершённое — начинается заново (явное «пройти заново»).
- `TutorialBootstrap`: в сцене `AutoMap` планирует авто-старт (0.75 с) после установки хука паузы; в остальных сценах не запускается. `TutorialTests` (чистая логика) не затронуты.
- `TutorialContent`: честные тексты:
  - в первой карточке добавлена практическая цель «соберите траву и совершите первый прорыв» (и упоминание стартового набора);
  - «удерживайтесь 3 секунды» → «нажмите кнопку «Прорыв» и переживите 3 секунды» + описание штрафа провала (−25% опыта и по 1 материалу за тег);
  - убрано «если InventorySaveSystem подключена в сцене» — сохранение инвентаря теперь автоматическое;
  - печь/алтарь сформулированы как условные/цель («если они есть рядом», «когда она встретится в мире»), без обещания «уже доступно»; медитация уточнена (безопасная зона, штраф за ручную остановку вне зоны).
- Тесты: `Assets/Tests/EditMode/TutorialPersistenceTests.cs` (round-trip шага/отметок/завершения, закрытие не сбрасывает прогресс, правило авто-старта, повторный запуск после завершения, битый/старый JSON, тексты и цель первого шага).

**Проверка**: сборка 4 проектов — 0 ошибок; существующий `TutorialTests` остаётся валидным (заголовки/покрытие требований/первый шаг не менялись).

---

## Проверка сборки (финальная)

```
dotnet build DarkCrossroad.ThirdParty.csproj --nologo -v:q -p:BuildProjectReferences=false  -> 0 ошибок, 0 предупреждений
dotnet build DarkCrossroad.World.csproj      --nologo -v:q -p:BuildProjectReferences=false  -> 0 ошибок, 0 предупреждений
dotnet build DarkCrossroad.Runtime.csproj    --nologo -v:q -p:BuildProjectReferences=false  -> 0 ошибок, 1 предупреждение (существующее: PlayerController.comboQueued CS0414)
dotnet build DarkCrossroad.EditModeTests.csproj --nologo -v:q -p:BuildProjectReferences=false -> 0 ошибок, 0 предупреждений
```

Примечание: `.csproj` в проекте генерируемые и gitignored; локально в них добавлены все новые `.cs` для `dotnet build`. В git закоммичены `.cs` + `.meta` + ассет каталога; Unity при импорте сам перегенерирует проектные файлы. Тесты в Unity Test Runner не запускались (по правилам раунда — запускает оркестратор); проверена компиляция всех тестовых файлов.

## Риски и что осталось
- В Unity нужно проверить импорт нового `ItemCatalog.asset` и новых `.meta` (guid сгенерированы вручную), а также прогон EditMode-тестов (369 базовых + новые: `PersistenceTests`, `TechniquePersistenceTests`, `CultivationRulesTests`, `UiPauseStackTests`, `TutorialPersistenceTests`).
- `AutoMap.unity` и `.prefab` не изменялись; вся разводка сохранения, оружия и авто-старта обучения — runtime-бутстрапами.
- `WorldDebugHUD` скрывается в рантайме (объект в сцене остаётся активным, чтобы F9 мог его включить); при желании в следующем раунде можно вынести dev-only через `DEVELOPMENT_BUILD`/`UNITY_EDITOR`.
- Часть владельцев паузы (`UiManager`, `InventoryPanelUI`, `TutorialController`) не переведена на `PauseCoordinator` — учтены как внешняя пауза, но полная унификация стека пауз остаётся на потом.
- Провал прорыва расходует по 1 материалу за тег (если есть); это отражено в тексте UI. Если по геймдизайну расход материалов на провале не нужен — достаточно убрать вызов `ApplyFailureMaterialPenalty` в `CultivationBootstrap.HandleBreakthroughFailed`.
- Контент R1-2 (узлы добычи, печь, Алтарь, манекены) и R1-6 (удержание) не делались — следующие раунды.
