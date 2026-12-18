# Отчёт Исправлятеля — Раунд 3 (финальный)

Дата: 18.12.2026. Ветка: текущая (без push). Сцена `AutoMap.unity` и префабы не редактировались — всё сделано runtime-бутстрапами/фабриками и чистыми helper'ами. Чужие коммиты/правки (Books, `0f4454ef` и т.п.) не затрагивались.

## Итог по задачам

| Задача | Приоритет | Статус | Коммиты |
|---|---|---|---|
| R3-1. Вернуть подбор лута в AutoMap (S1) | P0 | **Done** | `ae2db15d`, `9fcfbc08` (защитный guard аниматора) |
| R3-2. Развести кнопки «Обучение» и «Знамения» в паузе (S2) | P1 | **Done** | `a145cbb6` |
| R3-3. Статус/таймер панели «Знамения» и онбординг (S3+S4) | P1 | **Done** | `ca068526`, `10dd3b6d` (отдельная карточка онбординга) |
| R3-4. Остаточный `Time.timeScale` и регрессионные проверки (N-04) | P2 | **Done** | `f8d9a5ea` |
| Документация (`FIXER_ROUND_3_REPORT.md`, `STATE.md`) | — | **Done** | отдельный `docs(...)` |

---

## R3-1 — подбор лута в AutoMap (S1)

**Причина по критику/коду:** в `AutoMap` есть `LootPanelUI`, но нет `LootPickupController`/`LootPointerController`, у `LootKeyboardController` пустые ссылки на панель/подбор/инвентарь; контейнеры `WorldLootContainer` создаются, но открыть/забрать их нельзя.

**Что сделано**
- Новый `Assets/Scripts/Drop/AutoMapLootBootstrap.cs` (+ `.meta`):
  - `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, переподписка на `sceneLoaded`, только AutoMap (`SceneManager.GetActiveScene().name == "AutoMap" || WorldBootstrap.Active != null`), идемпотентный `TryBoot`/`Destroy(gameObject)` после подключения.
  - `Start` ждёт до 5 с появления `PlayerController` и `LootPanelUI` (включая неактивные объекты через `FindObjectsInactive.Include`).
  - `WireScene` находит `Inventory`, `InventoryPanelUI`, `LootKeyboardController`, `LootViewArea`, `Camera` (`PlayerController.ResolveViewCamera()`).
  - Публичный `Wire(PlayerController, Inventory, LootPanelUI, InventoryPanelUI, LootKeyboardController, LootViewArea, Camera)`:
    - если нет `LootPickupController` — добавляет на игрока (с `BaseMove`, при необходимости создаёт его), вызывает `Configure(inventory, mover)`;
    - если нет `LootPointerController` — добавляет на игрока и вызывает `Configure(viewCamera, panel, inventoryPanel, pickup, keyboard)`;
    - переиспользует существующие компоненты (не создаёт дублей при повторном вызове/ручной настройке);
    - связывает `LootKeyboardController` (`viewArea`, `panel`, `pickupController`, `inventoryPanel`, `playerController`), `LootPanelUI` (`inventory`, `pickupController`), `LootViewArea` (`viewCamera`);
    - при отсутствии игрока/панели/инвентаря — понятный `Debug.LogWarning` и безопасный `false` без исключений; при отсутствии камеры — предупреждение.
- Публичные `Configure(...)` добавлены в:
  - `Assets/Scripts/Inventary/Script/World/LootPickupController.cs` — ссылки `inventory`, `mover`, `animator`, `playerController`; в `HasAnimatorParameter` добавлен guard на `runtimeAnimatorController == null`/пустой массив (чтобы EditMode-тест с пустым `Animator` не читал параметры; поведение в игре не меняется) — коммит `9fcfbc08`;
  - `Assets/Scripts/Inventary/Script/World/LootPointerController.cs` — `playerCamera`, `panel`, `inventoryPanel`, `pickupController`, `keyboardController` (чужие правки `0f4454ef` про `PointerGuard`/атаку не откатывались и не менялись);
  - `Assets/Scripts/Inventary/Script/World/LootKeyboardController.cs` — `viewArea`, `panel`, `pickupController`, `inventoryPanel`, `playerController`;
  - `Assets/Scripts/Inventary/Script/UI/LootPanelUI.cs` — `Configure(inventory, pickupController)`, идемпотентная подписка на `OnStatus` при активной панели (с переподпиской при смене контроллера; `OnEnable/OnDisable` не ломаются);
  - `Assets/Scripts/Inventary/Script/World/LootViewArea.cs` — `Configure(Camera)`.
- Новый тест `Assets/Tests/EditMode/AutoMapLootWiringTests.cs` (+ `.meta`): синтетическая иерархия `Player + Inventory + BaseMove + LootViewArea + LootKeyboardController + LootPanelUI + InventoryPanelUI + Camera`; проверяет добавление недостающих контроллеров, все не-null ссылки через `SerializedObject`, отсутствие дублей при повторном `Wire`, безопасный `false` без исключений при отсутствии игрока/панели и что при отсутствии панели компоненты не добавляются.

**Проверка (логическая цепочка)**
- `WorldLootService.TryDrop` создаёт `WorldLootContainer` → `LootPointerController` наводит луч на контейнер и показывает `LootPanelUI`, `LootKeyboardController` обрабатывает `R`/`E`/стрелки через `LootViewArea`; `LootPanelUI` «Забрать»/«Забрать всё» вызывает `LootPickupController.RequestTake/RequestTakeAll` (подход при далёком контейнере сохранён).
- `Meat_Raw` выпадает из манекена (`EnemyLoot`), после подбора доступен `Recipe_Healing` в печи; шаг обучения «Лут и взаимодействие» проверяет `lootPanel.IsVisible` и теперь может завершиться без F2.
- В `Game.unity`/других сценах бутстрап не запускается (`IsAutoMapScene`), дублей нет.

**Приёмка в Unity:** требует ручного/PlayMode-прогона оркестратором (в этом окружении Unity GUI/MCP не использовались); EditMode-тест компилируется и покрывает проводку.

---

## R3-2 — кнопки «Обучение» и «Знамения» в паузе (S2)

**Что сделано**
- Новый `Assets/Scripts/UI/PauseMenuButtonLayout.cs` (+ `.meta`) — единая раскладка дополнительных кнопок в `PauseMenu/Кнопки`:
  - размер кнопок `200×200` (как основная сетка), фон `1820×980`;
  - `TutorialCenter = (750, 150)`, `RetentionCenter = (750, -150)` — отдельная колонка справа от основной сетки (`x = -450..450, y = ±150`), между колонками зазор 100 px, между новыми кнопками 100 px, внутри фона с запасом;
  - `GetTutorialRect()/GetRetentionRect()/CreateRect/IsInsideBackground/Apply(RectTransform, Vector2)`.
- `Assets/Scripts/Tutorial/TutorialPauseMenuHook.cs`:
  - убраны локальные координаты `(450,-150)`, раскладка применяется через helper и для новой клон-кнопки, и для уже существующей (в т.ч. в `ResetPauseMenu` — позиция поддерживается);
  - `WireButton` сбрасывает `onClick` перед добавлением единственного слушателя (защита от дублей при повторном `Install`).
- `Assets/Scripts/Retention/UI/RetentionPauseMenuHook.cs`:
  - убраны локальные координаты `(450,-220)`, раскладка через helper для новой/существующей кнопки;
  - `WireButton` сбрасывает `onClick` и `interactable = true`, дубли при повторном `Install` исключены.
- `ResetPauseMenu` по-прежнему скрывает только подпанели и не трогает вложенную кнопку «Знамения»; обе кнопки остаются в контейнере `Кнопки`.
- Тест в `Assets/Tests/EditMode/RetentionUiTests.cs` — `PauseMenuLayout_ExtraButtons_AreSeparate_AndInsideBackground`: непересечение «Обучения» и «Знамений», непересечение с каждым слотом основной сетки `x = -450,-150,150,450` / `y = ±150`, нахождение внутри фона 1820×980, применение `Apply` к `RectTransform` (позиция/размер 200×200).

**Приёмка в Unity:** визуальный клик по центрам обеих кнопок и повторные открытия паузы — за оркестратором/пользователем.

---

## R3-3 — статус/таймер панели «Знамения» и онбординг (S3+S4)

**Статус лавки**
- В `Assets/Scripts/Retention/UI/RetentionPanelModel.cs` добавлены чистые `RetentionShopStatusKind` и `RetentionShopStatusModel` (`SetPurchaseResult`, `Reset`, `HasMessage`, `PurchaseSuccessMessage = "Покупка совершена"`), а также `FormatShopStatusMessage(status, rows)` и `IsShopStatusSuccess(status)`:
  - при наличии результата действия показывается именно он; иначе — первая причина блокировки строки (как раньше);
  - ошибка выбранного товара (`LastActionReason`, e.g. «Лимит исчерпан») не подменяется причиной первой заблокированной строки.
- `Assets/Scripts/Retention/UI/RetentionPanelUI.cs`:
  - `RefreshShop` больше не затирает статус через `firstReason`; вызывает `ApplyShopStatus(rows)`;
  - `OnBuy` после `TryBuy` сохраняет результат (`SetPurchaseResult(bought, service.LastActionReason)`) и применяет статус; при успехе `OnChanged` уже обновил строки, статус не теряется;
  - статус сбрасывается в `Open`, `Close`, `SelectTab` и `OnDestroy`; при повторном `Refresh` успешная покупка не превращается в ложную — она живёт до следующего действия/смены вкладки/закрытия;
  - убраны лишние двойные `Refresh()` из `OnClaimTask/OnClaimSeal/OnClaimAll/OnReroll/OnClaimWeekly` (успех обновляет UI через `OnChanged`, неуспех не меняет состояние); в `OnBuy` полного повторного `Refresh()` тоже нет — только `ApplyShopStatus`.

**Таймер панели**
- `RetentionPanelUI`: добавлены `Update`, `TimerRefreshIntervalSeconds = 1f`, `nextTimerRefreshTime`, `lastTimerText`.
  - пока панель открыта, раз в секунду по `Time.unscaledTime` вызывается `RefreshTimerLabel(DateTime.Now)`; переформатируется только «до HH:mm» (сравнение с кэшем), без полного `Refresh()` и без аллокаций каждый кадр (строка/`DateTime.Now` только на тике интервала);
  - `RefreshToday` использует тот же `RefreshTimerLabel`; HUD-чип оставлен на обновлении раз в 30 с.

**Онбординг**
- `Assets/Scripts/Tutorial/TutorialContent.cs`: карточка паузы оставлена компактной; добавлена отдельная информационная карточка «Знамения Небес» (в конце списка, чтобы не сдвигать индексы существующих шагов и не переполнять высокую карточку паузы) с объяснением в лоре: кнопка «Знамения» в паузе, «Знамение дня» и бонус к медитации/опыту Ци/алхимии, «Испытания Знамения» и «Печать дня» → духовные камни, траты в «Лавке Скитальца Дао», серия «Непрерывность Пути» с ежедневной наградой, перековка за 20 духовных камней раз в день. Новых валют/эмодзи/хоткеев нет; `TutorialContent` capacity обновлена до 19.
- Тесты: `RetentionUiTests.ShopStatus_KeepsActionResult_AndResetsOnReopenOrTabSwitch`, `RetentionUiTests.ResetCountdown_TicksByMinute_AndCapsAtMidnight`, `TutorialPersistenceTests.Content_ExplainsRetentionLoop` (проверяет упоминания «Знамения»/«Знамение дня»/«духовные камни»/«Испытания Знамения»/«Печать дня»/«Лавка Скитальца Дао»/«Непрерывность Пути»/«20 духовных камней»). Существующие `TutorialTests` не ослаблялись (полнота, уникальность заголовков, покрытие требований).

---

## R3-4 — остаточный `Time.timeScale` и регрессионные проверки (N-04)

**Что сделано**
- `Assets/Scripts/UI/PauseStack.cs` (`PauseCoordinator`):
  - добавлены `IsPauseActive()` — учитывает стек `PauseStack`, внешние легаси-панели (`IsExternalPauseActive`: `UiManager`, `InventoryPanelUI`) и открытую панель `RetentionService.Instance.IsPanelOpen`;
  - `CanResumeGameplay()` — `!IsPauseActive()`;
  - `Release(owner)` теперь проверяет `IsPauseActive()` (а не только стек/external) и не выставляет `timeScale = 1`, пока пауза принадлежит другому владельцу или открыта панель удержания.
- `Assets/Scripts/Tutorial/TutorialController.cs`:
  - `OpenTutorial`, `ApplyLeaveAction`, `ClosePauseMenu`, `RestoreGameplayState` не форсируют `Time.timeScale = 1f` (и не перезаписывают `savedTimeScale`), если `PauseCoordinator.CanResumeGameplay()` == false; при отсутствии владельцев поведение прежнее;
  - `savedTimeScale` восстанавливается только когда стек/внешние панели не держат паузу.
- `Assets/Scripts/Legacy/UiManager.cs`: `CloseUI` больше не ставит `Time.timeScale = 1f`, если пауза ещё удерживается (`Time.timeScale <= 0f && PauseCoordinator.CanResumeGameplay()`); в обычном сценарии «пауза → закрыть» поведение прежнее.
- `Assets/Scripts/Retention/RetentionService.cs`: в `Update` добавлен троттлинг повторных попыток `EnsureReferences()/Subscribe()/ApplyOmenMultipliers()` — не чаще `ReferenceRetryInterval = 2f`, если какие-то подписки ещё не установлены (`!subscribedCultivation || !subscribedAlchemy || !subscribedAbility`); при наличии всех подписок условие ложно, лишней работы нет, логика подписок не изменена.
- Тест в `Assets/Tests/EditMode/UiPauseStackTests.cs` — `RetentionPanel_Close_ReleasesOnce_AndKeepsPauseForOtherOwner`: сценарий «панель удержания + другой владелец паузы (`CultivationUI`) → закрытие по Esc/крестику» проверяет освобождение только своего владельца, повторное закрытие безопасно, `timeScale` остаётся `0` при активном другом владельце, `CanResumeGameplay()` отражает состояние, после последнего владельца игра возобновляется.

**Легаси-панели, оставшиеся на прямом `Time.timeScale` (осознанно, без большого рефакторинга):**
- `Assets/Scripts/Legacy/UiManager.cs`: `OpenUI` — прямой `Time.timeScale = 0f`; `OnDestroy` — прямой `Time.timeScale = 1f` (сброс при выгрузке сцены). `CloseUI` теперь с guard.
- `Assets/Scripts/Inventary/Script/UI/InventoryPanelUI.cs`: `Open` — `Time.timeScale = 0f` при `pauseWhileOpen`; `RestoreGameState` — `Time.timeScale = previousTimeScale` (сохранение/восстановление собственного значения).
- `Assets/Scripts/UI/PauseMenuController.cs`: `QuitGame` — `Time.timeScale = 1f` перед выходом (намеренно; не игровая пауза).
- Панели культивации/алхимии/удержания (`CultivationUI`, `DaoTreeUI`, `SkillListUI`, `AlchemyPanelUI`, `RetentionPanelUI`) уже используют `PauseCoordinator`; `TutorialController` теперь уважает чужого владельца.

---

## Проверка сборки

Финальный прогон (после всех правок, включая `-t:Rebuild` для контроля):
- `dotnet build DarkCrossroad.ThirdParty.csproj --nologo -v:q -p:BuildProjectReferences=false` — **0 ошибок, 0 предупреждений**.
- `dotnet build DarkCrossroad.World.csproj ...` — **0 ошибок, 0 предупреждений**.
- `dotnet build DarkCrossroad.Runtime.csproj ...` — **0 ошибок**, 1 старое предупреждение `CS0414` (`PlayerController.comboQueued`).
- `dotnet build DarkCrossroad.EditModeTests.csproj ...` — **0 ошибок, 0 предупреждений**.

Новые `.cs` добавлены в локальные `DarkCrossroad.Runtime.csproj` / `DarkCrossroad.EditModeTests.csproj`; новые `.cs.meta` созданы с уникальными 32-hex GUID. Unity-тесты в этом окружении не запускались (по правилам раунда — запускает оркестратор); проверена компиляция всех новых/изменённых тестов. Ожидается +8 новых EditMode-тестов (3 `AutoMapLootWiringTests`, 3 `RetentionUiTests`, 1 `TutorialPersistenceTests`, 1 `UiPauseStackTests`) к базовым 443.

**Посторонние изменения:** рабочее дерево на старте раунда было чистым после чужих коммитов (`3c01dd8a` книги, `0f4454ef` gameplay) и коммита Критика/брифа; чужие файлы мы не трогали и не коммитили. В `TutorialContent.cs` изменена только карточка онбординга (добавлена отдельная карточка «Знамения Небес»); `AutoMap.unity`, префабы и чужие системы не редактировались.

## Риски и что осталось

- **Ручная проверка в Unity/PlayMode (обязательна для приёмки):**
  - R3-1: в `AutoMap` ударить манекен/собрать траву → контейнер; наведение мыши → контур/панель; «Забрать», «Забрать всё», `R`, `E`, подход к далёкому контейнеру; получить `Meat_Raw`; проверить `Recipe_Healing` в печи и завершение шага обучения «Лут и взаимодействие» без F2; убедиться в отсутствии дублей в других сценах.
  - R3-2: `Esc` → «Обучение» и «Знамения» видны раздельно, клик по центру каждой открывает своё; после закрытия/повторного открытия паузы дублей нет; `ResetPauseMenu` не скрывает «Знамения».
  - R3-3: покупка → закрытие/повторное открытие панели не оставляет ложное «Покупка совершена»; ошибка показывает причину выбранного товара; таймер «до HH:mm» тикает при открытой панели; карточка «Знамения Небес» читается в обучении.
  - R3-4: сценарии Esc/пауза/обучение/инвентарь/«Знамения» не оставляют залипший `timeScale=0/1`, двойной курсор или панели друг под другом; при другом владельце `timeScale` не становится 1.
- **Ограничения/заметки:**
  - R3-1 подключает лут рантайм-бутстрапом при наличии `PlayerController`, `Inventory`, `LootPanelUI`; если сцена/префаб изменятся и этих объектов не будет, бутстрап запишет предупреждение и не создаст дублей. `LootPanelUI` должен иметь сериализованные `listContent`/`rowPrefab` (они уже есть в сцене AutoMap по данным Критика) — иначе панель откроется, но строки не отрисуются.
  - Онбординг вынесен отдельной карточкой в конец списка обучения (не сдвигает индексы существующих шагов); количество шагов стало 19, `TutorialTests` проверяет полноту/уникальность/покрытие требований и не ослаблен.
  - Опциональные части R2-6 (ротация дневных товаров, офлайн-сводка, тосты) и кликабельный HUD-чип/хоткей «Знамений» в этом раунде не делались — по решениям оркестратора; материальный штраф прорыва остаётся выключенным (`breakthroughFailureMaterialPenalty: 0`).
  - Полная унификация легаси-панелей на `PauseCoordinator` (N-04) не выполнялась; прямые `timeScale` перечислены выше.
