# Критик — Раунд 2: проверка Раунда 1 и уточнение плана на Раунд 2

Дата: 18.12.2026. Проверено по `git diff 4d1ef9a6..HEAD` (1f6d0ca5), коду, ассетам, тестам и сборке. Код игры не изменялся; создан только этот отчёт.

## Резюме и готовность к Раунду 2

- **Сборка:** `ThirdParty`, `World`, `Runtime`, `EditModeTests` — 0 ошибок; в `Runtime` одно старое предупреждение `CS0414` (`PlayerController.comboQueued`). По данным
  оркестратора Unity EditMode: **400/400 passed** (369 базовых + 31 новый).
- **Раунд 1 в целом честный:** R1-0, R1-4, R1-5, R1-7 закрыты по сути, есть реальные тесты и аккуратные правки; R1-1 и R1-3 работают, но имеют дыры/непокрытые края.
- **Критическая регрессия (S1):** комбинация «стартовый набор: 3 `herb.mortal`» + «провал прорыва списывает по 1 материалу за тег» + «R1-2 не сделан, других источников
  травы в AutoMap нет» даёт **софтлок**: каждый прорыв (успех или провал) съедает траву, а для выхода из 1-го реалма нужно 3 успеха подряд. Вероятность пройти без
  нехватки — `0.55^3 ≈ 16.6%`; ~83% новых игроков навсегда застревают. Это надо чинить первым действием Раунда 2.
- **R1-3 — Partial:** порядок восстановления слотов и мост оружия починены и покрыты тестами, но новый игрок в AutoMap начинает с кулаками, совместимой стартовой техники
  нет, `sword_1` не назначается и после экипировки меча (авто-назначение не повторяется), а `Capture` помечает пустые слоты как «сохранённые явно».
- **R1-1 — Partial (ядро работает):** `AutoMapPersistenceBootstrap`, `ItemCatalog` (51/51 предмет, проверено), атомарная запись `.tmp/.bak`, стартовый набор и
  периодический Persist — настоящие; но бутстрап не покрыт тестами, при отсутствии каталога существующее сохранение будет очищено, а `booted` не сбрасывается в
  `InitializeOnLoad`.
- **R1-2 (добыча/манекены/печь/Алтарь) и R1-6 (удержание) не начинались** — это ядро Раунда 2. R1-6 пока не имеет ни строки кода (`grep Retention` пуст).
- **Рекомендация:** разбить Раунд 2 на **2A (сначала, критично)** — снятие софтлока + R1-2; и **2B** — R1-6 (ядро → UI). Без 2A игра в AutoMap остаётся софтлокнутой, и
  удержание будет не на чем проверять.

## Статус находок Раунда 1

| ID | Статус | Доказательство и комментарий |
|---|---|---|
| C-01 | **Partial (ядро Fixed)** | `AutoMapPersistenceBootstrap.cs:23-131`, `InventorySaveStorage.cs:17-147`, `ItemCatalog.asset` (51 ItemData), `InventoryStarterKit.cs:22-64`, `CultivationBootstrap.cs:54,89-92,617-645`, `CultivationStateCache.cs:8-10,57-58,167-221`. Работает: атомарная запись/`.bak`/`.corrupt`, дебаунс, стартовый набор один раз, периодический Persist 20 с, версия снимка и `.bak` в PlayerPrefs. Замечания: бутстрап не тестируется; при пустом каталоге `LoadInventory` всё равно очистит инвентарь (N-03); `booted` не сбрасывается в `InitializeOnLoad`; тест бэкапа культивации не написан. |
| C-02 | **Not fixed (ухудшено)** | R1-2 был вне рамок; стартовый набор (`InventoryStarterKit.cs:22-28`) содержит 3 `res.herb.mortal`, но теперь провал тоже списывает материал (`CultivationBootstrap.cs:530-556`), а успех — как раньше (`:521-528`). В AutoMap по-прежнему нет источников материалов. Итог — софтлок N-01. |
| C-03 | **Not fixed** | R1-2 не делался; в `AutoMap` нет врагов/узлов/`WorldLootService`, животные без коллайдеров; план — R2-2/R2-3. |
| C-04 | **Partial** | Порядок `SetupTechniqueOutput → TryRestore(..., Bridge)` исправлен (`CultivationBootstrap.cs:184-198,230-248`), `RestoreAssignments` вызывается (`CultivationStateCache.cs:149`), `PlayerWeaponEquipBridge.cs:21-104` реально вооружает меч/кулаки, `EquipmentSlotUI.Awake` находит `WeaponManager`, тесты `TechniquePersistenceTests` не тавтологичны. Но: (1) при старте с кулаками `SelectStarterTechnique` возвращает null (`CultivationAbilityBridge.cs:403-419`), а повторной попытки после экипировки меча нет — слот 4 остаётся без техники Дао; (2) `Capture` ставит `hasTechniqueSlots = true` даже при пустом мосте (`CultivationStateCache.cs:128-133`), после чего авто-назначение уже не срабатывает; (3) стартовый `SwordItem` лежит в сумке, но не надет. См. N-02. |
| C-05 | **Fixed (с побочным софтлоком)** | `CultivationSystem.cs:36,287-322` (−25% опыта через `LoseExperiencePercent`, `OnBreakthroughFailed`), `CultivationBootstrap.cs:530-556`, текст в `BreakthroughSequence.cs:136-141`, `BreakthroughUI.cs:107-157`. Тесты `CultivationRulesTests` проверяют опыт, одно событие, материалы, текст. Побочный эффект — N-01. |
| C-06 | **Fixed** | `DaoSystem.cs:264-266` (уровень от заработанных), `:275-332` (проверка уровня/реалма и предпосылок, откат траты при ошибке), `:475-505` (миграция старых сейвов), `TechniqueData.cs:131-147` (цены рангов 2–3), `DaoTreeUI.cs:267-271`. Тесты `CultivationRulesTests` и `SkillSystemTests` зелёные. Мелочь: `GetPointsIntoLevel` всё ещё от свободных очков — UI-бар может показывать «9/10» при уровне 2 (косметика). |
| C-07 | **Not fixed** | Печи и Алтаря в AutoMap нет; 3 рецепта (`portableAllowed: 0`) и 3 Дао недостижимы — план R2-3. |
| C-08 | **Not fixed** | Удержания нет (`grep Retention` пуст); план R2-4/R2-5/R2-6. |
| C-09 | **Not fixed** | Вне рамок Раунда 1; темп не менялся. |
| C-10 | **Fixed** | `PauseStack.cs:8-108` (`PauseStack` + `PauseCoordinator`), панели переведены (`CultivationUI.cs:356-386`, `SkillListUI.cs:275-300`, `DaoTreeUI.cs:144-189`, `AlchemyPanelUI.cs:136-195`), Tab закрывает только верхнюю (`CultivationUIRoot.cs:153-163`), `UiPauseStackTests` осмысленны. Остаточный риск: `UiManager`, `InventoryPanelUI`, `TutorialController` всё ещё сами пишут `timeScale` (`TutorialController.cs:133-137` ставит `1f` при открытии) — учтено как внешняя пауза, но не унифицировано. |
| C-11 | **Fixed** | `TutorialPersistence.cs:19-144`, `TutorialController.cs:81-110,127-146,160-233`, `TutorialBootstrap.cs:49` (авто-старт только AutoMap, 0.75 с), тексты `TutorialContent.cs` исправлены (цель первого шага, 3 с прорыва и штраф, сохранение инвентаря, условные печь/Алтарь). Тесты `TutorialPersistenceTests` проверяют round-trip/авто-старт/повтор; интеграция контроллера не покрыта (см. тестовые пробелы). |
| C-12 | **Partial** | Добавлено 31 осмысленных pure/EditMode-теста, но нет тестов на `AutoMapPersistenceBootstrap`, `TutorialController`-авто-старт, реальные панели/поток `Tab→Техники`; боевые тесты по-прежнему на `Game.unity`; `ItemCatalog_ContainsAllStarterItems` проверяет `>=20` вместо 51 (фактически 51/51). |
| C-13 | **Fixed** | `WorldDebugHUD.cs:50-77,230-234`: скрыт по умолчанию, F9 включает, `OnGUI`/`Update` не работают и не перехватывают ввод; тест `UiPauseStackTests.cs:137-153`. Сцена не тронута — безопасно. |
| C-14 | **Not fixed** | Вне рамок Раунда 1; `AbilityBarUI.cs:86-113`, `AbilitySlotUI.cs:166-211,279-300`, `AbilitySystem.cs:412` без изменений. |
| C-15 | **Not fixed** | Вне рамок Раунда 1; стартовая магия/`useRequiredDao: 0` не менялись. |

## Новые находки и регрессии Раунда 1

### N-01 [S1] Софтлок прорыва в AutoMap после включения штрафа материалами
- **Суть:** успех списывает 1 материал за каждый тег реалма (`CultivationBootstrap.cs:521-528,540-547`), провал — тоже (`:530-537,550-557`). В стартовом наборе только 3
  `res.herb.mortal` (`InventoryStarterKit.cs:22-28`). Для перехода из «Смертного тела» в «Очищение Ци» нужно 3 повышения ступени (3 материала), каждое с шансом 55%
  (`Realm_1` `baseBreakthroughChance: 0.55`); при провале материал тоже исчезает. Других источников `herb.mortal` в AutoMap нет (R1-2 не сделан: ни узлов, ни врагов, ни
  `WorldLootService`).
- **Последствие:** пройти 1-й реалм без нехватки можно только при 3 успехах подряд (`0.55³ ≈ 16.6%`); ~83% новых игроков после 1–3 попыток навсегда застрянут на «Не
  хватает материалов для прорыва». Даже одно успешное повышение с последующим провалом съедает 2 из 3 трав, и шансов дойти до конца почти не остаётся.
- **Исправление (R2-1, первым):** до появления возобновляемых источников (R2-2) отключить списание материалов при провале (оставить только −25% опыта; вынести в
  `CultivationConfig` флаг/долю с дефолтом 0 и обновить текст UI/тесты). Решение, оставлять ли расход материалов при провале после R2-2 — за пользователем (см. раздел
  решений). В R2-2 гарантировать возобновляемые растения `herb.mortal` рядом со стартом.

### N-02 [S2] Новый игрок в AutoMap не получает стартовую технику Дао; пустой мост блокирует авто-назначение навсегда
- **Доказательство:** в AutoMap стартовое оружие — кулаки (`Player.prefab:5127`, `Fists.asset:18`); `InventoryStarterKit.cs:22-28` кладёт `sword_item` в сумку, но не
  экипирует; `AutoMapPersistenceBootstrap.cs:114-130` синхронизирует экипировку, но не надевает меч. `CultivationBootstrap.cs:278-285` вызывает
  `FindStarterTechnique(requireWeaponCompatibility: true)` → `SelectStarterTechnique(available, WeaponType.Fists)` (`:326-340`, `CultivationAbilityBridge.cs:403-419`): в
  активном пути Меча только `sword_1` (Active, требует Sword) и `sword_2`/`sword_3` (Block/Aura), совместимых Active нет → null. При экипировке меча позже никто не
  повторяет авто-назначение. Более того, `CultivationStateCache.Capture` при каждом сохранении с непустым `bridge` ставит `snapshot.hasTechniqueSlots = true`
  (`CultivationStateCache.cs:128-133`) даже при нуле назначений; после первого Persist (20 с или выход) `ShouldAutoAssignStarter(0, restored=true, hasSavedSlots=true)`
  возвращает false (`CultivationBootstrap.cs:292-312`) — авто-назначение больше не сработает никогда.
- **Последствие:** первый запуск не даёт техники в слоте 4 (вместо `sword_1` там остаётся чужая способность или пусто); после экипировки меча игрок должен вручную искать
  экран «Техники»; ломается замысел комментария `CultivationBootstrap` «первая активная техника сразу попадает в слот 4» и шаг обучения «Способности 1–5».
- **Исправление (R2-1):** в `InventoryStarterKit.Apply`/бутстрапе сразу экипировать `SwordItem` в слот `Weapon` (тогда до `WireNewComponents` меч уже в руках,
  `SelectStarterTechnique` выберет `sword_1`); в `CultivationStateCache.Capture` ставить `hasTechniqueSlots` только если есть непустой id или флаг уже был true; добавить
  тесты: стартовый набор → `WeaponManager.CurrentWeapon.type == Sword`, `sword_1` в слоте 4; `Capture` с пустым мостом не блокирует авто-назначение.

### N-03 [S2] `AutoMapPersistenceBootstrap`: потеря инвентаря при отсутствии каталога, нестабильный static-флаг, непокрытый сценарий
- **Доказательство:** `AutoMapPersistenceBootstrap.cs:77-89` при `catalog == null`/пустом списке продолжает работу с `items = []`; `:102,122` вызывает `LoadInventory()`,
  а `InventorySaveSystem.cs:278` при найденном сохранении делает `inventory.ClearAllSlots()` и не находит ни одного `itemId` (`:285-293`) — существующий инвентарь
  обнуляется. `booted` (`AutoMapPersistenceBootstrap.cs:18,33,44-46`) не сбрасывается в `InitializeOnLoad` (риск при отключённой перезагрузке домена). Также
  `RestoreWeapon` (`InventorySaveSystem.cs:334-348`) вооружает оружие из старого сохранения, но следующий `SyncFromEquipment` (`AutoMapPersistenceBootstrap.cs:130`)
  видит пустой слот `Weapon` и заменяет его кулаками.
- **Исправление (R2-1):** если `ItemCatalog` отсутствует/пуст — не вызывать `LoadInventory` и не перезаписывать сохранение, а логировать ошибку; сбрасывать
  `booted=false` в `InitializeOnLoad`; при загрузке старого сохранения с `equippedWeaponId` синхронизировать слот `Equipment` до `SyncFromEquipment` (или не перетирать).
  Покрыть `ItemCatalog` тестом на все 51 `ItemData` и стаб-тестом загрузки.

### N-04 [S3] Остаточные владельцы `Time.timeScale` вне `PauseCoordinator`
- **Доказательство:** `TutorialController.cs:133-137` при `OpenTutorial()` сохраняет `savedTimeScale` и принудительно ставит `Time.timeScale = 1f`, если было `<=0`;
  `UiManager.cs:62,82` и `InventoryPanelUI.cs:157,311` по-прежнему пишут `timeScale` напрямую. Сценарий: панель/пауза через `PauseCoordinator` + авто-старт туториала
  (0.75 с) или открытие обучения поверх другой паузы → возможен `timeScale=1` под открытым оверлеем/неверное восстановление. В Раунде 1 это осознанно оставлено, но для
  R2-5 (новая панель удержания) риск актуален.
- **Исправление:** в R2-5 панель «Знамения» использовать только `PauseCoordinator` + `GameMenuController.OpenPanel/NotifyClosed`; по возможности в
  `TutorialController.OpenTutorial` не ставить `1f`, если `PauseCoordinator.IsPaused` (или уважать владельца), либо явно закрывать чужие панели перед стартом. Полную
  унификацию легаси-панелей — в Round 3.

### N-05 [S3] Тестовые пробелы (не тавтология, но нет интеграции)
- **Доказательство:** `PersistenceTests.cs` проверяет `InventorySaveStorage` и ручной `StarterKit.Apply`, но не `AutoMapPersistenceBootstrap` и не
  `CultivationStateCache.SaveToPrefs/LoadFromPrefs` (только `TryParseSnapshot`, `:189-229`); `TechniquePersistenceTests.cs` проверяет `SelectStarterTechnique` и мост, но
  не полный путь нового игрока с кулаками; `UiPauseStackTests.cs` — только pure-классы, не сценарий `CultivationUIRoot`; `TutorialPersistenceTests.cs` — только
  pure-сериализацию, не `TutorialController`-авто-старт; `ItemCatalog_ContainsAllStarterItems` (`PersistenceTests.cs:123`) проверяет `>=20` (фактически 51).
- **Исправление:** добавить в R2-1/R2-5 тесты на стартовый путь (экипировка меча + слот 4), каталог = все `ItemData`, сценарные тесты презентера панели удержания; не
  ослаблять существующие.

## Оценка тестов Раунда 1

- **Сильные:** `CultivationRulesTests` реально проверяют −25% опыта, единственное событие `OnBreakthroughFailed`, расход материалов ровно один раз, текст последствий,
  неизменность уровня Дао при трате, требования уровня/реалма и цены рангов; `TechniquePersistenceTests` — реальное восстановление слотов 4–5 через `TryRestore`, работу
  моста с настоящими `Inventory`/`WeaponManager`/`SwordItem` и доступность `sword_1` только с мечом; `PersistenceTests` — round-trip, подмену `.bak` при битом основном
  файле и `.corrupt`, одноразовость набора.
- **Слабые:** нет покрытия runtime-бутстрапов и порядка инициализации (именно там N-02/N-03), нет теста бэкапа культивации, нет теста нового игрока целиком;
  `ItemCatalog` проверяется выборочно. Это не отменяет полезности тестов, но объясняет, почему софтлок и N-02 прошли.

## План Раунда 2

### Разбиение: 2A (критично, первым) и 2B (удержание)

- **2A — сначала:** R2-1 (софтлок + автоэкипировка/слот 4 + устойчивость сохранения), затем R2-2 (R1-2a: узлы, добыча, манекены, все материалы) и R2-3 (R1-2b: печь,
  Алтарь, рецепты, тексты). После 2A игра в AutoMap проходима и проверяема; это предпосылка для честной проверки удержания.
- **2B — после 2A:** R2-4 (R1-6a: ядро «Знамение Небес» — state/store/config/омены/задания/серия/магазин/хуки/тесты), R2-5 (R1-6b: UI-чип, панель «Сегодня»/«Лавка»,
  кнопка в паузе, интеграция пауз/ввода).
- **Если время ограничено:** обязательно закрыть R2-1 + R2-2 + R2-3 (2A), затем R2-4; R2-5 можно начинать только после зелёных pure-тестов R2-4. Опциональное усиление
  (R2-6, недельные цели/ротация) — только после закрытия R1-6 MVP.
- **Общие правила:** новые `.cs` — в `<Compile Include>` `DarkCrossroad.Runtime.csproj` / `DarkCrossroad.EditModeTests.csproj` и с `.meta`; после задач — 4 команды
  `dotnet build` (0 ошибок, старое предупреждение `CS0414` в Runtime допустимо); Unity-тесты запускает оркестратор; `.unity`-сцену не править — только runtime-бутстрапы;
  стиль — глобальный namespace, русские комментарии/UI-тексты, `CultivationUIFactory`.

### R2-1 (2A, S1, первым): снять софтлок прорыва, починить стартовый меч/слот 4 и устойчивость сохранения
- **Файлы:** `Assets/Scripts/Cultivation/Runtime/CultivationBootstrap.cs`, `CultivationConfig.cs`, `Assets/Resources/Cultivation/CultivationConfig.asset`,
  `CultivationStateCache.cs`, `Assets/Scripts/Inventary/Script/Json/InventoryStarterKit.cs`, `AutoMapPersistenceBootstrap.cs`, `InventorySaveSystem.cs`, тесты
  `CultivationRulesTests.cs`, `TechniquePersistenceTests.cs`, `PersistenceTests.cs`.
- **Что сделать:**
  1. В `CultivationConfig`/ассет добавить настройку расхода материалов при провале (например, `breakthroughFailureMaterialPenalty` int/bool, дефолт **0/выкл**); в
  `CultivationBootstrap.HandleBreakthroughFailed` вызывать `ApplyFailureMaterialPenalty` только если включено. Текст `GetBreakthroughFailurePenaltyText()` в
  `CultivationSystem`/`BreakthroughUI`/`BreakthroughSequence` приводить в соответствие с настройкой (при выкл: «При провале: −25% опыта ступени»). Обновить
  `CultivationRulesTests` (статические helper-тесты можно оставить, но добавить тест, что при дефолтном конфиге провал не списывает материалы и с 3 травами после провала
  можно повторить попытку).
  2. В `InventoryStarterKit.Apply` (или сразу после в `AutoMapPersistenceBootstrap` до `SyncFromEquipment`) экипировать `sword_item` в `EquipmentSlotType.Weapon` через
  `Inventory.TryEquip` после добавления (найти индекс слота с `sword_item`); проверить, что `SyncFromEquipment` вооружает меч до
  `CultivationBootstrap.WireNewComponents`. Тогда `ResolveCurrentWeaponType` вернёт `Sword`, `SelectStarterTechnique` выберет `sword_1`, и слот 4 заполнится.
  3. В `CultivationStateCache.Capture` выставлять `hasTechniqueSlots` только если `snapshot.hasTechniqueSlots` уже true или в `ids` есть непустой id; не помечать пустой
  мост как «явно сохранённые слоты».
  4. `AutoMapPersistenceBootstrap`: при `ItemCatalog == null` или `Items.Count == 0` — не вызывать `LoadInventory`/не перезаписывать сейв (логировать ошибку и
  завершить); в `InitializeOnLoad` сбрасывать `booted = false` перед `TryBoot()`. В `LoadInventory`/бутстрапе не перетирать восстановленное из `equippedWeaponId` оружие
  пустым `Equipment`-слотом (например, если в слоте `Weapon` пусто, а `RestoreWeapon` вооружил — не вызывать `EquipUnarmed`, либо синхронизировать слот из сохранения).
  5. Тесты: каталог содержит все `ItemData` (51, проверка по `AssetDatabase.FindAssets("t:ItemData")` или явный список ID); `StarterKit.Apply` экипирует `sword_item`
  (Inventory + WeaponManager + PlayerWeaponEquipBridge); новый игрок (симуляция: starter kit → bridge → cultivation bootstrap helper/`SelectStarterTechnique`) получает
  `sword_1` в слоте 4; `Capture` с пустым мостом не блокирует `ShouldAutoAssignStarter`; при дефолтном конфиге провал не тратит материалы.
- **Приёмка:** в AutoMap новый игрок видит меч в руках и `sword_1` в слоте 4; после 1–2 провалов прорыва (при 3 травах) трава не исчезает, теряется только 25% опыта;
  перезапуск не дублирует набор и сохраняет инвентарь/слоты; старые сейвы читаются.
- **Проверка:** 4 × `dotnet build ...`; Unity EditMode: `PersistenceTests`, `TechniquePersistenceTests`, `CultivationRulesTests`, `SkillSystemTests`.

### R2-2 (2A, S1/S2): R1-2a — ресурсные узлы, добыча, манекены и все источники материалов в AutoMap
- **Файлы:** новый `Assets/Scripts/Drop/AutoMapWorldContentBootstrap.cs` (или `WorldContent/AutoMapGatheringBootstrap.cs`), новый
  `Assets/Resources/Retention`-независимый конфиг `Assets/Resources/Cultivation/WorldResourceConfig.asset`, правки `Assets/Scripts/Drop/HarvestableObject.cs`,
  `Assets/Scripts/CombatSystem/EnemyHealth.cs`, `Assets/Scripts/Inventary/Script/World/WorldLootService.cs`, `Assets/Scripts/Inventary/Data/Loot/Loot_*.asset`, новый
  `Assets/Tests/EditMode/AutoMapGatheringTests.cs`.
- **Что сделать:**
  1. Конфиг в `Resources` с ссылками на `Loot_Plant/Rock/Tree/Enemy/Animal`, префаб `Assets/Scripts/Inventary/Prefabs/WorldLootContainer.prefab` и (опционально)
  визуальные префабы узлов/манекенов — ссылки из `Resources` гарантируют включение в билд (не полагаться на `FindObjectsOfTypeAll`).
  2. Добавить `Configure(...)`/свойства в `HarvestableObject` (`resourceType`, `objectLevel`, `maxHealth`, `lootTable`), `EnemyHealth` (`lootTable`, `experienceReward`,
  `destroyOnDeath`, `destroyDelay`), `WorldLootService` (`containerPrefab`); создавать `WorldLootService` в AutoMap (иначе `HarvestableObject` уходит в `DropManager` без
  таблиц, а `EnemyHealth` теряет лут).
  3. Таблицы: покрыть **все** `requiredMaterials` реалмов (`herb.mortal`, `herb.spirit`, `ore.jade`, `core.beast`, `essence.golden`) и ингредиенты рецептов
  (`res.meat.raw` для `Recipe_Healing`, `herb/spirit/ore/core/essence`). Сейчас `core.beast` нет ни в одной таблице, `ore.jade` — 10% в `Loot_Rock`, `herb.spirit` — 20%
  в `Loot_Plant`, `essence.golden` — 5% в `Loot_Enemy`; поднять шансы/добавить гарантированные дропы в `Loot_Plant/Rock/Enemy` (например, `core.beast` в `Loot_Enemy`,
  `meat.raw` в `Loot_Enemy`, `herb.spirit` и `ore.jade` — гарантированно/≥50% с профильных узлов).
  4. `AutoMapWorldContentBootstrap` (`[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, только AutoMap/`WorldBootstrap.Active != null`, порядок выполнения до
  `CultivationBootstrap`, например `[DefaultExecutionOrder(-95)]`): на `HeightField` расставить вокруг старта (8–25 м, с проверкой воды/склона) детерминированные узлы —
  не менее 3 растений с `herb.mortal`, 2 с `herb.spirit`, 2 камня с `ore.jade`, 1 дерево, 3 учебных манекена (`EnemyHealth` + коллайдер + `Loot_Enemy`); у каждого узла
  коллайдер и простая визуальная заглушка (примитив с отключённым коллайдером/материалом). Спавнер отслеживает уничтожение и **возобновляет** узлы/манекены через 45–90 с
  (или поддерживает минимальное число живых), чтобы материалы не были конечными (закрывает N-01 после отмены штрафа).
  5. Учесть, что животные без коллайдеров (`AnimalAI.cs:52-73`) и остаются фоном; `Meat_Raw` брать из `Loot_Enemy`/манекенов (или иного явного источника), а не из
  животных, пока охота на них не переработана.
- **Приёмка:** EditMode-тест проверяет: все теги `requiredMaterials` всех `Realm_*.asset` и ингредиенты всех 5 рецептов (`Resources/Cultivation/Alchemy/Recipe_*.asset`)
  покрыты таблицами из `WorldResourceConfig`; конфиг не пуст, `containerPrefab`/таблицы не null; тест конфигурации `HarvestableObject`/`EnemyHealth`/`WorldLootService`.
  В Unity (оркестратор/ручная проверка): у старта растут/лежат узлы, их можно разбить ударом/магией; манекен убивается, появляется контейнер лута, `R`/`E` подбирают
  предметы; через ~1 мин узлы/манекены возвращаются; неудачные прорывы больше не приводят к нехватке `herb.mortal`.
- **Проверка:** 4 × `dotnet build ...`; `AutoMapGatheringTests` + существующие.

### R2-3 (2A, S2): R1-2b — алхимическая печь, Алтарь, все 5 рецептов и честные тексты
- **Файлы:** `Assets/Scripts/Drop/AutoMapWorldContentBootstrap.cs` (или отдельный `AutoMapStationBootstrap.cs`), при необходимости `AlchemyStation.cs`/`Altar.cs`
  (публичная настройка без правки сцены), `Tutorial/TutorialContent.cs`, `TutorialPersistenceTests.cs`, новый `Assets/Tests/EditMode/AutoMapStationsTests.cs`.
- **Что сделать:**
  1. В рантайм-бутстрапе создать рядом со стартом (≈3–5 м, на земле) `AlchemyStation` (без обязательных ссылок: `AlchemyStation.cs:29-38` сам находит игрока, а
  `ResolveRecipes` берёт все рецепты из `CultivationConfig`, если список пуст — проверить) и `Altar` (AddComponent создаёт триггер и kinematic Rigidbody в `Awake`,
  `Altar.cs:43-50,151+`; после добавления увеличить `BoxCollider` до ~3×2×3, добавить визуальную заглушку без коллайдера). Бутстрап должен выполниться до
  `CultivationBootstrap.WireRespawn` (`CultivationBootstrap.cs:429-435` ищет первый `Altar` в сцене): создать объекты в `Start` с order < -90 (например, -95) или в
  `Awake` до корутины `BootRoutine`.
  2. Проверить, что с созданным Алтарём: `DaoSystem.SetNearAltar(true)` при входе в триггер → в панели культивации доступна смена Дао (`canSwitchAnywhere:0` больше не
  блокирует у старта), `MeditationZone` даёт безопасную ×2-зону; `PlayerRespawnService` после смерти возвращает к Алтарю (а не на место смерти); `Altar` E открывает
  панель культивации.
  3. Проверить все 5 рецептов: у печи открывается полное окно (`OpenForStation`), все ингредиенты доступны из R2-2 (включая `Meat_Raw`); `Recipe_Healing`/`QiReturn`
  доступны и в походном крафте.
  4. Обновить `TutorialContent.cs`: убрать условные «если они есть рядом»/«когда она встретится в мире» (теперь печь и Алтарь есть у старта), согласовать упоминание
  безопасной зоны и цены провала (если в R2-1 штраф материалов выключен — текст без «по 1 материалу за тег»). Обновить проверяющие строки в `TutorialPersistenceTests`
  при необходимости; `TutorialTests` не ослаблять.
- **Приёмка:** EditMode-тест: для каждого `AlchemyRecipe` из `CultivationConfig.alchemyRecipes` все ингредиенты присутствуют в таблицах R2-2 (или стартовом наборе),
  конфиг содержит все 5 рецептов; тест чистого позиционирования/конфигурации станций. В Unity: у старта видна печь, `E` открывает полное окно алхимии со всеми 5
  рецептами; у Алтаря `E` открывает культивацию, смена Дао работает, медитация в зоне даёт ×2, после смерти игрок возрождается у Алтаря.
- **Проверка:** 4 × `dotnet build ...`; `AutoMapGatheringTests`, `AutoMapStationsTests`, `TutorialTests`, `TutorialPersistenceTests`.

### R2-4 (2B, S2): R1-6a — ядро удержания «Знамение Небес»
- **Файлы:** новые `Assets/Scripts/Retention/RetentionState.cs`, `RetentionOmen.cs`, `RetentionConfig.cs`, `RetentionStore.cs`, `RetentionService.cs`,
  `Assets/Resources/Retention/RetentionConfig.asset`, правки `MeditationController.cs` (внешние множители), `AlchemyService.cs` (`ExternalSuccessBonus`),
  `CultivationUIRoot.cs` (при необходимости `IsInputBlocked`), `Assets/Tests/EditMode/RetentionTests.cs`, `RetentionAssetTests.cs`.
- **Что сделать (числа и правила — как в CRITIC_ROUND_1 §E, с уточнениями):**
  1. `RetentionState` (чистый C#, `version = 1`): дата — локальный `yyyy-MM-dd`; детерминированный омен через FNV-1a(`dayKey + ":" + seed`) % 4; 4 омена: «Час Ясного
  Неба» (+20% опыта Ци медитации), «Час Тихого Дао» (+20% очков Дао медитации), «Час Прозрения» (+25% Прозрения в медитации), «Час Небесной Печи» (+0.10 к шансу алхимии,
  кламп `MaxChance`); перековка за 20 камней 1 раз/день (следующий омен детерминированно). Часовой откат (`today < lastSeenDayKey`) не даёт повторных наград/сбросов.
  2. Задания дня (4, сброс в 00:00, прогресс с капом): 60 с медитации → 8 камней; 8 успешных применений способностей (`AbilitySystem.OnAbilityActivated`) → 8; +120 опыта
  Ци (дельта `CultivationSystem.OnExperienceQiChanged`, отрицательные дельты при прорыве игнорировать) → 10; 1 варка (`AlchemyService.OnCrafted`, успех/провал) → 12;
  «Печать дня» при 4/4 → +12 (кнопка «Забрать всё»). Итого 50 камней/день.
  3. Серия «Непрерывность Пути»: при входе в новый день `lastSeen == вчера` → `streak+1`, разрыв → `streak=1`, тот же день → без изменений; авто-начисление по циклу 1–7:
  **5, 5, 8, 8, 12, 12, 25** (далее цикл), 1 раз/день.
  4. Магазин «Лавка Скитальца Дао» (покупка через `Inventory.AddItem` с проверкой места/камней/лимита; при успехе — сохранить retention и принудительно
  `AutoMapPersistenceBootstrap.Instance?.SaveSystem?.SaveInventory()`): 8 базовых товаров (`pill.qi.return.normal` 10×3/д, `pill.healing.normal` 12×3/д,
  `res.herb.mortal`×2 6×3/д, `res.herb.spirit` 16×2/д, `res.ore.jade` 20×2/д, `res.core.beast` 28×2/д, `res.essence.golden` 35×1/д, `pill.enlightenment.normal` 30×1/д),
  семена `seed_fire`/`seed_body`/`seed_thunder` по 120 (1 раз на сохранение), перековка 20×1/д. Все эти `itemId` уже есть в `ItemCatalog` (51/51 проверено) — сохранения
  покупок восстановятся. `RetentionConfig` в `Resources/Retention` с ссылками на `ItemData` (ресурсы гарантируют включение в билд), ценами/целями/наградами.
  5. `RetentionStore`: `Application.persistentDataPath/retention_save.json`, атомарная запись `.tmp` → `File.Replace`/`.bak` (по образцу `InventorySaveStorage`), чтение
  основного → `.bak`, битый JSON не роняет игру; сохранять на забор/покупку/завершение задания/смену
  дня/`OnApplicationQuit`/`OnApplicationPause`/`OnApplicationFocus(false)`.
  6. `RetentionService` (`[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, только AutoMap/`WorldBootstrap.Active != null`, order после persistence, например -70):
  подождать `CultivationBootstrap.Instance` с `Cultivation != null` (корутина до 5 с), подписаться на события `MeditationController` (секунды медитации накапливать в
  `Update` по `Time.deltaTime`, пока `IsMeditating`), `AbilitySystem.OnAbilityActivated`, `CultivationSystem.OnExperienceQiChanged`, `AlchemyService.OnCrafted`;
  выставлять `ExternalXpMultiplier/ExternalDaoMultiplier/ExternalComprehensionMultiplier` в `MeditationController.TickRoutine` (`:332,333,349`) и `ExternalSuccessBonus`
  в `AlchemyService.ComputeChance` (`:46-62`), сбрасывать в `OnDisable/OnDestroy`; проверять смену даты раз в 30 с; события `OnChanged` для UI; методы
  `TryClaimTask/TryClaimSeal/TryBuy/TryReroll` должны работать и для EditMode-тестов с переданным `Inventory` или чистым `RetentionState`.
- **Приёмка:** `RetentionTests`: same day не дублирует; новый день сбрасывает задания/омен; серия растёт/сбрасывается при пропуске; откат часов безопасен; омен
  детерминирован и перековка тратит 20 и не чаще 1/день; прогресс заданий капается, награды/печать выдаются один раз; недостаток камней/места/лимит не списывают камни и
  не выдают предмет; покупка добавляет предмет в `Inventory`; `RetentionAssetTests`: конфиг и все 12+ товаров/цены/цели валидны, каждый `itemId` есть в `ItemCatalog`. В
  Unity: 60 с медитации/8 кастов/+120 XP/1 варка заполняют задания, «Забрать» начисляет камни, после перезапуска камни/серия/прогресс и омен на месте; «Час Ясного Неба»
  повышает опыт медитации.
- **Проверка:** 4 × `dotnet build ...`; `RetentionTests`, `RetentionAssetTests` (+ существующие).

### R2-5 (2B, S2): R1-6b — UI «Знамение Небес», HUD-чип, кнопка в паузе
- **Файлы:** новые `Assets/Scripts/Retention/UI/RetentionPanelUI.cs`, `RetentionHudChipUI.cs`, `RetentionPauseMenuHook.cs` (+ `RetentionPanelModel.cs` для
  pure-тестируемой логики), правки `CultivationUIRoot.cs`/`GameMenuController.cs` при необходимости, `Assets/Tests/EditMode/RetentionUiTests.cs`.
- **Что сделать:**
  1. `RetentionHudChipUI`: runtime-панель под существующим Canvas через `CultivationUIFactory` (тёмная панель + золотая рамка, `CreatePanel/CreateText/AddGoldBorder`),
  якорь **top-right ниже миникарты** (миникарта `WorldMapOverlay` занимает ~200×200 px в правом верхнем углу, смещение ~(-12, -224), размер ~360×72); строки «Знамение:
  <название> · до 23:59» и «Духовные камни: N · Серия: K дн.». Обновлять по событию `OnChanged` и раз в 30 с, без аллокаций каждый кадр; в бою курсор захвачен, поэтому
  чип информационный (не требовать клика).
  2. `RetentionPanelUI`: модальная панель ~1000×650, затемнение с `raycastTarget`, вкладки «Сегодня» и «Лавка»; «Сегодня» — карточка омена (название, описание, эффект,
  таймер), 4 строки заданий с прогресс-барами (`CreateBar`), кнопки «Забрать»/«Забрать всё», блок «Печать дня», 7 меток серии; «Лавка» — сетка товаров (название, цена,
  остаток лимита, «Купить»), счётчик камней, строка причины при нехватке камней/мест; обновление только по событиям/вкладкам, не в `Update` каждый кадр. Вход/выход:
  `PauseCoordinator.Acquire("RetentionPanelUI")` / `Release` (не писать `Time.timeScale` вручную!), `GameMenuController.Instance?.OpenPanel(gameObject)` /
  `NotifyClosed(gameObject)` для стека Esc, `OnDestroy` освобождает владельца; при закрытии вернуть курсор штатным `NotifyClosed` (как у существующих панелей).
  **Обязательно** добавить состояние панели в `CultivationUIRoot.IsInputBlocked` (или общий `RetentionService.IsPanelOpen`), иначе при открытой панели B/Tab могут
  запустить медитацию/культивацию под оверлеем (timeScale=0 сам по себе не блокирует `CultivationUIRoot.Update`).
  3. `RetentionPauseMenuHook`: по образцу `TutorialPauseMenuHook` клонировать кнопку «Обучение»/«Инвентарь» в `PauseMenu/Кнопки`, назвать «Знамения», разместить без
  наложения на кнопки обучения/инвентаря (после `hook.Install` или ниже по вертикали; проверить, что `TutorialPauseMenuHook.ResetPauseMenu` не скрывает её — она внутри
  `Кнопки`), по клику закрыть паузу (`UiManager ui = FindFirstObjectByType<UiManager>(); if (ui != null && ui.IsOpen) ui.CloseUI();`) и открыть панель. Защита от дубля
  при повторном `Install`.
  4. `RetentionPanelModel` (чистый C#): форматирование строк омена/таймера/заданий/цены/лимита/кнопок доступности (камни, место, лимит) — покрыть `RetentionUiTests`;
  UI-класс только строит и обновляет элементы по модели.
- **Приёмка:** EditMode-тесты модели: корректные подписи/таймер/прогресс/доступность кнопок при разных состояниях (недостаточно камней, лимит исчерпан, задание
  готово/забрано, все 4 → печать); в Unity: из паузы кнопка «Знамения» открывает панель, мир на паузе (`timeScale=0`), Esc закрывает и возвращает `timeScale=1` только
  после последнего владельца; вкладка «Лавка» покупает товар, списывает камни, кладёт предмет в инвентарь (виден после открытия инвентаря/перезапуска); HUD-чип виден
  справа под миникартой, не перекрывает хотбар, показывает омен/камни/серию; B/Tab под панелью не запускают медитацию/культивацию; после перезапуска панель и чип
  показывают сохранённые значения.
- **Проверка:** 4 × `dotnet build ...`; `RetentionUiTests`, `RetentionTests`, `RetentionAssetTests`, `UiPauseStackTests`.

### R2-6 (опционально, 2B+, усиление удержания — только после MVP R2-4/R2-5)
- Недельные «Испытания Луны» (3 цели: 600 с медитации → 25, 40 кастов → 25, 3 варки → 30 камней; сброс в понедельник 00:00 локального времени, вкладка «Путь» в
  `RetentionPanelUI`), ротация 3 ежедневных товаров + 1 недельный редкий (например, `pill.breakthrough.veins` 90, 1/нед), офлайн-сводка при возврате («Пока вас не было:
  знамение дня…»), тост о смене омена/серии. Не менять базовые числа R2-4 без плейтеста; покрыть `RetentionTests` (сброс недели, лимиты, ротация детерминирована датой).

## Не делать / нужно решение пользователя

- **Не делать в Раунде 2:** баланс темпа культивации, стартовую магию/`useRequiredDao`, перевод боевых тестов с `Game.unity` на `AutoMap`, оптимизацию
  `AbilityBarUI`/`MeditationController` (это Round 3); мобильное приложение/бэкенд; новые валюты (кроме Духовных камней); ручные правки `AutoMap.unity` (только
  runtime-бутстрапы); pay-to-win/реальные покупки/лутбоксы; удаление существующих тестов/сцен.
- **Решить пользователю:** (1) оставлять ли списание материалов при **провале** прорыва после R2-2 (рекомендация: оставить только −25% опыта, а материалы списывать лишь
  за успешный прорыв — так меньше фрустрации; переключатель в `CultivationConfig` всё равно сделать); (2) автоэкипировать ли стартовый `SwordItem` (рекомендация: да —
  тогда `sword_1` сразу в слоте 4, обучение и бой понятны); (3) финальные названия/цены Лавки и набор семян (в отчёте предложены «Знамение Небес», «Духовные камни»,
  «Лавка Скитальца Дао»); (4) нужен ли хоткей открытия панели «Знамения» помимо кнопки в паузе (потребует обновления `InputActionRegistry.asset` и ребинд-UI) — в MVP
  достаточно кнопки в паузе + HUD-чипа; (5) недельные цели/ротацию (R2-6) — сейчас или следующим раундом.
