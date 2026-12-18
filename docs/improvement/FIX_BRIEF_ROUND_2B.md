# Бриф Исправлятеля — Раунд 2B: «Знамение Небес» (MVP удержания)

Основано на `docs/improvement/CRITIC_ROUND_1.md` §E и `docs/improvement/CRITIC_ROUND_2.md` §R2-4, R2-5, R2-6. Цель — добавить «изюминку» и ежедневную петлю удержания в духе лора культивации, встроенную в реальные действия игрока, без pay-to-win.

**Решения оркестратора (приняты):**
- Названия: хук — **«Знамение Небес»**; валюта — **Духовные камни**; магазин — **Лавка Скитальца Дао**; серия — **«Непрерывность Пути»**.
- Реальные деньги/подписки/лутбоксы/рандомные сундуки — **не делать**.
- Хоткей открытия панели в MVP не нужен: кнопка «Знамения» в меню паузы + информационный HUD-чип.
- R2-6 (недельные цели «Испытания Луны», вкладка «Путь», ротация/редкий товар) — **опционально**, только если R2-4 и R2-5 полностью готовы, собираются и закоммичены; иначе описать как перенесённое.

**Вне рамок 2B:** баланс темпа культивации, стартовая магия/Дао, оптимизация `AbilityBarUI`/`MeditationController`, мобильное приложение, ручные правки `AutoMap.unity`/префабов, изменение механик прорыва/материалов из 2A.

Общие правила — `docs/improvement/00_CONTEXT.md`. Ключевое:
- Рабочая папка `D:\.Programm\UnitySave\DarkCrossoardOfDesteny`; только она. Никаких GUI/desktop/браузера/Unity Editor GUI; Unity MCP не вызывай (Unity-тесты запустит оркестратор). Проверка — `dotnet build` 4 проектов (ThirdParty, World, Runtime, EditModeTests; 0 ошибок; старое предупреждение `CS0414` в Runtime допустимо).
- **Параллельные чужие изменения:** в рабочем дереве могут быть незакоммиченные файлы другого процесса (`Assets/Scripts/Books/*`, правки `ItemData.cs`, `ItemTypeInfo.cs`, `InventorySetup.cs`, `DarkCrossoardOfDesteny.slnx` — система книг). **Не трогай, не коммить, не откатывай их.** Коммить только свои файлы (`git add <свои файлы>`), проверяй `git status` перед коммитом. Если полная сборка Runtime падает из-за чужих файлов — проверь свои файлы сборкой временной копии csproj без `Assets/Scripts/Books/*`, но не правь Books.
- `EnableDefaultItems=false`: каждый новый `.cs` — в `<Compile Include="...">` `DarkCrossroad.Runtime.csproj` / `DarkCrossroad.EditModeTests.csproj`, `.meta` рядом (guid — случайные 32 hex) по образцу; новые `.asset` — валидный YAML + `.meta` (см. успешные `ItemCatalog.asset` и `WorldResourceConfig.asset`).
- Сцену `AutoMap.unity` и префабы не редактировать — runtime-бутстрапы/фабрики и `Resources`.
- Коммиты атомарные, conventional commits на русском, без push. В конце — `docs/improvement/FIXER_ROUND_2B_REPORT.md` (статусы, файлы, коммиты, как проверено, риски) и обнови `STATE.md`, закоммить `docs(...)`.
- Пиши осмысленные EditMode-тесты на чистую логику; существующие тесты не ослабляй. Оркестратор прогонит все EditMode-тесты в Unity после раунда.

---

## R2-4 (сначала, S2): R1-6a — ядро удержания «Знамение Небес»

Подробности и числа — `CRITIC_ROUND_2.md` §R2-4 и `CRITIC_ROUND_1.md` §E. Ниже — обязательный минимум.

### 1. Чистая модель `RetentionState` (+ `RetentionOmen`, `RetentionConfig`)
- Дата: локальный `dayKey = DateTime.Now.ToString("yyyy-MM-dd")`; для тестов методы принимают дату/`dayKey` аргументом. `weekKey` — ISO-неделя (для опционального R2-6).
- Омен дня: детерминированный FNV-1a32 от `dayKey + ":" + seed` `% 4` (не `string.GetHashCode`), `seed` — из сохранения/конфига. Эффект активен только при `omenDayKey == today`.
- 4 омена:
  0. «Час Ясного Неба» — опыт Ци в медитации ×1.20.
  1. «Час Тихого Дао» — очки Дао в медитации ×1.20.
  2. «Час Прозрения» — Прозрение в медитации ×1.25.
  3. «Час Небесной Печи» — шанс алхимии +0.10 (аддитивно, кламп к `MaxChance`).
- Перековка знамения: 20 камней, 1 раз/день, следующий омен детерминированно `(omenId + 1 + seed % 3) % 4` (без сейв-скама), сохраняет `omenDayKey`/`omenId`.
- Часовой откат (`today < lastSeenDayKey`): не начислять повторные награды/сбросы, показывать признак «Часы мира сбиты» (флаг состояния), не ломать сохранение.

### 2. Ежедневные «Испытания Знамения» (4 задания, сброс в 00:00)
| ID | Название | Цель | Источник | Награда |
|---|---|---|---|---|
| `meditate_60` | Дыхание Небес | 60 с медитации | `MeditationController.IsMeditating` (накопление `Time.deltaTime` в сервисе) | 8 камней |
| `cast_8` | Искусство Дао | 8 успешных применений способностей | `AbilitySystem.OnAbilityActivated` | 8 камней |
| `xp_120` | Шлифовка Ци | +120 опыта Ци | `CultivationSystem.OnExperienceQiChanged` (дельта `current-last`, отрицательные игнорировать) | 10 камней |
| `brew_1` | Печь и трава | 1 варка (успех или провал) | `AlchemyService.OnCrafted` | 12 камней |

- Прогресс капается целью; награды забираются вручную (`TryClaimTask`), один раз; «Печать дня» при 4/4 → +12 камней (`TryClaimSeal`). Всего 50 камней/день.
- Прогресс идёт автоматически, лишних подтверждений нет; сохранять при завершении задачи/заборе/покупке/смене дня/выходе/паузе/потере фокуса (не чаще 1 записи в секунду).

### 3. Серия «Непрерывность Пути»
- При входе в новый день: `lastSeen == вчера` → `streak+1`; разрыв ≥2 дней → `streak=1`; тот же день → без изменений. При первом дне — `streak=1`.
- Авто-начисление 1 раз/день по циклу 1–7: **5, 5, 8, 8, 12, 12, 25** камней (далее цикл повторяется; `streak` показывать числом).
- Без штрафов за пропуск, кроме сброса серии до 1.

### 4. Лавка Скитальца Дао (покупка через `Inventory.AddItem`)
Товары (все `itemId` есть в `ItemCatalog`; проверь точные ID в ассетах):
- `pill.qi.return.normal` — 10 камней, 3/день
- `pill.healing.normal` — 12, 3/день
- `res.herb.mortal` ×2 — 6, 3/день
- `res.herb.spirit` — 16, 2/день
- `res.ore.jade` — 20, 2/день
- `res.core.beast` — 28, 2/день
- `res.essence.golden` — 35, 1/день
- `pill.enlightenment.normal` — 30, 1/день
- Семена Дао: `seed_fire`, `seed_body`, `seed_thunder` — 120 каждое, лимит «1 раз на сохранение» каждое
- Перековка знамения — 20, 1/день (отдельное действие, не товар)
- Опционально в R2-6: `pill.breakthrough.veins` — 90, 1/нед.

Правила покупки: проверить `stones >= price`, лимит, место в инвентаре; затем списать камни, выдать предмет; при любой неудаче ничего не списывать/не выдавать. После успешной покупки — сохранить retention и принудительно сохранить инвентарь (`AutoMapPersistenceBootstrap.Instance?.SaveSystem?.SaveInventory()` или доступный API). Никаких реальных денег/случайности.

### 5. Сохранение `RetentionStore`
- Файл `Application.persistentDataPath/retention_save.json`, `RetentionSaveData` с `version = 1` (или текущая версия = 1), поля: `seed`, `dayKey`, `lastSeenDayKey`, `stones`, `streak`, `omenDayKey`, `omenId`, `omenRerolledToday`, `taskProgress[4]`, `taskClaimed[4]`, `daySealClaimed`, `streakClaimedToday`, `weekKey`, `weeklyProgress[3]`, `weeklyClaimed[3]`, `shopDailyBought` (список `id:count` или массивы, совместимые с JsonUtility), `weeklyRareBought`, `daoSeedBought[3]`.
- Атомарная запись `.tmp` → `File.Replace`/`.bak` с fallback копированием (по образцу `InventorySaveStorage`), чтение основной → `.bak` при ошибке/битом JSON, иначе новый state; битый JSON не роняет игру. JsonUtility не умеет словари — используй списки/массивы.
- Обратная совместимость: нет файла — новый state (`version=1`, день 1, пустые прогрессы, омен от даты и seed); неизвестные поля игнорируются.

### 6. `RetentionService` и хуки
- `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`, только AutoMap (`WorldBootstrap.Active != null`), порядок после persistence (например `[DefaultExecutionOrder(-70)]`); ждёт `CultivationBootstrap.Instance` с `Cultivation != null` (корутина до 5 с, как `TutorialBootstrap`), подписывается на события с отпиской в `OnDisable/OnDestroy`.
- Место для накопления секунд медитации — `Update` (пока `IsMeditating`), накапливать `Time.deltaTime` (учитывай, что при `timeScale=0` `deltaTime=0` — ок).
- Проверка смены даты раз в 30 с (игра может висеть через полночь): сброс заданий/омен, серия; пересчёт множителей.
- **Множители омена:** в `MeditationController.TickRoutine` (~332-356) добавить внешние множители (свойства `ExternalXpMultiplier`, `ExternalDaoMultiplier`, `ExternalComprehensionMultiplier`, дефолт 1) и применять к начислению опыта Ци / очков Дао / Прозрения; в `AlchemyService.ComputeChance` (~46-62) добавить `ExternalSuccessBonus` (дефолт 0, аддитивно, кламп к `MaxChance`). Сервис выставляет/сбрасывает их при смене омена/даты/уничтожении. Не ломай существующие формулы/тесты (`MagicBalanceTests` и др.).
- События-источники: проверь фактические имена/сигнатуры в коде (`AbilitySystem.OnAbilityActivated`, `CultivationSystem.OnExperienceQiChanged`, `AlchemyService.OnCrafted`, `MeditationController.IsMeditating`). Если события нет — добавь его в правильной точке (например, только при успешной активации) и не ломай существующих подписчиков. Учитывай, что `AlchemyService` может быть не создан до старта — подписывайся, когда появится (`CultivationBootstrap.Instance?.AlchemyService`).
- Методы для UI/тестов: `TryClaimTask(taskId/index)`, `TryClaimSeal()`, `TryBuy(shopEntryId)`, `TryRerollOmen()`, `TryClaimWeekly(index)` (если R2-6), `OnChanged` событие/свойства состояния; покупка должна работать в EditMode-тестах с переданным `Inventory` (не завязываться только на сцену/синглтон).
- `RetentionConfig` — ScriptableObject в `Assets/Resources/Retention/RetentionConfig.asset` (ссылки на `ItemData` для товаров, ID, цены, лимиты, цели, награды, `seed` по умолчанию). Все 12+ предметов должны существовать в `ItemCatalog`; при отсутствии конфига — понятная ошибка/безопасный фолбэк (не краш).

### 7. Тесты (`Assets/Tests/EditMode/RetentionTests.cs`, `RetentionAssetTests.cs`)
1. `SameDay_DoesNotResetTasksOrGrantStreakTwice`.
2. `NextDay_ResetsTasks_AndIncrementsStreak_WhenConsecutive`; `GapTwoDays_ResetsStreakToOne`.
3. `ClockRollback_DoesNotGrantRewardsOrDuplicateStreak`.
4. `Omen_IsDeterministicForDateAndSeed`; повторный вызов в тот же день — тот же омен; `Reroll` меняет омен, тратит 20 камней и не чаще 1/день.
5. `TaskProgress_CapsAtTarget_AndClaimGrantsOnce`; `AllFourTasks_GrantsSealBonusOnce`.
6. `Shop_InsufficientStones_DoesNotDeductOrAddItem`; `Shop_RespectsDailyAndWeeklyLimits`; покупка кладёт предмет в `Inventory` (EditMode-интеграция).
7. `Weekly_ResetsOnMonday_AndKeepsProgressWithinWeek` (если R2-6; иначе — проверка `weekKey`/базового сброса, если реализовано).
8. `RetentionAssetTests`: `RetentionConfig` загружается из Resources, все `ItemData`-ссылки не null, цены > 0, цели > 0, ID заданий уникальны, все `itemId` товаров есть в `ItemCatalog`.
9. Проверка множителей омена на чистых расчётах/через публичные свойства (например, `ExternalXpMultiplier` = 1.2 для «Часа Ясного Неба», сброс в 1 при смене дня/уничтожении).

---

## R2-5 (после R2-4, S2): R1-6b — UI «Знамение Небес», HUD-чип, кнопка в паузе

Подробности — `CRITIC_ROUND_2.md` §R2-5. Используй существующие runtime-фабрики/тему (`CultivationUIFactory`, `InventoryTheme`/панели, `TutorialPauseMenuHook`, `GameMenuController.OpenPanel/NotifyClosed`, `PauseCoordinator`). Сцену/префабы не правь.

1. **`RetentionHudChipUI`** (runtime-панель под существующим Canvas): тёмная панель + золотая рамка; якорь **top-right ниже миникарты** (миникарта ~200×200 px, смещение ~(-12, -224), размер ~360×72). Строки: «Знамение: <название> · до 23:59» и «Духовные камни: N · Серия: K дн.». Обновление по событию `OnChanged` и раз в 30 с, без аллокаций каждый кадр; в бою чип информационный (клик не обязателен). Не перекрывать хотбар/бой.
2. **`RetentionPanelUI`**: модальная панель ~1000×650, затемнение с `raycastTarget`, вкладки «Сегодня» и «Лавка»:
   - «Сегодня»: карточка омена (название, описание, эффект, таймер сброса), 4 строки заданий с прогресс-барами (`CreateBar`), кнопки «Забрать»/«Забрать всё», блок «Печать дня», 7 меток серии (подпись «Серия: N дн. · награда сегодня +X»).
   - «Лавка»: сетка товаров (название, цена, остаток лимита, кнопка «Купить»), счётчик камней, строка причины недоступности (нехватка камней/мест/лимит). Обновление только по событиям/вкладкам, не в `Update` каждый кадр.
   - Вход/выход: `PauseCoordinator.Acquire("RetentionPanelUI")`/`Release` (не писать `Time.timeScale` вручную), `GameMenuController.Instance?.OpenPanel(gameObject)`/`NotifyClosed(gameObject)` для стека Esc, `OnDestroy` освобождает владельца; курсор возвращать штатным `NotifyClosed`.
   - **Блокировка ввода:** добавь состояние панели в `CultivationUIRoot.IsInputBlocked` (или общий `RetentionService.IsPanelOpen`), чтобы B/Tab не запускали медитацию/культивацию под оверлеем.
   - При открытии панели из паузы корректно закрывай паузу/меню как существующие хуки; при повторном Install — защита от дубля.
3. **`RetentionPauseMenuHook`**: по образцу `TutorialPauseMenuHook` клонируй кнопку «Обучение»/«Инвентарь» в `PauseMenu/Кнопки`, текст «Знамения», размести без наложения (проверь, что `TutorialPauseMenuHook.ResetPauseMenu` её не скрывает), по клику закрой паузу (`UiManager` при `IsOpen`) и открой панель через `RetentionPanelUI`. Защита от дубля.
4. **`RetentionPanelModel`** (чистый C#): форматирование строк омена/таймера/заданий/цены/лимита/доступности кнопок (камни, место, лимит, готово/забрано/все 4 → печать) — покрой `Assets/Tests/EditMode/RetentionUiTests.cs`. UI-класс только строит/обновляет элементы по модели.
5. Тексты на русском, без экзотических символов, не полагаться на отсутствующие в TMP-шрифте эмодзи (используй «·», «×», «—»).

**Приёмка 2B:** 4 × `dotnet build` — 0 ошибок; новые тесты `RetentionTests`, `RetentionAssetTests`, `RetentionUiTests` (и `RetentionWeeklyTests`, если R2-6) компилируются и логически зелёные; существующие тесты не сломаны. В конце отчёт `FIXER_ROUND_2B_REPORT.md` + `STATE.md`, коммиты. Оркестратор затем запустит Unity EditMode-тесты и ревью Критика.

## R2-6 (опционально, только после зелёных R2-4/R2-5)
Недельные «Испытания Луны» (3 цели: 600 с медитации → 25, 40 кастов → 25, 3 варки → 30 камней; сброс в понедельник 00:00 локального времени), вкладка «Путь» в `RetentionPanelUI`, редкий товар недели `pill.breakthrough.veins` 90 ×1/нед (и/или детерминированная ротация 3 дневных товаров), офлайн-сводка/тост при смене дня — по желанию, если R2-4/R2-5 уже готовы и закоммичены. Базовые числа R2-4 не меняй; покрой `RetentionTests` (сброс недели, лимиты, ротация детерминирована датой). Если не делаешь — явно напиши в отчёте «R2-6 перенесено».
