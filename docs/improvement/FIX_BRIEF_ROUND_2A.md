# Бриф Исправлятеля — Раунд 2A: «Мир и проходимость AutoMap»

Основано на `docs/improvement/CRITIC_ROUND_2.md` (разделы N-01..N-05, R2-1..R2-3). Цель 2A — снять софтлок, сделать `AutoMap` реально проходимым и наполненным базовыми активностями (добыча, манекены, печь, Алтарь, все материалы). Удержание «Знамение Небес» — следующий шаг (2B), в этом раунде не начинать.

**Решения оркестратора по открытым вопросам (приняты, не блокируемся):**
1. Списание материалов при **провале** прорыва — по умолчанию **выключить** (оставить только −25% опыта ступени; материалы — только за успешный прорыв). Переключатель в `CultivationConfig` сделать (дефолт = выкл), чтобы можно было включить позже.
2. Стартовый `SwordItem` — **автоэкипировать** в слот оружия при выдаче стартового набора (новый игрок сразу с мечом и `sword_1` в слоте 4).
3. Названия/цены для 2B берем из отчёта Критика («Знамение Небес», «Духовные камни», «Лавка Скитальца Дао»); сейчас их не реализуем.
4. Хоткей для «Знамений» в MVP не нужен (кнопка в паузе + HUD-чип).
5. Недельные цели/ротация (R2-6) — после MVP 2B, если останется время/в следующем раунде.

Общие правила — `docs/improvement/00_CONTEXT.md`. Ключевое:
- Рабочая папка `D:\.Programm\UnitySave\DarkCrossoardOfDesteny`; только она. Никаких GUI/desktop/браузера/Unity Editor GUI; Unity MCP не вызывай (Unity-тесты запустит оркестратор после раунда). Проверка — 4 × `dotnet build` (ThirdParty, World, Runtime, EditModeTests; 0 ошибок; старое предупреждение `CS0414` в Runtime допустимо).
- `EnableDefaultItems=false`: каждый новый `.cs` добавляй в `<Compile Include="...">` `DarkCrossroad.Runtime.csproj` / `DarkCrossroad.EditModeTests.csproj`; создавай `.meta` по образцу (guid — случайные 32 hex; для папок тоже можно, но Unity сам создаст при импорте — не страшно, если папка без .meta, оркестратор закоммитит). Для новых `.asset` — корректный YAML + `.meta` (как `ItemCatalog.asset`, который успешно импортировался).
- Сцену `AutoMap.unity` и префабы **не редактировать** — всё через runtime-бутстрапы (`[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, `DefaultExecutionOrder`, только для AutoMap/`WorldBootstrap.Active != null`) и ресурсы в `Resources/`.
- Коммиты атомарные, conventional commits на русском, без push; перед коммитом `git status`. В конце: `docs/improvement/FIXER_ROUND_2A_REPORT.md` (по задачам: статус, файлы, коммиты, как проверено, риски) и обнови `docs/improvement/STATE.md`, закоммить `docs(...)`.
- Важно: после изменений в Unity-специфичных местах оркестратор прогонит EditMode-тесты в Unity; пиши тесты так, чтобы они реально проверяли поведение (pure-логика + EditMode-объекты где уместно), и не ослабляй существующие.

---

## R2-1 (первым, S1): снять софтлок прорыва, починить стартовый меч/слот 4 и устойчивость сохранения

Подробности — `CRITIC_ROUND_2.md` §N-01, N-02, N-03, R2-1.

Сделать:
1. **Материальный штраф провала выключить по умолчанию.** В `CultivationConfig` (+ `CultivationConfig.asset`) добавить настройку (например, `breakthroughFailureMaterialPenalty: bool = false` или int-долю = 0). В `CultivationBootstrap.HandleBreakthroughFailed` вызывать `ApplyFailureMaterialPenalty` только при включённой настройке. Текст последствий (`CultivationSystem.GetBreakthroughFailurePenaltyText`, `BreakthroughSequence`, `BreakthroughUI`) должен соответствовать настройке: при выкл — «При провале: −25% опыта ступени» (без материала); при вкл — как было. Обновить `CultivationRulesTests`: при дефолтном конфиге провал не списывает материалы (3 травы остаются, повторная попытка возможна), опыт −25% и событие один раз; проверить и включённый режим (если легко).
2. **Автоэкипировка стартового меча.** В `InventoryStarterKit.Apply` / `AutoMapPersistenceBootstrap`: после выдачи `sword_item` экипировать его в `EquipmentSlotType.Weapon` (через `Inventory.TryEquip`/существующий API — найди предмет в слоте) **до** `SyncFromEquipment` и до `CultivationBootstrap.WireNewComponents`, чтобы `WeaponManager` уже держал меч и `SelectStarterTechnique` выбрал `sword_1` в слот 4. Убедись, что для существующих сохранений (без меча в слоте, но с `equippedWeaponId`/старым форматом) логика не ломается.
3. **`hasTechniqueSlots` в `CultivationStateCache.Capture`:** ставить `true` только если `snapshot.hasTechniqueSlots` уже был `true` или в `ids` есть непустой id; пустой мост не должен навсегда блокировать авто-назначение. Сохрани совместимость со старыми снимками.
4. **`AutoMapPersistenceBootstrap`:**
   - если `ItemCatalog` отсутствует/пуст (`catalog == null` или `Items.Count == 0`) — **не** вызывать `LoadInventory`, не перезаписывать существующее сохранение, залогировать ошибку и выйти; текущий инвентарь не очищать;
   - сбрасывать `booted = false` в `InitializeOnLoad` (защита от отключённой перезагрузки домена);
   - при загрузке старого сохранения с `equippedWeaponId` не перетирать восстановленное оружие пустым `Equipment`-слотом (синхронизировать слот/не вызывать `EquipUnarmed` если оружие уже восстановлено из `RestoreWeapon`).
5. **Тесты:**
   - каталог `ItemCatalog` содержит все `ItemData` (проверь фактическое число, 51; можно через `AssetDatabase.FindAssets("t:ItemData")` в EditMode или явный список ID) — не ослабляй до `>=20`;
   - `StarterKit.Apply` → `Inventory` + `WeaponManager` + `PlayerWeaponEquipBridge`: `sword_item` экипирован, `CurrentWeapon.type == Sword`;
   - сценарий нового игрока: стартовый набор → мост → `SelectStarterTechnique`/хелпер выбора → `sword_1` в слоте 4;
   - `Capture` с пустым мостом (`ids` пустые) не выставляет `hasTechniqueSlots=true` и `ShouldAutoAssignStarter` не блокируется;
   - при дефолтном конфиге провал прорыва не тратит материалы.
   Существующие `PersistenceTests`, `TechniquePersistenceTests`, `CultivationRulesTests`, `SkillSystemTests` должны оставаться зелёными логически.

Приёмка: в AutoMap новый игрок с мечом и `sword_1` в слоте 4; провал прорыва не съедает траву (только −25% опыта); перезапуск не дублирует набор и сохраняет инвентарь/слоты; старые сохранения читаются.

---

## R2-2 (S1/S2): R1-2a — ресурсные узлы, добыча, манекены и все источники материалов в AutoMap

Подробности — `CRITIC_ROUND_2.md` §R2-2.

Сделать:
1. **Конфиг в `Resources`.** Новый `WorldResourceConfig` (ScriptableObject) + `.asset`, например `Assets/Resources/Cultivation/WorldResourceConfig.asset` (или иная папка в Resources — главное грузить через `Resources.Load`): ссылки на `Loot_Plant`, `Loot_Rock`, `Loot_Tree`, `Loot_Enemy` (и при необходимости `Loot_Animal`), префаб `WorldLootContainer` (`Assets/Scripts/Inventary/Prefabs/WorldLootContainer.prefab`), ссылки на префабы/визуальные заглушки (если префабов узлов нет — бутстрап создаёт примитивы кодом, но конфиг должен содержать таблицы лута и контейнер). Убедись, что ссылки реально валидны (YAML с GUID из `.meta` таблиц/префаба; оркестратор проверит импорт/тесты в Unity).
2. **Публичная настройка компонентов:**
   - `HarvestableObject`: `Configure(...)`/свойства для `resourceType`, `objectLevel`, `maxHealth`, `lootTable` (+ при необходимости `lootTable` fallback);
   - `EnemyHealth`: `Configure(lootTable, experienceReward, destroyOnDeath, destroyDelay)` или аналог, чтобы рантайм-манекен давал лут/опыт при смерти;
   - `WorldLootService`: `Configure(containerPrefab)`/создание экземпляра в AutoMap, чтобы `HarvestableObject`/`EnemyHealth` не уходили в `DropManager` без таблиц. Проверь, как `WorldLootService.Instance` ищется в `WorldLootContainer`/`LootPanelUI`.
3. **Таблицы лута.** Покрыть **все** `requiredMaterials` всех `Realm_*.asset` (`herb.mortal`, `herb.spirit`, `ore.jade`, `core.beast`, `essence.golden`) и ингредиенты всех рецептов (`res.meat.raw` для `Recipe_Healing`, травы/руда/ядро/эссенция и т.д.). Сейчас `core.beast` нет ни в одной таблице, `ore.jade` 10% в `Loot_Rock`, `herb.spirit` 20% в `Loot_Plant`, `essence.golden` 5% в `Loot_Enemy` — подними шансы/добавь гарантированные дропы так, чтобы материалы реально добывались за разумное время (например, `core.beast` в `Loot_Enemy`, `meat.raw` в `Loot_Enemy`/манекенах, `herb.spirit` и `ore.jade` гарантированно/≥50% с профильных узлов).
4. **`AutoMapWorldContentBootstrap`** (`[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, только AutoMap/`WorldBootstrap.Active != null`, порядок раньше `CultivationBootstrap`/`AutoMapPersistenceBootstrap` — например `[DefaultExecutionOrder(-95)]`):
   - найти `HeightField`/точку старта игрока (проверь, как `PlayerRespawnService`/`WorldBootstrap` определяют старт; используй безопасные проверки воды/склона);
   - расставить детерминированные узлы вокруг старта (8–25 м): не менее 3 растений с `herb.mortal`, 2 с `herb.spirit`, 2 камня с `ore.jade`, 1 дерево; 3 учебных манекена (`EnemyHealth` + коллайдер + `Loot_Enemy`) — с простой визуальной заглушкой (примитив с отключённым коллайдером/материалом; коллайдер на корне/дочернем объекте для попаданий `CombatHitbox`/`HarvestableObject`);
   - узлы и манекены должны быть **возобновляемыми**: отслеживать уничтожение и респавнить через 45–90 с (или поддерживать минимальное число живых), чтобы материалы не были конечными;
   - предусмотреть, что животные без коллайдеров — не источник мяса; `Meat_Raw` брать из `Loot_Enemy`/манекенов.
   - Позиционирование/конфиг спавна вынеси в чистую тестируемую функцию/класс (без зависимости от сцены), чтобы EditMode-тест мог проверить состав и координаты.
5. **Тесты (`AutoMapGatheringTests.cs`):**
   - все теги `requiredMaterials` всех `Realm_*.asset` и все ингредиенты всех 5 рецептов (`Resources/Cultivation/Alchemy/Recipe_*.asset` / `CultivationConfig.alchemyRecipes`) покрыты таблицами из `WorldResourceConfig`;
   - конфиг не пуст, `containerPrefab`/таблицы не null, ссылки на `WorldLootService`/компоненты конфигурируемы;
   - проверка чистого планировщика спавна/возобновления (детерминизм, количество узлов/манекенов, дистанции, исключение воды/склонов если применимо).
   - Учти: тесты EditMode не должны зависеть от `AutoMap` сцены/запуска play mode; можно использовать `ScriptableObject.CreateInstance`, `Resources.Load` (в EditMode работает после импорта).

Приёмка: в AutoMap у старта есть узлы и манекены; их можно бить/собирать; появляется лут; материалы всех рецептов/прорывов доступны; узлы/манекены возвращаются.

---

## R2-3 (S2): R1-2b — алхимическая печь, Алтарь, все 5 рецептов и честные тексты

Подробности — `CRITIC_ROUND_2.md` §R2-3.

Сделать:
1. **Рантайм-создание станций у старта (3–5 м, на земле):**
   - `AlchemyStation` (AddComponent; без обязательных ссылок — проверь `AlchemyStation.cs:29-38` и `ResolveRecipes`: если список пуст, берёт все рецепты из `CultivationConfig`; при необходимости добавь публичную настройку/фолбэк);
   - `Altar` (AddComponent; `Awake` создаёт триггер/kinematic Rigidbody; после добавления настрой `BoxCollider` ~3×2×3; добавь визуальную заглушку без коллайдера). Бутстрап должен выполниться **до** `CultivationBootstrap.WireRespawn` (создать объекты в `Awake`/`Start` с order < -90, например -95, или раньше, чем `CultivationBootstrap` ищет первый `Altar` в сцене).
   - Проверь, что `Altar`/`AlchemyStation` не конфликтуют с уже существующими объектами в AutoMap (их там нет) и что при отсутствии игрока/сцены бутстрап безопасно завершается.
2. **Проверить интеграцию:**
   - с Алтарём `DaoSystem.SetNearAltar(true)` при входе в триггер → смена Дао в панели культивации работает при `canSwitchAnywhere:0`; `MeditationZone` даёт безопасную ×2-зону; `PlayerRespawnService` после смерти возвращает к Алтарю; `E` у Алтаря открывает культивацию;
   - у печи `E` открывает полное окно алхимии (`OpenForStation`) со всеми 5 рецептами; все ингредиенты доступны из R2-2 (включая `Meat_Raw`); походные `Healing`/`QiReturn` остаются доступны.
3. **Обновить тексты `TutorialContent`:** убрать условные «если они есть рядом»/«когда она встретится в мире» (печь и Алтарь теперь у старта); согласовать упоминание безопасной зоны и штрафа провала (в R2-1 штраф материалов выключен — текст без «по 1 материалу за тег»). Обнови проверяющие строки в `TutorialPersistenceTests`, если они проверяли старые формулировки; `TutorialTests` не ослабляй.
4. **Тесты (`AutoMapStationsTests.cs`):**
   - для каждого `AlchemyRecipe` из `CultivationConfig.alchemyRecipes` все ингредиенты присутствуют в таблицах R2-2 (или стартовом наборе);
   - конфиг/бутстрап содержит все 5 рецептов (проверь фактическое число/ID) и точки станций; чистая логика позиционирования станций (дистанция от старта, не в воде/на склоне — если применимо);
   - тест текстов туториала на актуальность (печь/Алтарь у старта, нет упоминания включённого материального штрафа).

Приёмка: в AutoMap у старта печь и Алтарь; `E` открывает полное окно алхимии (5 рецептов) и культивацию; смена Дао/безопасная зона ×2/респавн у Алтаря работают; тексты туториала честные.

---

## Порядок и отчёт
1. Прочитай `00_CONTEXT.md`, `CRITIC_ROUND_2.md` (N-01..N-05, R2-1..R2-3), `FIXER_ROUND_1_REPORT.md` при необходимости.
2. Выполняй R2-1 → R2-2 → R2-3, после каждой задачи сборка + коммит; не уходи в 2B/удержание и не делай внераундовых изменений.
3. Если деталь в коде отличается от отчёта Критика — доверяй коду, опиши расхождение в отчёте, сделай безопасный вариант.
4. В конце — `FIXER_ROUND_2A_REPORT.md` + обновление `STATE.md`, коммит `docs(...)`. Верни краткое резюме: статусы, коммиты, сборка, риски/что осталось.
