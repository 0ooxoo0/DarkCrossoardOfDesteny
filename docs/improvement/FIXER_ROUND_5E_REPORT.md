# Отчёт Исправителя — Раунд 5E: единая библиотека знаний (Codex) с hover-ссылками

Основание: `docs/improvement/FIX_BRIEF_ROUND_5E.md`, `ROUND_5_CONTEXT.md` (п. 13), `CRITIC_ROUND_5.md` (C5-16, 3.12, 5E-1..5E-2).
Дата: 19.12.2026. Состояние на входе: 557/557 EditMode (заявлено оркестратором), 5A–5D не откатывались.

## Статусы задач

- **5E-1. Ядро Codex — Done.**
- **5E-2. Интеграция Codex в существующий UI — Done (MVP по пунктам 1–7 брифа).**

## Что сделано

### 5E-1. Ядро Codex (коммит `2f541f79`)

Новые файлы в `Assets/Scripts/Codex/` (+ `.meta`, добавлены в локальный `DarkCrossroad.Runtime.csproj`):
- `CodexEntry.cs` — `CodexCategory` (12 категорий: Предметы/Ресурсы/Техники/Дао/Семена/Знамения/Испытания/Станции/Статусы/Враги/Книги/Прочее), русские названия `CodexCategoryInfo`, `CodexEntry` (`id`, `title`, `category`, `summary`, `body`, `icon`, `relatedIds`), `CodexIds` — единые стабильные id (`item.*`, `technique.*`, `dao.*`, `seed.fire/body/thunder`, `omen.*`, `trial.*`, `shop.*`, `recipe.*`, `book.*`, `station.*`, `status.*`, `enemy.*`, обзорные `dao.paths`, `technique.overview`, `omen.overview`, `seed.overview`).
- `CodexDatabase.cs` — `ScriptableObject` (`Resources/Codex/CodexDatabase.asset`), `Load()` с fallback `CreateDefault()`, `EnsureBuilt()`, `TryGet`/`Find`/`Has`, `Search(category, query)` без учёта регистра, `Configure`/`Add`, уникальность id, сброс кэша.
- `CodexDatabaseBuilder.cs` — сборка статей из реальных данных: все 58 `ItemData` из `ItemCatalog` (`item.<itemId>`, русские фолбэки для старых англоязычных ассетов, тип/стак/цена/теги, эффекты пилюль/свитков/семян, ссылки на технику/путь), 3 алиаса семян (`seed.fire/body/thunder`), все 76 техник из `CultivationConfig.DaoPaths` (включая `Tree_*` с пометкой «Экспериментальный эффект»; тип/ранг/требования/цена очков/Ци/КД/доставка/дальность/щиты «Поглощает урон (ближний/дальний)»/пассивы), 5 путей Дао (`dao.sword/fist/body/fire/thunder`: как открыть, уровни/очки, техники, семена), 4 омена (`omen.clear_sky/quiet_dao/insight/heavenly_furnace`), 4 ежедневных испытания + 3 недельных (`trial.*`), 12 товаров лавки (`shop.*`), `status.streak`, `status.day_seal`, `status.spiritual_stones`, 5 рецептов алхимии (`recipe.*`: ингредиенты/результат/шанс/требования), 7 книг из `BookCatalog` (`book.*`), ручные статьи станций (`station.alchemy`, `station.altar`), статусов (`status.qi`, `status.shield`, `status.qi_surge`, `status.qi_deviation`, `status.severing`, `status.comprehension`, `status.realm`, `status.meditation`, `status.dao_points`, `status.breakthrough`), врагов (`enemy.swarm_spider`, `enemy.animal.boar/sheep/horse`, `enemy.dummy`), обзоров. Числа согласованы с `CultivationConfig`, `MeditationRiskConfig`, `AlchemyConfig`, `RetentionConfig` (5 рецептов/60 камней/20 за перековку/12 за печать/50 в день и т.д.).
- `CodexRichText.cs` — `Link(id, text)` → `<link="codex:id"><color=#C8A45C><u><b>text</b></u></color></link>`, `Linkify` (`[[codex:id|текст]]`/`[[codex:id]]`/`[[id|текст]]`), `ResolveLinkId` (снимает `codex:`), `StripCodexLinks`.
- `CodexLinkBinder.cs` — компонент на `TMP_Text`: в `Update` только при доступном курсоре (свободный/видимый/Alt/открытая панель), `TMP_TextUtilities.FindIntersectingLink` + `GetLinkID`, кэш последнего id (без лишних аллокаций), hover → `CodexTooltipUI.Show/Follow`, ЛКМ → `CodexPanelUI.Open(id)`, `ClearHover`, `Attach`, статический `ResolveLinkId`; в Locked-режиме боя ссылки не перехватывают ввод.
- `CodexHoverTarget.cs` — hover/клик-цель для кнопок/строк/иконок (`IPointerEnter/Exit/Click`, `Configure`, `Attach`).
- `CodexTooltipUI.cs` — ленивый Canvas (sortingOrder 650, выше HUD/панелей/туториала 500), `raycastTarget=false`, тёмная панель с золотой рамкой: категория, заголовок, summary, «Клик — открыть статью», следование за курсором с клэмпом, скрытие при уходе/Alt/закрытии; безопасные static `Hide/Follow/Show`.
- `CodexPanelModel.cs` — чистая модель: фильтр по категории/поиску, список категорий, `ComposeArticleText` (body + «Связанные статьи» кликабельными ссылками), `ResolveInitialEntryId`, `FormatMeta`.
- `CodexPanelUI.cs` — ленивая модальная панель 1000×650 (Canvas sortingOrder 600): заголовок «Библиотека знаний», поиск `TMP_InputField`, вертикальные категории, прокручиваемый список статей, статья (заголовок/категория/прокручиваемый текст с `CodexLinkBinder` — ссылки внутри статьи открывают связанные статьи), «← Назад» (история переходов), ×, Esc через `GameMenuController`, `PauseCoordinator.Acquire("CodexPanelUI")/Release`, `GameMenuController.OpenPanel/NotifyClosed`, курсор `None/visible`, `OnDestroy` освобождает владельца; статический `Open(id)`, `CloseIfOpen()`.
- `CodexRuntimeBootstrap.cs` — прогрев базы `AfterSceneLoad` (панель/тултип создаются лениво).
- `Assets/Resources/Codex/CodexDatabase.asset` (+ folder `.meta`): пустой ассет-контейнер, `Load()`/`EnsureBuilt()` наполняют его данными из реальных источников (data-driven, без гигантского ручного YAML).
- `Assets/Tests/EditMode/CodexTests.cs` (+ `.meta`): 9 тестов — загрузка/ручные статьи, покрытие всех предметов/техник/5 Дао/семян/оменов/испытаний/лавки/рецептов/книг, уникальность и заполненность всех статей, поиск/фильтр без учёта регистра, `Link/Linkify/ResolveLinkId/StripCodexLinks`, `CodexPanelModel`, сборка при null-источниках, описания эффектов семян/свитков/пилюль, null-guard'ы тултипа/панели/hover-цели.
- `Assets/Tests/EditMode/DarkCrossroad.EditModeTests.asmdef`: добавлена ссылка `Unity.TextMeshPro` (нужна тестам для обращения к `CodexLinkBinder`).

### 5E-2. Интеграция (коммиты `224e4c37`, `b47e10f7`, `dbef789f`)

1. **Туториал** (`TutorialContent.cs`, `TutorialController.cs`, `224e4c37`):
   - Ключевые термины оформлены маркерами `[[codex:id|текст]]` (видимый текст сохранён 1:1, чтобы не ломать проверки 5D): Ци, путь Дао, реалм, техники/слоты 4–5, Прозрение, медитация, очки Дао, Семена Дао, Знамения Небес, Знамение дня, Печать дня, духовные камни, Непрерывность Пути, Лавка Скитальца Дао, Срыв Ци, Прорыв, Алтарь, алхимическая печь, свиток.
   - `TutorialController.RefreshUI` применяет `CodexRichText.Linkify` к `bodyLabel`/`objectiveLabel`; на оба текста повешен `CodexLinkBinder`; сброс hover при смене шага.
2. **«Знамения Небес»** (`RetentionPanelUI.cs`, `224e4c37`):
   - Заголовок омена → `omen.*`; названия ежедневных испытаний → `trial.*`; названия товаров лавки → `shop.*` (количество остаётся обычным текстом); названия недельных испытаний → `trial.weekly_*`; строка серии → `status.streak`; строка духовных камней (header/лавка) → `status.spiritual_stones`; подсказка перековки → `omen.overview` + «Перековка знамения».
   - `CodexLinkBinder` повешен на заголовки строк/лейблы; кнопки «Купить»/«Забрать»/вкладки не затронуты — ссылки только на текстовых подписях. Добавлены чистые helper'ы `FormatOmenLinkTitle`/`FormatTaskLinkTitle`/`FormatShopLinkTitle`/`FormatWeeklyLinkTitle`/`FormatStreakLinkLine`/`FormatStonesLinkLine`/`FormatRerollReasonLink`.
3. **Скиллы/Древо/Культивация** (`SkillListUI.cs`, `DaoTreeUI.cs`, `CultivationUI.cs`, `b47e10f7`):
   - `SkillListUI`: название техники → `technique.<id>`, школа/тип → `dao.<type>`, `CodexLinkBinder` на обеих подписях; кнопки «Изучить»/«В слот 4/5»/«Снять» не изменены.
   - `DaoTreeUI`: заголовок дерева декорируется ссылками (`dao.*`, «очков» → `status.dao_points`, «Медитация» → `status.meditation`, «Алтаря» → `station.altar`, для закрытого пути — `seed.<type>`); подсказки (`ShowHint`) получают ссылку на Семя Дао/Алтарь; название узла → `technique.<id>`; `CodexLinkBinder` на заголовке/подсказке/названиях узлов. Чистые helper'ы `DecorateTreeHeader`/`DecorateTreeHint`.
   - `CultivationUI`: `ОПЫТ ЦИ`/название реалма/«Бонусы реалма» → `status.realm`, «Прозрение» → `status.comprehension`, «СОЗВЕЗДИЯ ДАО» → `dao.paths`; у каждой карточки Дао добавлена кнопка «?» (открывает `dao.<type>`, не перехватывает клик активации пути); подсказки о закрытом пути содержат ссылку на Семя Дао; `DecorateSeedHint`.
   - Гостевой режим `DaoSettingsPanelUI` работает без изменений (встроенные `SkillListUI`/`DaoTreeUI`/`AlchemyPanelUI` используют те же ссылки; Codex-панель открывается поверх и корректно возвращает к «Настройкам Дао»).
4. **Инвентарь/тултипы** (`InventoryTooltipUI.cs`, `InventoryPanelUI.cs`, `b47e10f7`):
   - `InventoryTooltipUI.FormatName` оформляет имя золотой подчёркнутой жирной ссылкой-стилем `item.<id>`; `FormatDescription` добавляет понятный эффект для пилюль/зелий (числа HP/Ци/опыта/Прозрения), а для семян/свитков/книг/материалов не дублирует уже понятное описание (защита от переполнения тултипа 340×190).
   - `InventoryPanelUI`: рядом с кнопкой закрытия создаётся кнопка «?» (`OpenSelectedCodex()` → `item.<itemId>` выбранного слота), активна только при выбранном предмете; drag&drop/клики/кнопки «Использовать/Выбросить/Удалить» не тронуты. Клик по статье из инвентаря корректно возвращает в инвентарь (стек `GameMenuController`, пауза инвентаря сохраняется).
5. **Алхимия** (`AlchemyPanelUI.cs`, `b47e10f7`):
   - Заголовок выбранного рецепта → `recipe.*` (ссылко-стиль + `CodexLinkBinder`), ингредиенты и строка «Результат: …» в деталях рецепта → `item.*`; кнопка «?» открывает статью выбранного рецепта (или `station.alchemy`, если рецепт не выбран); `SetHint` применяет `Linkify` к подсказке (ссылка на статье печи работает и в гостевом режиме «Настройки Дао» → «Крафт»).
6. **Станции** (`AlchemyStation.cs`, `b47e10f7`):
   - Подсказка у печи по умолчанию: `E — алхимия · [[codex:station.alchemy|подробнее о Печи]]` (Linkify в `AlchemyPanelUI.SetHint`, кликабельна в Alt-режиме/свободном курсоре). Для Алтаря отдельной текстовой подсказки `[E]` в UI нет — статья `station.altar` и ссылки на неё покрыты карточками туториала («Медитация», «Культивация и Дао», «Лут и взаимодействие») и панелями (Древо/Культивация).
7. **Тексты/тесты:** видимый текст туториала сохранён, старые проверки `TutorialTests`/`TutorialPersistenceTests` логически зелёные; добавлен `CodexIntegrationTests.cs` (7 тестов): ссылки в туториале после Linkify ведут на существующие статьи и покрывают ключевые термины; id предметов/испытаний/лавки/оменов/недельных/рецептов/книг существуют; helper'ы ссылок «Знамений» дают валидные `omen.*/trial.*/shop.*/status.*`; декорирование заголовков/подсказок Древа и Культивации; ссылки/эффекты тултипа инвентаря; ссылка рецепта и состав статьи алхимии; безопасность `CodexHoverTarget`/`CodexLinkBinder` без сцены.

## Коммиты
- `2f541f79` — `feat(codex): добавить ядро библиотеки знаний, ссылки и панель статей` (5E-1: ядро, ассет-контейнер, `CodexTests`, ссылка `Unity.TextMeshPro` в тестовом asmdef).
- `224e4c37` — `feat(codex): добавить ссылки в туториал и панель «Знамения Небес»` (5E-2 п. 1–2).
- `b47e10f7` — `feat(codex): добавить ссылки в скиллы, древо Дао, инвентарь и алхимию` (5E-2 п. 3–6).
- `dbef789f` — `test(codex): покрыть интеграцию ссылок в туториале, знамениях и UI` (`CodexIntegrationTests`).
- docs-коммит отчёта/STATE — отдельным `docs(improvement)`.

## Как проверено
- `dotnet build` всех 4 проектов (`ThirdParty`, `World`, `Runtime`, `EditModeTests`) — **0 ошибок**; в `Runtime` единственное старое предупреждение `CS0414` (`PlayerController.comboQueued`), новых предупреждений нет. Новые `.cs` добавлены в локальные `.csproj` (`.gitignore`), у всех файлов и новых папок есть `.meta`.
- Unity-тесты/импорт в этом этапе не запускались (по брифу — оркестратор после этапа). Ожидается **573 EditMode-теста** (557 прежних + 9 `CodexTests` + 7 `CodexIntegrationTests`); существующие текстовые проверки туториала/«Знамений»/ассетов сохранены логически (видимый текст не менялся).
- Чужие незакоммиченные файлы (`LiberationSans SDF - Fallback.asset`, `World/POI/TestEffects*`, `Editor/`) не трогались и не коммитились; 5A–5D не откатывались; `BookCatalog`/книжные тексты не изменялись (только читаются в `CodexDatabaseBuilder`).

## Риски и что осталось
- **Требуется прогон Unity**: импорт новых `.cs`/`.meta` и `Resources/Codex/CodexDatabase.asset`, EditMode-набор (573), Play Mode-проверка hover/клика в туториале/«Знамениях»/«Скиллах»/«Древе Дао»/инвентаре/алхимии, Esc/возврат курсора и паузы, скрытие HUD под Codex-панелью.
- `CodexDatabase.asset` намеренно пустой контейнер: база собирается в рантайме/EditMode из реальных ассетов (`ItemCatalog`, `CultivationConfig`, `RetentionConfig`, `AlchemyConfig`, `AlchemyRecipes`, `BookCatalog`). Если в билд не попадут какие-то исходные ассеты — соответствующие статьи пропадут; сейчас все они уже лежат в `Resources` или ссылаются из `CultivationConfig.asset`/`ItemCatalog.asset`.
- Визуальная проверка новых подчёркнутых/жирных ссылок в существующих панелях не выполнялась: возможны мелкие переносы строк в плотных блоках (тултип инвентаря, `bonusLabel` культивации, заголовок Древа с `TextOverflowModes.Ellipsis`). Тултип инвентаря не кликабелен по наведению (он следует за курсором и не принимает raycast) — статья предмета открывается новой кнопкой «?» рядом с закрытием инвентаря; имя предмета визуально оформлено ссылкой.
- `TMP_InputField` в панели Codex создаётся кодом впервые в проекте (в рантайме не проверялся визуально); при необходимости оркестратор может подправить размеры/каретку после Play-прогона.
- Отдельной подсказки `[E]` у Алтаря с кликабельной ссылкой нет (в `Altar` нет UI-подсказки) — покрыто туториалом и статьёй `station.altar`.
- Порядок Canvas: Codex-панель `sortingOrder=600` (выше туториала 500), тултип `650` (выше панели); при открытии из `DaoSettingsPanelUI`/«Знамений»/инвентаря стек `GameMenuController` и `PauseCoordinator` возвращают контекст корректно по коду, но требует Play-подтверждения.
