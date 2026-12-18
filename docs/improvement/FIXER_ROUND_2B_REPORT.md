# Отчёт Исправлятеля — Раунд 2B: «Знамение Небес» (MVP удержания)

Дата: 18.12.2026. Ветка: текущая (без push). Сцена `AutoMap.unity` и префабы не редактировались — всё через runtime-бутстрап/фабрики и `Resources`.

## Итог по задачам

| Задача | Статус | Коммит |
|---|---|---|
| R2-4. Ядро удержания «Знамение Небес» (модель, сохранение, сервис, хуки, тесты) | Done | `dfd73d32` |
| R2-5. UI: панель, HUD-чип, кнопка в паузе, pure-модель и тесты | Done | `cd358d6c` |
| R2-6. Недельные «Испытания Луны» и вкладка «Путь» | Done (в объёме недельных целей; ротация/офлайн-сводка/тост не делались — опциональные части) | `eb4fcc4a` |
| Документация (`FIXER_ROUND_2B_REPORT.md`, `STATE.md`) | Done | отдельный `docs(...)` |

---

## R2-4. Ядро удержания «Знамение Небес»

**Что сделано**
- `Assets/Scripts/Retention/RetentionOmen.cs`: `RetentionOmenDefinition` и `RetentionOmens` — 4 омена:
  - 0 «Час Ясного Неба» — опыт Ци в медитации ×1.20;
  - 1 «Час Тихого Дао» — очки Дао в медитации ×1.20;
  - 2 «Час Прозрения» — Прозрение в медитации ×1.25;
  - 3 «Час Небесной Печи» — шанс алхимии +0.10.
  - Детерминированный `FNV1a32` (по UTF-8) от `dayKey + ":" + seed`, `ComputeOmenId(...) % 4`; перековка `(omenId + 1 + seed % 3) % 4` (без сейв-скама).
- `Assets/Scripts/Retention/RetentionState.cs`: чистая модель без сцены (дата передаётся `dayKey` строкой `yyyy-MM-dd`):
  - `RetentionSaveData` (version 1): `seed`, `dayKey`, `lastSeenDayKey`, `stones`, `streak`, `omenDayKey`, `omenId`, `omenRerolledToday`, `taskProgress[4]`, `taskClaimed[4]`, `daySealClaimed`, `streakClaimedToday`, `weekKey`, `weeklyProgress[3]`, `weeklyClaimed[3]`, `shopDailyBought` (список `id:count`), `weeklyRareBought`, `daoSeedBought[3]` + безопасный `clockRollbackDetected`;
  - `Refresh(todayKey)`: новый день сбрасывает задания/магазин/перековку, считает серию (`вчера → +1`, разрыв → 1, первый день → 1), авто-начисляет награду серии по циклу `5,5,8,8,12,12,25` один раз/день, пересчитывает омен; тот же день — без сбросов/повторов; откат часов (`today < dayKey`) не сбрасывает прогресс и не начисляет награды, выставляет `IsClockRollbackDetected`; при смене ISO-недели сбрасывает недельные поля;
  - события `RegisterMeditationSeconds`, `RegisterAbilityCast`, `RegisterXpDelta` (отрицательные игнорируются), `RegisterCraft` — прогресс капается целью; `TryClaimTask`, `TryClaimSeal` (4/4 → +12), `TryClaimAllReady`;
  - магазин: `GetRemainingLimit`, `GetBuyBlockReason` (камни/лимит/место/нет инвентаря), `TryBuy` (атомарно: проверка → `Inventory.AddItem` → списание камней; при любой неудаче ничего не списывается/не выдаётся);
  - `TryRerollOmen` (20 камней, 1 раз/день), `CanRerollOmen`; свойства множителей `XpMultiplier`, `DaoMultiplier`, `ComprehensionMultiplier`, `AlchemyBonus` (1/0 при неактивном омене).
- `Assets/Scripts/Retention/RetentionConfig.cs` + `Assets/Resources/Retention/RetentionConfig.asset`:
  - `defaultSeed`, `rerollCost = 20`, `daySealReward = 12`, 4 задания (`meditate_60` 60→8, `cast_8` 8→8, `xp_120` 120→10, `brew_1` 1→12), 12 товаров лавки: 8 базовых (`qi_return` 10×3/д, `healing` 12×3/д, `herb_mortal` ×2 6×3/д, `herb_spirit` 16×2/д, `ore_jade` 20×2/д, `core_beast` 28×2/д, `essence_golden` 35×1/д, `enlightenment` 30×1/д), 3 семени (`seed_fire`/`seed_body`/`seed_thunder` 120, 1 раз на сохранение), `breakthrough_veins` 90×1/нед (недельный редкий); ссылки на `ItemData` в ассете + fallback `CreateDefault()` с `ResolveMissingItems(ItemCatalog)`; `weekKey` ISO-неделя;
  - все GUID товаров проверены по ассетам/`.meta`, в каталоге `ItemCatalog` (51/51) присутствуют.
- `Assets/Scripts/Retention/RetentionStore.cs`: `retention_save.json`, атомарная запись через общий `InventorySaveStorage.Write` (`.tmp` → `File.Replace`/`.bak` с fallback), чтение основной → `.bak` с восстановлением основного и `.corrupt` для битого; битый JSON не роняет игру; `LoadOrCreate`, `Save`, `Load`, `DeleteSave`.
- `Assets/Scripts/Retention/RetentionService.cs`: `[DefaultExecutionOrder(-70)]`, `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, только AutoMap/`WorldBootstrap.Active`; ждёт `CultivationBootstrap.Instance` с `Cultivation`; загружает конфиг (fallback с предупреждением), резолвит предметы, `RetentionStore.LoadOrCreate`, подписывается на `CultivationSystem.OnExperienceQiChanged` (дельта, отрицательные игнорируются), `AbilitySystem.OnAbilityActivated`, `AlchemyService.OnCrafted` (при позднем появлении переподписывается в `Update`); копит секунды медитации в `Update` пока `IsMeditating`; раз в 30 с проверяет смену даты (`RefreshNow`) и обновляет множители; выставляет/сбрасывает `ExternalXpMultiplier/ExternalDaoMultiplier/ExternalComprehensionMultiplier` в `MeditationController` и `ExternalSuccessBonus` в `AlchemyService`; сохраняет при завершении задач/заборе/покупке/перековке/смене дня/выходе/паузе/потере фокуса (прогресс — с троттлингом 1 с); действия `TryClaimTask`, `TryClaimAllReady`, `TryClaimSeal`, `TryClaimWeekly`, `TryRerollOmen`, `TryBuy(entryId, inventory = null)` (после покупки принудительно `AutoMapPersistenceBootstrap.Instance.SaveSystem.SaveInventory()`), `LastActionReason`, событие `OnChanged`, `OpenPanel/ClosePanel/IsPanelOpen`.
- `MeditationController`: добавлены `ExternalXpMultiplier`, `ExternalDaoMultiplier`, `ExternalComprehensionMultiplier` (дефолт 1, кламп ≥0), применены в `TickRoutine` и `ExperiencePerSecond`/`DaoPointsPerSecond`.
- `AlchemyService`: добавлен `ExternalSuccessBonus` (дефолт 0, кламп ≥0), аддитивно в `ComputeChance` перед клампом к `[MinChance, MaxChance]`; существующие формулы не менялись.
- `Inventory`: `GetFreeSpace` и `GetSlotCount` теперь вызывают `EnsureInitialized()` — безопасно для EditMode-тестов и раннего UI (не меняет поведение после `Awake`).
- Тесты:
  - `Assets/Tests/EditMode/RetentionTests.cs`: same day без повторов; consecutive/gap серия; откат часов; детерминизм омена (FNV контрольные значения); перековка (20 камней, 1/день, недостаточно камней); кап прогресса/однократный забор; печать дня и «Забрать всё» (50 камней/день); магазин — недостаточно камней/места, дневные/недельные/одноразовые лимиты, выдача в `Inventory`; `weekKey`/ISO-неделя и сброс в понедельник; недельный прогресс/награды; множители омена и свойства `MeditationController`; `RetentionStore` round-trip и fallback `.bak`.
  - `Assets/Tests/EditMode/RetentionAssetTests.cs`: загрузка `RetentionConfig` из `Resources`, 4 задания (уникальные ID, цели/награды, сумма 50), серия, 12 товаров (уникальные ID, непустые `ItemData`, `itemId` совпадает с ассетом, цены/лимиты, ожидаемые цены/типы лимитов), все `itemId` есть в `ItemCatalog`; проверка `CreateDefault()`.

**Проверка**: сборка Runtime/EditModeTests — 0 ошибок (1 старое предупреждение `CS0414` в Runtime).

---

## R2-5. UI «Знамение Небес», HUD-чип, кнопка в паузе

**Что сделано**
- `Assets/Scripts/Retention/UI/RetentionPanelModel.cs`: чистая модель форматирования:
  - `FormatHudOmenLine`, `FormatHudStonesLine`, `FormatResetCountdown` («до HH:mm» до полуночи), `FormatStreakLine`, `GetStreakCycleDay`/`IsStreakDayMarked`, `FormatClockWarning`;
  - `BuildTaskRows` (Title/Progress/Target/Progress01/ProgressText/RewardText/State InProgress|Ready|Claimed/ButtonLabel/CanClaim);
  - `FormatSealProgress`, `FormatSealButtonLabel`, `FormatSealReason`, `IsClaimAllEnabled`;
  - `FormatRerollButton`, `FormatRerollReason`;
  - `BuildShopRows` (Title/Price/Quantity/Limit/Remaining/CanBuy/Reason/ButtonLabel), `FormatStonesLine`; `TabToday = "Сегодня"`, `TabShop = "Лавка"`, `TabPath = "Путь"`.
- `Assets/Scripts/Retention/UI/RetentionHudChipUI.cs`: runtime-чип через `CultivationUIFactory` (тёмная панель + золотая рамка, `360×72`, top-right `(-12, -224)` — под миникартой 200×200), строки «Знамение: <название> · до HH:mm» и «Духовные камни: N · Серия: K дн.»; обновление по `OnChanged` и раз в 30 с, без аллокаций в `Update`; `raycastTarget=false` (не перехватывает ввод).
- `Assets/Scripts/Retention/UI/RetentionPanelUI.cs`: модальная панель `1000×650` с затемнением (`raycastTarget`), вкладки «Сегодня» / «Лавка» / «Путь»:
  - «Сегодня» — карточка омена (название, описание, эффект, таймер, предупреждение отката часов), 4 строки заданий с `CreateBar` и кнопками «Забрать»/«В процессе»/«Забрано», печать дня + «Забрать всё», строка серии, 7 меток цикла, кнопка перековки с подсказкой;
  - «Лавка» — счётчик камней, двухколоночная сетка 12 товаров (название×количество, цена, остаток лимита, «Купить»), строка причины недоступности;
  - вход/выход: `PauseCoordinator.Acquire("RetentionPanelUI")`/`Release`, `GameMenuController.OpenPanel`/`NotifyClosed`, курсор, `OnDestroy` освобождает владельца; обновление только по событиям сервиса/действиям/вкладкам (нет `Update`).
- `Assets/Scripts/Retention/UI/RetentionPauseMenuHook.cs`: по образцу `TutorialPauseMenuHook` находит `PauseMenu/Кнопки`, клонирует «Обучение»/«Инвентарь»/первую кнопку, называет «Знамения», ставит в `(450, -220)` (ниже кнопки обучения), сбрасывает старые слушатели и вешает один клик: закрывает `UiManager` при открытой паузе и вызывает `RetentionService.OpenPanel()`; защита от дубля при повторном `Install`.
- `RetentionService`: создаёт панель и HUD-чип под существующим Canvas (`CultivationUIFactory.FindOrCreateCanvas`), устанавливает `RetentionPauseMenuHook` на `PauseMenu`, свойства `Panel`, `HudChip`, `IsPanelOpen`.
- `CultivationUIRoot`: `IsInputBlocked` учитывает `RetentionService.Instance.IsPanelOpen`; `Update` при открытой панели удержания выходит из обработки `Tab`/`B` (обновляя только видимость быстрой панели), `CultivationUI.Open()` не открывается поверх панели.
- Тесты: `Assets/Tests/EditMode/RetentionUiTests.cs` — HUD-строки/таймер «до HH:mm»/серия/цикл; строки заданий (прогресс, Ready/Claimed, подписи кнопок); печать дня и «Забрать всё»; строки лавки (нехватка камней/лимит/нет места, цена/количество/остаток); метки перековки/предупреждение отката часов; недельные строки вкладки «Путь» (прогресс, награды, получение).

**Проверка**: сборка Runtime/EditModeTests — 0 ошибок.

---

## R2-6. Недельные «Испытания Луны» и вкладка «Путь»

**Что сделано**
- `RetentionState`: недельный прогресс теперь начисляется теми же событиями (`meditation` → недельная цель 0, `cast` → 1, `craft` → 2) с капом по `WeeklyTargets`, сбрасывается при смене ISO-недели (понедельник 00:00), награды `TryClaimWeekly(index)` (25/25/30) выдаются один раз; недельный редкий товар `pill.breakthrough.veins` (90, 1/нед) уже настроен в `RetentionConfig.asset` и учитывается лимитом `Weekly`.
- `RetentionPanelModel`: `TabPath = "Путь"`, `GetWeeklyTitle` («Дыхание Луны», «Танец техник», «Алхимический долг»), `BuildWeeklyRows`, `FormatWeeklyLegend`.
- `RetentionPanelUI`: третья вкладка «Путь» (легенда, 3 строки с прогресс-барами, наградой и кнопкой «Забрать»/«Получено»), `SelectTab(0..2)`, `RefreshWeekly`.
- Тесты: `RetentionTests.WeeklyProgress_UpdatesByActions_CapsAndClaimsOnce` (прогресс от событий, кап, разовая выдача 80 камней/нед, сброс в понедельник), `RetentionUiTests.WeeklyRows_ReflectProgressAndClaimedState`.
- **Не делалось (опциональные части R2-6):** детерминированная ротация 3 дневных товаров, офлайн-сводка при возврате, тост при смене дня/серии. Базовые числа R2-4 не менялись.

**Проверка**: сборка Runtime/EditModeTests — 0 ошибок.

---

## Проверка сборки

- `dotnet build DarkCrossroad.ThirdParty.csproj` — 0 ошибок, 0 предупреждений.
- `dotnet build DarkCrossroad.World.csproj` — 0 ошибок, 0 предупреждений.
- `dotnet build DarkCrossroad.Runtime.csproj` — 0 ошибок, 1 существующее предупреждение `CS0414` (`PlayerController.comboQueued`).
- `dotnet build DarkCrossroad.EditModeTests.csproj` — 0 ошибок, 0 предупреждений.
- Новые файлы `Retention` и тесты включены в локальные `.csproj`; в git закоммичены `.cs`, `.meta`, `RetentionConfig.asset` и метаданные. Тесты в Unity Test Runner не запускались (по правилам раунда — запускает оркестратор); проверена компиляция всех новых/изменённых тестов.

**Посторонние изменения в рабочем дереве:** в папке параллельно присутствуют незакоммиченные изменения другого процесса (`Assets/Scripts/Books/*`, `Assets/Books/*`, `BookSystemTests.cs`, правки `ItemData.cs`, `ItemTypeInfo.cs`, `InventorySetup.cs`, `Altar.cs`, `PlayerInteraction.cs`, `LootPointerController.cs`, камер, `PersistenceTests.cs`, `TutorialContent.cs`, `slnx` и др.). Я их **не трогал и не коммитил**; все мои коммиты содержат только файлы Раунда 2B. Финальная сборка 4 проектов прошла успешно с этими файлами в рабочем дереве.

## Риски и что осталось
- В Unity нужно импортировать `Assets/Resources/Retention/RetentionConfig.asset` и новые `.meta`, затем прогнать EditMode-тесты (`RetentionTests`, `RetentionAssetTests`, `RetentionUiTests` + существующие).
- Ручная проверка в Unity: кнопка «Знамения» в паузе (позиция `(450,-220)` рядом с «Обучением» `(450,-150)` — при необходимости подправить в `RetentionPauseMenuHook`), пауза через `PauseCoordinator` и возврат `timeScale=1` после закрытия, HUD-чип под миникартой, вкладки «Сегодня»/«Лавка»/«Путь», покупка с сохранением инвентаря, B/Tab под открытой панелью, перезапуск с сохранёнными камнями/серией/оменом.
- `RetentionService` стартует только в `AutoMap` (или при `WorldBootstrap.Active`) и ждёт `CultivationBootstrap`; если `RetentionConfig` отсутствует — используется встроенный фолбэк с предупреждением, предметы резолвятся из `ItemCatalog` по `itemId`.
- Опциональные части R2-6 (ротация товаров, офлайн-сводка, тосты) и полная унификация легаси-пауз (`UiManager`/`InventoryPanelUI`/`TutorialController`, N-04) остаются на следующие раунды.

---

## Пост-фикс после Unity-прогона (18.12.2026)

**Итог прогона оркестратора:** 443 EditMode-теста — **441 passed, 2 failed**; импорт новых ассетов (`RetentionConfig.asset`, `.meta`, UI) прошёл успешно. Оба падения — в новых тестах Раундов 2A/2B; production-код не менялся.

1. **`AutoMapGatheringTests.Planner_SkipsWaterAndSteepSlopes` — `Expected: 14, But was: 16`.**
   - **Причина:** ошибка устаревшего ожидания теста, не баг `WorldContentPlanner`. После Раунда 2A планировщик размещает 14 ресурсных узлов/манекенов (`4+2+3+2+3`) и дополнительно 2 станции через `AddStation` — `AlchemyStation` и `Altar` (`WorldContentPlanner.Plan`, строки 67–71), которые также проверяют воду, склон и `MinSeparation`. В тесте сумма ожидаемых считалась без станций, отсюда 14 вместо 16. Все 16 размещений действительно лежат в валидной четверти `x > 0, z > 0, y = 50`.
   - **Исправление:** в `Assets/Tests/EditMode/AutoMapGatheringTests.cs` ожидание дополнено `+ 2` (печь и Алтарь), добавлена проверка `stations == 2` и сохранены все существующие проверки воды/склона/высоты для каждой точки. Тест не ослаблен, а усилен; `WorldContentPlanner` не правился.
2. **`RetentionTests.AllFourTasks_GrantsSealBonusOnce` — `Expected: True, But was: False`.**
   - **Причина:** ошибка тестовых данных во второй части теста, не логика `RetentionState`. Во втором блоке `state2` вызывал `RegisterAbilityCast()` один раз, тогда как задание `cast_8` требует 8 кастов; `AreAllTasksComplete()` возвращал `false`, поэтому `CanClaimSeal == false` и `TryClaimSeal()` корректно возвращал `false`. Первая часть теста уже проверяла, что `TryClaimAllReady()` выдаёт 50 камней (38 за задания + 12 за печать) и повторные `TryClaimSeal()`/`TryClaimAllReady()` ничего не добавляют.
   - **Исправление:** в `Assets/Tests/EditMode/RetentionTests.cs` во втором блоке зарегистрированы 8 кастов, добавлена явная проверка `AreAllTasksComplete() == true` перед `TryClaimSeal()`; сохранены проверки начисления `+12`, итога `5 + 12` и отказа при повторном получении печати. Логика `TryClaimSeal`/`TryClaimAllReady` не менялась.

**Проверка:** `dotnet build DarkCrossroad.Runtime.csproj` — 0 ошибок (1 существующее предупреждение `CS0414` `PlayerController.comboQueued`); `dotnet build DarkCrossroad.EditModeTests.csproj` — 0 ошибок, 0 предупреждений.

**Коммит:** `d5e3db79 fix(tests): исправить ожидания тестов планировщика и печати дня` (в него также включён импортированный Unity `Assets/Scripts/Retention/UI.meta` — метаданные нашей папки UI). Чужие незакоммиченные файлы не затрагивались. Повторный прогон EditMode-тестов в Unity и ручная проверка UI — за оркестратором.

### Повторный Unity-прогон после первого пост-фикса (442/443)

- `RetentionTests.AllFourTasks_GrantsSealBonusOnce` прошёл.
- `AutoMapGatheringTests.Planner_SkipsWaterAndSteepSlopes` всё ещё падал на проверке склона (`Position.z`): `Expected: greater than 0.0f But was: 0.0f`. **Причина:** несогласованность контракта теста — предикаты считали невалидными только `x < 0` / `z < 0`, поэтому граница `x == 0` / `z == 0` была валидной для планировщика (вода 0, склон 6°), а ассерт требовал строго `> 0`. Планировщик корректен: он выбрал валидную по предикату точку на границе.
- **Исправление:** в `Assets/Tests/EditMode/AutoMapGatheringTests.cs` вода теперь `x <= 0f`, склон — `z <= 0f`, то есть валидная зона строго `x > 0, z > 0`; проверки воды/склона/высоты для всех точек и станций сохранены без ослабления. Для единообразия контракта в `Assets/Tests/EditMode/AutoMapStationsTests.cs` предикаты также переведены на `x <= origin.x` / `z <= origin.z` при существующих ассертах строго `>` — конфликтов между тестами нет. `WorldContentPlanner` не менялся.
- **Проверка:** `dotnet build DarkCrossroad.Runtime.csproj` — 0 ошибок (1 существующее предупреждение `CS0414` `PlayerController.comboQueued`); `dotnet build DarkCrossroad.EditModeTests.csproj` — 0 ошибок, 0 предупреждений.
- **Коммит:** `45c62178 fix(tests): согласовать граничные предикаты планировщика`. Чужие незакоммиченные файлы не затрагивались; повторный прогон в Unity — за оркестратором.
