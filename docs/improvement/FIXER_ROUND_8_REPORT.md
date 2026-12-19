# Отчёт Исправлятеля — Раунд 8 (удержание, «изюминка», стабильность)

- **Дата:** 19.12.2026.
- **База:** `aa4bb553` (после `CRITIC_ROUND_8.md`).
- **Задачи:** `R8-1..R8-8` из `FIX_BRIEF_ROUND_8.md` и `CRITIC_ROUND_8.md` §6.
- **Статус:** все задачи `R8-1..R8-8` — **Done**; сборка четырёх проектов через `dotnet build` — 0 ошибок (в `Runtime` только старое `CS0414` `PlayerController.comboQueued`). Unity Test Runner/Play Mode не запускались (ограничение раунда: только файлы, shell и `dotnet build`); тесты компилируются в `DarkCrossroad.EditModeTests.csproj`.

## Сводка по задачам

| Задача | Статус | Коммит |
|---|---|---|
| R8-1 — дробные очки Дао для «Часа Тихого Дао» | Done | `54a81f1a` |
| R8-2 — HUD-чип под миникартой + готовность наград | Done | `f0dea960` |
| R8-3 — «Сводка странствий», «Небесная отсрочка», сейв v2 | Done | `32465eb5` |
| R8-4 — «Врата Испытаний»: пул 6, ротация 4/день, хуки сбора/охоты | Done | `a4436b2c` |
| R8-5 — «Великое Знамение Небес» по воскресеньям | Done | `3b387e14` |
| R8-7 — тосты, подсказки, RefreshNow при открытии, ранний онбординг | Done | `caf7b599` |
| R8-6 — «Летопись странника» (9 целей, 330 камней, вкладка) | Done | `2bbc942e` |
| R8-8 — троттлинг записи, кэш пауз, латентные дефекты | Done | `b6a25725` |
| Исправление времени в тесте HUD Великого Знамения | Done | `957cf2f4` |

## Что сделано

### R8-1 — «Час Тихого Дао» реально даёт +20%
- `Assets/Scripts/Cultivation/Runtime/Meditation/MeditationController.cs`: добавлен `daoAccumulator`; сбрасывается в `Initialize`, `EnterMeditation` и `ExitMeditation` (включая мягкий выход по смене ступени, `HandleStageAdvanced` вызывает `ExitMeditation`). В `ApplyTick` очки Дао накапливаются дробно (`daoPointsPerTick * multiplier * externalDaoMultiplier`), выдаётся `FloorToInt(accumulator + 0.0001f)` с вычитанием фактически выданного; `Session.AddDaoPoints` получает фактическую дельту. `DaoPointsPerSecond` не менялся.
- `Assets/Tests/EditMode/DaoProgressionTests.cs`: `Omen_QuietDao_Multiplier_GivesTwentyPercentMoreDaoPoints_OverTime` — 1/5/60 тиков без омена (2/тик, +10, +120), ×1.2 (+12, +144, 5/60 тиков), Алтарь ×2 (20/24 за 5 тиков), сброс дробного остатка между сессиями, совпадение оверлея `4.8/с`.

### R8-2 — HUD-чип под миникартой на любом разрешении + готовность наград
- Новый `Assets/Scripts/Retention/UI/RetentionHudLayout.cs` (+`.meta`, добавлен в локальный `DarkCrossroad.Runtime.csproj`): `ComputeAnchoredPosition(canvasScale)` и `CanvasScaleFor(width, height, ...)` (лог-интерполяция CanvasScaler match 0.5, защита `scale <= 0.01 → 1`). Верх чипа в пикселях = `220` (`MinimapSize 200 + MinimapMargin 12 + ChipGapPixels 8`), правый край совпадает с отступом миникарты `12 px`; это соответствует приёмке «зазор 8 px / верх 220» (в тексте §6 была опечатка с `2f * MinimapMargin`, дававшая 232/20 px — следовал числам приёмки).
- `RetentionHudChipUI.cs`: высота `92`, три строки (знамение/таймер, испытания/награды, камни/серия); позиция пересчитывается в `Build` и в `Update` не чаще 2 раз/с при смене `canvas.scaleFactor`/разрешения, scale берётся из родительского `Canvas`; `Refresh` при `TodayKey() != State.DayKey` вызывает `service.RefreshNow()` с троттлингом 1 с; строка готовности подсвечивается `Success`.
- `RetentionPanelModel.cs`: `FormatHudTasksLine(state)`, `GetClaimableRewardTotal(state)`, `HasClaimableRewards(state)` («Испытания: k / 4» / «Забрать награды: +N камней» / «Испытания: 4 / 4 · Печать забрана»).
- `RetentionUiTests.cs`: обновлён `HudModel_FormatsOmenTimerStonesAndStreak`; добавлены `HudLayout_DoesNotOverlapMinimap_AtResolutions` (8 разрешений), `HudLayout_AlignsRightMargin`, `HudModel_FormatsTasksLine_ForProgressReadyAndClaimed`.

### R8-3 — «Сводка странствий» и «Небесная отсрочка» (сейв v2)
- `RetentionState.cs`: `RetentionSaveData.CurrentVersion = 2`; добавлены все поля v2 (`lastVisitDayKey`, `returnNoticeDayKey`, `returnGapDays`, `returnOldStreak`, `returnShieldUsed`, `streakShield`, `longestStreak`, `totalDaysVisited`, счётчики `totalSeals/totalCrafts/totalMeditationSeconds/totalCasts/breakthroughs`, `activeTaskIds`, `activeTasksDayKey`, `milestonesClaimed`, `onceBought`). Миграция v1→v2 меняет только структуру: камни/прогресс/серия/омен не трогаются, награды задним числом не начисляются, `longestStreak = max(1, streak)`, `totalDaysVisited = 1` при непустом `dayKey`, `activeTaskIds` = legacy-четвёрка для текущего дня, счётчики 0, `streakShield = 0`.
- `Refresh` (новый день): `gapDays = (today - previous).Days`; `gap 1 → streak+1`; `gap 2 + shield > 0 → shield−1, streak+1, shieldUsed=true`; иначе `streak=1`; `lastVisitDayKey`, `returnGapDays/returnOldStreak/returnShieldUsed`, `totalDaysVisited++`, `longestStreak`; заряд `+1` только при `gap 1 && !shieldUsed && streak % streakShieldEveryDays == 0` с капом `streakShieldMax`. Ветка отката часов не менялась. `StartFirstDay` сбрасывает сводку/заряды/счётчики и ставит `totalDaysVisited=1`, `longestStreak=1`.
- `RetentionConfig.cs` + `RetentionConfig.asset`: добавлены `streakShieldMax = 2`, `streakShieldEveryDays = 7` (и в `CreateDefault`).
- `RetentionPanelModel.cs`: `RetentionReturnSummary`, `BuildReturnSummary`, `FormatReturnSummary` с текстами §6 (gap 1 / gap≥2 со щитом / gap≥2 без щита); `RetentionState.DismissReturnSummary()`, `HasReturnSummary`.
- `RetentionService.cs`: `NotifyReturnSummaryIfNeeded()` показывает тост `CultivationUIRoot.Instance?.ShowToast(text, 10f)` (null-safe) после инициализации и при новой сводке в `RefreshNow` (без повторов в тот же день); `DismissReturnSummary()` сохраняет и уведомляет.
- `RetentionPanelUI.cs`: баннер сводки + кнопка «Понятно» (скрывает, `SaveNow` через сервис, Refresh). Из-за появления 4-й вкладки в R8-6 баннер перенесён в строку шапки под вкладками во всю ширину (`ContentTopOffset = -160`, высота окна 700) — иначе он пересекался бы с вкладкой «Летопись» (x=568).
- Тесты `RetentionTests`: `StreakShield_EarnedOnSeventhConsecutiveDay_CapsAtTwo`, `StreakShield_MissedOneDay_KeepsStreakAndConsumesCharge`, `StreakShield_MissedTwoDays_BreaksStreak`, `ReturnSummary_ReportsGapStreakAndOmen`, `DismissReturnSummary_ShowsOncePerDay`, `Migration_V1Save_UpgradesToV2_KeepsProgressAndGrantsNothing`; `RetentionUiTests.ReturnSummary_FormatsTwoLineBanner`; обновлены `Store_SaveLoad_RoundTrips_AndFallsBackToBackup`, `RetentionAssetTests`.

### R8-4 — «Врата Испытаний»: пул 6, ротация 4/день, итог 50 камней
- `RetentionConfig.cs` + `RetentionConfig.asset` + `CreateDefault`: пул из 6 заданий (`meditate_60` 60/8, `cast_8` 8/8, `xp_120` 120/10, `brew_1` 1/12, `gather_3` «Дар земли» 3/10, `hunt_2` «След зверя» 2/10), `totalDailyStones = 50`; `daySealReward = 12` оставлен legacy.
- `RetentionDailyTasks.BuildActiveTaskIds(dayKey, seed, poolIds)`: `meditate_60` всегда первый, из остальных 5 — FNV-1a от `dayKey + ":tasks:" + seed` + Fisher–Yates (LCG) выбор 3; при совпадении набора со вчерашним последний выбранный заменяется следующим по кругу (фактическая цепочка наборов считается от опорного дня за 64 дня назад, чтобы «вчера» учитывал собственную замену); порядок строк — как в пуле. Обычные дни/сиды проверены отдельным расчётом: 365×3 сидов — 0 повторов, 0 нарушений порядка, покрыты все 6 заданий.
- `RetentionState.cs`: `TaskCount`/`GetTask`/`GetTaskId`/`GetTaskTitle`/`GetTaskTarget`/`GetTaskReward`/`FindTaskIndex`/`AddTaskProgress(id, amount)`/`TryClaimTask(id)` работают по `activeTaskIds`; `EnsureActiveTasks()` пересчитывает набор при смене дня и валидирует id по пулу; `Register*` по id; `AddGather`/`RegisterGather`, `AddHunt`/`RegisterHunt`; `DaySealRewardNow = max(0, totalDailyStones - сумма наград активных задач)`; `TryClaimSeal`/`TryClaimAllReady` используют его.
- `RetentionService.cs`: флаг `subscribedInventory`, подписка/отписка на `Inventory.OnItemAdded`; травы `res.herb.mortal/spirit/blood` → `RegisterGather(count)`, зверь `res.meat.raw/res.pelt/res.core.beast` → `RegisterHunt(count)`; покупка трав в лавке тоже засчитывается (12 камней → 4 травы → награда 10, net −2) — зафиксировано комментарием и тестом.
- `RetentionPanelUI.BuildTodayTab`: строит `RetentionState.DailyTaskCount` (4) строк, а не `Config.Tasks.Count`; `RetentionPanelModel` использует `DaySealRewardNow` в подписях и `GetClaimableRewardTotal`; `CodexDatabaseBuilder.DescribeDailyTask` — кейсы `gather_3`/`hunt_2`, `DescribeDailyStoneTotal` → `config.TotalDailyStones`.
- Тесты: обновлены `RetentionTests`/`RetentionUiTests` на id-based (`TryClaimTask(RetentionDailyTasks.Cast)`, поиск строк по `Id`), `AllFourTasks_GrantsSealBonusOnce` выполняет все 4 активных через `Register*` + `AddGather`/`AddHunt` и проверяет `TryClaimAllReady == 50`; `RetentionAssetTests` (6 задач, уникальные id, `totalDailyStones == 50`, `CreateDefault == asset`); новые `DailyRotation_AlwaysFourWithMeditate_AndTotalFifty`, `DailyRotation_DoesNotRepeatPreviousDay`, `DailyRotation_CoversAllRotatingTasks`, `Migration_V1_KeepsLegacyFourTasksForCurrentDay`, `GatherAndHunt_Tasks_CountAndCap`, `ShopHerbs_PurchaseCountsForGather_AndIsNotProfitable`.

### R8-5 — «Великое Знамение Небес» по воскресеньям
- `RetentionOmen.cs`: `Grand = 4`, `NormalCount = 4`, `Count = 5`; добавлено описание/эффект; `IsGrandOmenDay(dayKey)` (`DayOfWeek.Sunday`, невалидная дата → false); `ComputeOmenId` в воскресенье → `Grand`, иначе FNV `% NormalCount` (хеши обычных дней не изменились); `ComputeRerolledOmenId` по `NormalCount`; множители для `Grand`: XP 1.20, Dao 1.20, Comprehension 1.25, Alchemy 0.10.
- `RetentionState.CanRerollOmen`: при `ActiveOmenId == Grand` — false, причина «Великое Знамение не перекуют».
- `CodexEntry.cs`: `CodexIds.Omen(Grand) → "omen.grand"`. `CodexDatabaseBuilder.cs`: авто-цикл по `All` добавил `omen.grand`; текст Великого Знамения не обещает перековку; обзор упоминает воскресное Великое Знамение.
- `RetentionPanelModel.FormatHudOmenLine`: для `Grand` короткое имя «Великое Знамение».
- Тесты `RetentionTests`: `GrandOmen_OnSunday_ForAnySeed_AndAllMultipliers`, `GrandOmen_RerollBlocked`, `GrandOmen_NormalDaysKeepHash` (включая короткое имя HUD).

### R8-7 — тосты, подсказки, RefreshNow при открытии и ранний онбординг
- `RetentionService.cs`: `AfterProgressChanged` получает маску выполненных до изменения (`CompletedTaskMask`), показывает тост `FormatTaskCompletedToast(State, index)` (5 с) за каждое новое выполненное задание и `FormatAllTasksToast(State)` при доступной печати; всё через null-safe `ShowToast` (в EditMode без `CultivationUIRoot.Instance` — без ошибок). Тост «все испытания» не повторяется при последующих действиях, меняющих только счётчики.
- `RetentionPanelModel.cs`: `GetTaskHint(taskId, target)` для всех 6 id (brew-подсказка дополнительно упоминает мясо с манекенов/охоты — принятое решение №3), `FormatTaskCompletedToast`, `FormatAllTasksToast`; `RetentionTaskRowModel.Hint` заполняется в `BuildTaskRows`.
- `RetentionPanelUI.cs`: в строке задания (`50 px`) добавлена подсказка 11 pt внизу (`y = -34`, ширина 560, ellipsis) — не пересекается с прогресс-баром (`-17..-33`), заголовком и кнопкой; `Open()` вызывает `service.RefreshNow()` перед `Refresh()`.
- `TutorialContent.cs`: карточка «Знамения Небес» перенесена с 20-й на 13-ю позицию (индекс 12, сразу после «Меню паузы»); текст дополнен чипом под миникартой, Alt-кликом по нему и кнопкой «Знамения» в паузе; сохранены все прежние проверяемые фразы.
- Тесты: `RetentionUiTests.TaskHints_CoverAllSixPoolTasks`, `FormatTaskCompletedToast_AndAllTasksToast`, `RowModel_IncludesHint`; `TutorialPersistenceTests.Content_ExplainsRetentionLoop` дополнен проверками «чип», «Alt», `index < 14` и соседства с «Меню паузы».

### R8-6 — «Летопись странника»
- Новый `Assets/Scripts/Retention/RetentionMilestones.cs` (+`.meta`, добавлен в `DarkCrossroad.Runtime.csproj`): 9 целей/наград суммарно 330 камней (`first_seal` 1/+10, `streak_7` 7/+30, `streak_30` 30/+100, `alchemist_10` 10/+25, `meditation_600` 600/+20, `casts_100` 100/+20, `days_7` 7/+20, `days_30` 30/+80, `first_breakthrough` 1/+25); `Definitions`, `Find`, `GetProgress`, `IsComplete`, `IsClaimed`, `CanClaim`, `TryClaim` (повторно нельзя, пишет id в `milestonesClaimed`, начисляет камни). `streak_7/30` читают `longestStreak`.
- `RetentionState.cs`: счётчики растут до капа задания: `totalSeals++` в `TryClaimSeal`, `totalCrafts++` в `RegisterCraft`, `totalMeditationSeconds += whole` в `RegisterMeditationSeconds`, `totalCasts++` в `RegisterAbilityCast`, `RegisterBreakthrough()`; `totalDaysVisited/longestStreak` обновляются с R8-3. `RegisterCraft`/`RegisterAbilityCast`/`RegisterMeditationSeconds` возвращают `true` при изменении счётчика (чтобы прогресс/сейв не терялись вне активного задания).
- `RetentionService.cs`: подписка/отписка на `cultivation.OnBreakthroughSucceeded` рядом с `OnExperienceQiChanged`, `HandleBreakthroughSucceeded` → `State.RegisterBreakthrough()` → `AfterProgressChanged`; `TryClaimMilestone(id)`.
- `RetentionPanelModel.cs`: `TabChronicle = "Летопись"`, `RetentionMilestoneRowModel`, `BuildMilestoneRows(state)` (9 строк: title, «Прогресс: p / t · Награда: +N камней», кнопка «Забрать»/«Получено»/«В пути», кламп отображаемого прогресса целью).
- `RetentionPanelUI.cs`: 4-я вкладка «Летопись» (кнопка x=568), `SelectTab` clamp 0..3, `BuildChronicleTab`/`RefreshChronicle` (9 строк высотой 48 px с шагом 52 → 464 px в 480 px, без наездов), `OnClaimMilestone`.
- Новый `Assets/Tests/EditMode/RetentionMilestonesTests.cs` (+`.meta`, добавлен в локальный `DarkCrossroad.EditModeTests.csproj`): `Definitions_AreValid_TotalReward330`, `Progress_And_ClaimOnce_AddsStones`, `Counters_IncrementBeforeTaskCap_AndSurviveSave`, `BreakthroughCounter_FromEventHook` (реальная подписка сервиса на событие `CultivationSystem` через рефлексию, без записи сейва), `Rows_ReflectStates`.

### R8-8 — надёжность, производительность, латентные дефекты
- `RetentionService.cs`: новый чистый `RetentionSavePolicy` (`ProgressSaveIntervalSeconds = 5f`, `ShouldSaveProgress(now, nextAllowed)`); `ScheduleSave`/`Update`/`SaveNow` используют его — тики прогресса пишутся не чаще раза в 5 с, а claim/buy/reroll/смена дня/RefreshNow/OnApplicationQuit/Pause/Focus(false)/OnDestroy по-прежнему вызывают `SaveNow` мгновенно. Ретрай ссылок вызывает `ApplyOmenMultipliers()` безусловно; `BootstrapWaitSeconds = 30f`; `TryBoot` добавлен guard `Instance != null`.
- `PauseStack.cs`: статический кэш `UiManager`/`InventoryPanelUI`, сброс в `ResetOnLoad`, `ResetForTests` и `SceneManager.sceneLoaded`; `IsExternalPauseActive` использует кэш, отсутствующие/уничтоженные ссылки переразрешает не чаще раза в секунду; семантика `IsPauseActive`/`CanResumeGameplay` не менялась.
- `RetentionState.cs`: `OncePerSave` без `seedIndex` хранится в `Data.onceBought` (v2, не чистится по дням), `GetRemainingLimit`/`MarkBought` используют `onceBought`; `Register*` с переданным `todayKey` не начисляют прогресс/счётчики при обнаруженном откате часов (`PrepareRegistration`).
- `CodexDatabaseBuilder.cs`: синхронизированы тексты (печать дня — добор до `totalDailyStones`, ротация 4 из 6, «Небесная отсрочка»/сводка в статье серии, Великое Знамение не перековывается).
- Тесты `RetentionTests`: `OncePerSaveWithoutSeedIndex_SurvivesNextDay`, `SavePolicy_ThrottlesProgressOnly`, `RegisterWithTodayKey_AfterClockRollback_DoesNotAccrueProgress`.

## Коммиты

- `54a81f1a fix(meditation): накапливать дробные очки Дао для омена «Час Тихого Дао» (R8-1)`
- `f0dea960 fix(retention): чип под миникартой на любом разрешении и строка готовности наград (R8-2)`
- `32465eb5 feat(retention): сводка возврата, «Небесная отсрочка» и сейв v2 (R8-3)`
- `a4436b2c feat(retention): пул из 6 испытаний, ротация 4 в день и хуки сбора/охоты (R8-4)`
- `3b387e14 feat(retention): «Великое Знамение Небес» по воскресеньям без перековки (R8-5)`
- `caf7b599 feat(retention): тосты заданий, подсказки, RefreshNow при открытии и ранний онбординг (R8-7)`
- `2bbc942e feat(retention): «Летопись странника» — 9 долгосрочных целей и вкладка с наградами (R8-6)`
- `b6a25725 fix(retention): троттлинг записи прогресса, кэш пауз и латентные дефекты (R8-8)`
- `957cf2f4 test(retention): исправить время в проверке HUD Великого Знамения`
- `docs(improvement): отчёт Исправлятеля Раунда 8 и обновление STATE`

## Проверка

- `dotnet build DarkCrossroad.ThirdParty.csproj --nologo -v:q -p:BuildProjectReferences=false` — 0 ошибок, 0 предупреждений.
- `dotnet build DarkCrossroad.World.csproj --nologo -v:q -p:BuildProjectReferences=false` — 0 ошибок, 0 предупреждений.
- `dotnet build DarkCrossroad.Runtime.csproj --nologo -v:q -p:BuildProjectReferences=false` — 0 ошибок, 1 старое предупреждение `CS0414` (`PlayerController.comboQueued`).
- `dotnet build DarkCrossroad.EditModeTests.csproj --nologo -v:q -p:BuildProjectReferences=false` — 0 ошибок, 0 предупреждений.
- Новые `.cs` добавлены в локальные (gitignored) `DarkCrossroad.Runtime.csproj` / `DarkCrossroad.EditModeTests.csproj`; у новых `.cs` созданы `.meta` с уникальными GUID (`RetentionHudLayout`, `RetentionMilestones`, `RetentionMilestonesTests`).
- Ожидается **+31 новый EditMode-тест** (итого **626**): `DaoProgressionTests` +1, `RetentionTests` +18, `RetentionUiTests` +7, `RetentionMilestonesTests` +5. Unity-прогон — за оркестратором.
- Дополнительно проверена чистая логика ротации на 365 днях × 3 сидах: 0 повторов вчерашнего набора, 0 нарушений порядка пула, 0 дублей, покрыты все 6 заданий.

## Риски, отклонения и что осталось

1. **Визуальная проверка в Unity не выполнялась** (запрет GUI/Unity Test Runner в раунде). В Play-чеклист: чип на 1280×720 / 1920×1080 / 2560×1440; баннер сводки в шапке под вкладками; 4 вкладки и 9 строк «Летописи» без наездов; подсказка в строке задания (`50 px`).
2. **Раскладка панели:** из-за 4-й вкладки «Летопись» на x=568 баннер сводки перенесён из зоны `x 572..948, y -66..-104` в полноширинную строку под вкладками (`x 28..960, y -110..-152`), высота окна увеличена `650 → 700`, контент вкладок сдвинут на `-160`. Это сознательное отступление от координат §6 R8-3 ради отсутствия пересечения с вкладкой.
3. **Формула HUD-чипа:** следовал приёмке (верх 220 px, зазор 8 px, правый край 12 px) — `MinimapSize + MinimapMargin + 8`, а не буквальному `2 * MinimapMargin` из текста §6 (тот давал 232/20 px).
4. **Хук сбора/охоты** считает любые добавления трав/материалов зверя в инвентарь, включая покупку в лавке (невыгодно: 12 → 4 травы → +10, net −2) и, потенциально, загрузку инвентаря из сохранения, если она когда-либо произойдёт после подписки сервиса (сейчас `AutoMapPersistenceBootstrap` с order −80 загружает инвентарь раньше `RetentionService` order −70).
5. **30 с ожидания `CultivationBootstrap`:** после 30 с сервис всё ещё уничтожается с предупреждением (как раньше после 5 с), но окно ожидания существенно расширено.
6. **Вне скоупа / кандидаты на будущее** (по решениям оркестратора): продажа предметов (`sellPrice`), изменение цены перековки (оставлена 20), изменение `InventoryStarterKit`, ограничение перевода часов вперёд (принятый риск офлайн-сингла), потолок контента (реалмы/мастерство/разрыв реалмов/NPC) — следующий крупный шаг.
