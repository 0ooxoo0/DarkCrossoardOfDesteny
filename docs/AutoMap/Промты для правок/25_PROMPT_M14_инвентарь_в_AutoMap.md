# M14 — инвентарь и лут в сцене `AutoMap`

> Скопировать целиком в новый чат DeepSeek с доступом к проекту.
>
> Инвентарь **уже полностью реализован** и работает в `Assets/Scenes/Game.unity`. Задача —
> не писать инвентарь, а правильно перенести его в процедурную сцену и связать с лутом.
> Промт 24 (рубка деревьев) опирается на этот.

---

Прочитай `Assets/PROJECT_CONTEXT.md`: §2 (сборки), §5 (правила кода), §8 (состав сцены
`AutoMap`), §10 (подводные камни).

## 0. Правила

1. Проверить состояние перед правкой: `file:line` — снимок на 30.11.2026.
2. **Не переписывать инвентарь.** `Inventory`, `InventoryUI`, `InventoryPanelUI`,
   `InventorySaveSystem`, `WorldLootService`, `WorldLootContainer`, `LootTable` — готовый код,
   его трогать нельзя, кроме случаев, прямо указанных в п. 3.4.
3. Не читать `Game.unity` (огромный). Ищи нужные объекты по имени через grep с контекстом.
4. Базовая линия: **247/247 EditMode**.

## 1. Диагноз: в `AutoMap` инвентаря нет вообще

| Факт | Где |
|---|---|
| Все классы инвентаря на месте и рабочие | `Assets/Scripts/Inventary/Script/` |
| `Inventory` — слоты, стаки, экипировка, события | `Inventory.cs:12, 44-52, 115` |
| `InventoryUI` требует `slotPrefab`, `slotParent`, `Inventory` | `InventoryUI.cs:11-19, 61-69` |
| Панель: `InventoryPanelUI`, переключатель: `InventoryPanelToggle` (клавиша `I`) | `Assets/Scripts/UI/InventoryPanelToggle.cs:10, 17` |
| Сохранение: `persistentDataPath/inventory_save.json` | `InventorySaveSystem.cs:59`; подхватывает `Inventory` через `FindFirstObjectByType` (`:42`) → порядок объектов не важен |
| Guard: без `InventoryPanelUI` пишет warning | `InventoryRuntimeGuard.cs:11-18` |
| В `Game.unity` есть всё: `InventoryRoot`, `InventoryCanvas`, `InventoryPanel`, `LootPanel`, `LootService`, `EventSystem` | `Game.unity:48599, 82722, 110607, 171391, 203023, 55670` |
| `InventoryCanvas` — **не префаб**, а собранная вручную иерархия (`881132012`, `m_CorrespondingSourceObject: 0`), `m_IsActive: 0` | `Game.unity:82709-82722` |
| В `AutoMap` — **ноль** вхождений GUID инвентаря; нет ни `Canvas`, ни `EventSystem` | проверено grep |
| `Player.prefab` содержит `LootViewArea`, `LootKeyboardController`, `PlayerHealth`, но **не** `Inventory` | `Assets/Player.prefab:5165, 5241-5326` |
| `WorldLootService` в `AutoMap` не подключён | 0 вхождений GUID |
| `WorldLootContainer` — готовый префаб | `Assets/Scripts/Inventary/Prefabs/WorldLootContainer.prefab` (guid `782bbd67f32769c458c764b2475b1c57`) |
| `Loot_Tree.asset` (`Wood_Spirit` 1–3, 100 %) уже есть | `Assets/Scripts/Inventary/Data/Loot/Loot_Tree.asset:15-20` |

## 2. Что сделать

### 2.1 Перенести иерархию UI

Перенести из `Game.unity` в `AutoMap.unity` **как есть** (сохраняя `fileID`-ссылки внутри
перенесённых объектов и `guid` скриптов):

- `EventSystem` (без него UI не реагирует на мышь);
- `InventoryCanvas` со всеми детьми (`InventoryPanel`, `LootPanel`, `CanvasScaler`,
  `GraphicRaycaster` и т. д.);
- `InventoryRoot` с компонентом `Inventory` (5×4 по умолчанию, `Inventory.cs:25-26`);
- `LootService` с `WorldLootService` и назначенным `containerPrefab` → `WorldLootContainer`;
- `InventoryPanelToggle` — на всегда активном корне (`InventoryPanelToggle.cs:6-8` прямо
  предупреждает: он должен висеть там, где не выключается вместе с панелью).

Практический путь — **не** руками править YAML: открыть `Game.unity` и `AutoMap.unity`
аддитивно в редакторе (`Open Scene Additive`), перетащить объекты, сохранить `AutoMap`.
Если делаешь через YAML — обязан проверить в редакторе, что ни одна ссылка не стала
`{fileID: 0}`. Способ запиши в отчёт.

### 2.2 Включить `Inventory` на игроке в `AutoMap`

Игрок в `AutoMap` — инстанс `Player.prefab` (`AutoMap.unity:122-185`), и `Inventory` в
префабе нет. Два варианта:

- **A (предпочтительно):** добавить `Inventory` компонентом **в сцену** `AutoMap` поверх
  инстанса (префаб не трогать). Тогда `Game.unity` не меняется вовсе;
- **B:** добавить в `Player.prefab`. Тогда инвентарь появится и в `Game.unity`, где он уже
  есть отдельным объектом → **дубль**. Не делать.

Выбрать A.

### 2.3 Проверить связность

После переноса в `AutoMap` должно быть ровно:

| Требование | Проверка |
|---|---|
| Один `EventSystem` | grep `EventSystem` = 1 |
| Один `Inventory` | grep `Inventory` компонентов = 1 |
| `InventoryUI.inventory` ссылается на этот `Inventory` | инспектор, не null |
| `InventoryUI.slotPrefab` = `InventorySlot.prefab`, `slotParent` = сетка | инспектор |
| `InventoryPanelUI` на панели, `InventoryPanelToggle.panel` = панель | инспектор |
| `WorldLootService.containerPrefab` = `WorldLootContainer.prefab` | инспектор |
| `LootKeyboardController`/`LootPointerController` на игроке ссылаются на существующие панели | инспектор |
| Ни одного `Missing (Mono Script)` | консоль + инспектор |

### 2.4 Лут должен падать в инвентарь

Проверить сквозной путь (он уже написан, но не проверен в `AutoMap`):

1. `HarvestableObject.Die()` → `DropLoot()` (`Assets/Scripts/Drop/HarvestableObject.cs:101-137`);
2. `LootTable.Roll` → `WorldLootService.Instance.TryDrop(item, qty, transform)` (`WorldLootService.cs:58`);
3. `WorldLootService` создаёт `WorldLootContainer` и **снапит к земле**
   (`SnapToGround` — `Physics.Raycast` вниз, `WorldLootService.cs:144-155`; `SnapToNavMesh` —
   безвредный no-op без NavMesh, `:158-166`, он **ничего не пишет в консоль**, править не надо).
   В `AutoMap` **нет коллайдеров террейна** (`PROJECT_CONTEXT` §4.20), поэтому `SnapToGround`
   **не найдёт землю** и вернёт точку как есть: контейнер повиснет в воздухе на высоте
   выброса и, что хуже, уйдёт под рельеф на склоне. Это **реальный дефект**, который надо
   починить здесь.
   Минимальная правка: если луч не попал **и** у сцены есть `WorldBootstrap` — взять высоту из
   `HeightField` (§4.5 — единственный источник высоты). Не тащить `DarkCrossroad.World` в
   `Assembly-CSharp`: `WorldBootstrap` и так в глобальной сборке, но если окажется, что нет —
   сделать ровно одно поле `public static Func<Vector3, float> GroundSampler` на
   `WorldLootService`, которое `WorldBootstrap` заполняет при старте. Это не архитектура,
   это одна строка связи.
   Проверка: на склоне контейнер стоит на земле, а не парит и не тонет.
4. Подбор: `LootKeyboardController` (клавиша взятия) → `LootPickupController` →
   `Inventory.AddItem`. Проверить, что предмет реально оказывается в слоте.
5. Сохранение: после подбора выйти из play mode, войти снова — предмет на месте
   (`inventory_save.json`).

### 2.5 Порядок выполнения

`InventorySaveSystem` ищет `Inventory` через `FindFirstObjectByType`, поэтому порядок не
критичен. Но `InventoryUI.Start` строит слоты и делает `Destroy` детей `slotParent`
(`InventoryUI.cs:46-82`) — это происходит один раз на старте сцены, до игрока не зависит.
Проверить, что панель **выключена на старте** (`m_IsActive: 0` у `InventoryCanvas`), иначе
`InventoryRuntimeGuard` даст warning.

## 3. Тесты

Полноценных EditMode-тестов на сцену нет, поэтому:

`Assets/Tests/EditMode/InventorySceneWiringTests.cs` (новый), минимум 4. Тест открывает
`Assets/Scenes/AutoMap.unity` как текст (путь через `AssetDatabase.LoadAssetAtPath` и
`File.ReadAllText`) и проверяет **факт наличия** компонентов по `guid` скриптов и по
`m_EditorClassIdentifier`:

1. В сцене есть `Assembly-CSharp::Inventory` (или его `m_Script` guid) ровно один раз.
2. Есть `InventoryPanelUI` и `InventoryPanelToggle`.
3. Есть `WorldLootService` с ненулевым `containerPrefab`.
4. Нет строки `m_Script: {fileID: 0}` (битые ссылки на скрипты).

Тест на текст сцены — единственный дешёвый способ поймать «забыли перетащить». Он не
проверяет поведение, и это надо честно написать в отчёте.

Плюс уже существующие тесты инвентаря (`Assets/Tests/EditMode/*Inventory*`) обязаны
остаться зелёными.

## 4. Чек-лист приёмки

- [ ] В `AutoMap` `I` открывает/закрывает инвентарь, сетка 5×4, слоты видны.
- [ ] Мышь наводится на слоты, тултип работает, drag-and-drop работает.
- [ ] Дерево срублено (промт 24) → на земле контейнер → подбор → предмет в слоте.
- [ ] `Wood_Spirit` стакается (1–3 за дерево, `MaxStack` соблюдён).
- [ ] После перезапуска play mode предметы на месте.
- [ ] На склоне контейнер лута стоит **на земле**, не парит и не тонет.
- [ ] Консоль чистая: ни одного `Missing`, ни одного warning от `InventoryRuntimeGuard`.
- [ ] В `Game.unity` диффа нет (`git diff --stat -- Assets/Scenes/Game.unity` пуст).
- [ ] 247 прежних + ≥4 новых тестов зелёные.

## 5. Формат ответа

1. Таблица «объект → откуда взят → куда положен».
2. Способ переноса (аддитивная сцена / YAML) и как проверял ссылки.
3. Скриншот открытого инвентаря в `AutoMap` с предметом (путь в `docs/AutoMap/`).
4. Изменение в чужом коде (`SnapToGround` / `GroundSampler`) — строками, с обоснованием,
   почему без него лут висит в воздухе.
5. Что не влезло: продажа, крафт, вес, экипировка через UI в `AutoMap` (если что-то из
   этого не работает — записать, не чинить).
