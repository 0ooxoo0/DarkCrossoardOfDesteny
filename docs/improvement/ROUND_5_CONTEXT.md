# Раунд 5 — большой пакет претензий пользователя (19.12.2026)

Пользователь ушёл спать и дал полное разрешение работать автономно, тщательно и итеративно: «запускай постоянно критика и исправителя с промтами, делегируй обязанности, делай до победного, пока критик не перестанет находить баги и недочёты; если при тестировании всплывают баги других систем — обязательно исправляй». Экран/ввод Unity разрешены (оркестратор может запускать Play Mode, снимать скриншоты, проверять вживую).

## Состояние проекта на входе
- После Раундов 1–3 и ручного плейтеста (`PLAYTEST_ROUND_4.md`): EditMode-тесты 451/451, сборка 4 проектов 0 ошибок (старое предупреждение `CS0414` в `PlayerController.comboQueued`), рабочее дерево до появления правок пользователя было чистым (последний коммит `ef672087`).
- **Незакоммиченные правки пользователя в рабочем дереве (НЕ откатывать, сохранить и учитывать):**
  - `Assets/Scripts/Combat/WeaponManager.cs`, `Assets/Scripts/CombatSystem/CombatHitbox.cs`, `Assets/Scripts/Combat/CombatFeedback.cs`, `Assets/Player.prefab`, `Assets/Magic/FihtEffect/Blue Impact.prefab`, `Red Impact.prefab` — добавлена система критических ударов (`criticalChance`/`criticalDamageMultiplier`, `ConfigureCritical`, `IsCritical`, `criticalEffect` в `CombatFeedback`), в `Player.prefab` назначены `impactEffect = Red Impact` и `criticalEffect = Fire Impact`, в `WeaponManager` криты применяются к хитбоксам.
  - Неотслеживаемые `Assets/Scripts/World/POI/TestEffects.cs`, `Assets/Scripts/World/POI/Editor/TestEffectsEditor.cs` (+`.meta`, `Editor.meta`) — экспериментальный инструмент пользователя для переключения префабов эффектов; не коммитить и не трогать без необходимости.
  - На момент проверки `dotnet build DarkCrossroad.Runtime.csproj` с этими правками проходит (0 ошибок, 1 старое предупреждение).
- Unity Editor 6000.2.10f1 запущен в фоне, сцена `AutoMap`, MCP доступен (`DarkCrossoardOfDesteny@430780951c306dcb`), Play Mode выключен.
- Существующая документация/промты: `docs/improvement/00_CONTEXT.md`, `PROMPT_CRITIC.md`, `PROMPT_FIXER.md`, `STATE.md`, отчёты `CRITIC_ROUND_1..4.md`, `FIXER_ROUND_*_REPORT.md`, `PLAYTEST_ROUND_4.md`. Все прежние фичи и тесты (451 EditMode) должны оставаться рабочими.

## Претензии и требования пользователя (дословно по смыслу, разбито на пункты)

### 1. Пауки (SwarmSpider / SwarmSpiderSpawner)
- Сейчас пауки «ходят только по кругу» (орбита вокруг игрока).
- Должны **спавниться в невидимых зонах на расстоянии**, **по несколько штук (немного)** — группы по 2–4 в скрытых/удалённых зонах вокруг игрока, затем идти к игроку/вести себя как назойливые твари, а не кружить по орбите. Нужны понятные зоны спавна (вне поля зрения/на дистанции), лимит групп/особей, деспавн при удалении, сохранение раздавливания и анимаций.

### 2. Камера
- Должна быть **более отзывчивой**.
- Сейчас при повороте «ходит из стороны в сторону, слишком сильно распласталась» — убрать инерцию/запаздывание/болтанку вращения камеры (сейчас в `BazeCharacterRotation` есть `smoothTime`, `rotationSmoothTime`, сглаживание позиции/поворота; проверить также occlusion/ground clamp и активную камеру в Player.prefab/AutoMap). Поворот от мыши должен быть быстрым, предсказуемым, без «плавания» и паразитного возврата. Сохранить отсутствие застревания в геометрии/работающие настройки чувствительности.

### 3. Магия и прицеливание (комплекс)
- **Камера при прицеливании магии** должна чуть-чуть сдвигаться **влево** (shoulder-offset), чтобы персонаж не закрывал траекторию/цель. Сдвиг плавный, возвращается после выхода из прицела, не ломает коллизии/окклюзию.
- **Анимации:** при прицеливании/движении с магией — статическая (loop) анимация ходьбы с магией; при касте — анимация использования магии. Пользователь разрешил Mixamo, но в проекте уже есть локальные ассеты: `Assets/Assets/HumanLowPoly/Art/Animations/Animations_Starter_Pack/Combat/CastingLoop.fbx`, `SpellCast.fbx`, `IdleCombat.fbx`, `BlockingLoop.fbx`, `Buff.fbx` и `Movement/*` — проверить совместимость с ригом игрока (`Player.prefab`, `Assets/PlayerAnimations/PlayerController.controller`, HumanLowPoly). Использовать локальные клипы/ретаргет/Animator/Playables, если подходят; не тянуть внешние файлы без необходимости.
- **Точка отправки и расчёты от руки:** все радиусы/траектории/точка старта магии (снаряды, зоны, луч и т.п.) должны считаться **от руки**, испускающей магию; сама летящая магия (у которой есть траектория и точка отправки) должна **испускаться из руки**. Проверить `AbilitySystem.ResolveMuzzle`/`MagicProjectile`/`MagicAimPrediction`/`MagicBallistics`, `CultivationCastController`, `CultivationAbilityBridge`, `MagicAimController`.
- **Магия в руке:** в руке во время прицеливания/каста должна быть видна магия — использовать прикреплённые эффекты огня: `Assets/Magic/Fire/Blue Fire.prefab`, `Pixel Fire.prefab`, `Real Fire.prefab` (привязать к руке/кости, масштаб/своевременное включение-выключение, не спамить эффектами).
- **Взрыв:** в месте взрыва (огненный шар/заклинание с взрывом, особенно при убийстве цели) использовать `Assets/Magic/2Dammage/Toon Explosion.prefab`. Не делать полноэкранную вспышку (см. п. 9).
- **Заклинания щита (shield):** добавить активное заклинание(я) щита, защищающее от **ближних и дальнобойных атак**. Использовать прикреплённые префабы щитов: `Assets/Magic/Shield/Fire Shield.prefab`, `Sand Shield.prefab`, `SciFi Shield.prefab`, `SciFi Shield 2.prefab`, `Water Shield.prefab`. Продумать механику (время действия, поглощение/блок урона, стоимость Ци/КД, визуал вокруг игрока, блокировка урона в `PlayerHealth`/`CombatHitbox`/`MagicProjectile`/`MagicZone` и т.п.), доступность игроку и тесты.
- **Пассивный trail за оружием:** добавить trail-эффект за оружием (меч, кулаки и т.д.) — использовать префабы `Assets/Magic/Trail/Fire Trail.prefab`, `Ghost Trail.prefab`, `Ice Projectile.prefab`, `Pink Trail.prefab`; корректно крепить к оружию/кулакам, включать при замахе/движении/экипировке, не ломать смену оружия.
- **Зона поражения при прицеливании без опоры:** если игрок целится в небо/нет опоры под точкой попадания (пример: второй скилл, огненный шар), **зона поражения на земле должна отключаться** (не рисовать кольцо/наземную зону), при этом траектория/прицел могут оставаться. Исправить `MagicAimPreview`/`MagicAimPrediction`/`AimResolver` (сейчас при отсутствии земли зона проецируется/показывается).

### 4. Хват оружия
- «Нужно наладить систему держания меча в руке, чтобы меч держался как надо, а не криво (как сейчас)». Проверить `WeaponManager` (attach к `rightHand`, локальные позиция/поворот/масштаб), префаб меча/модели, возможно нужна калибровка grip-точки (в `WeaponData`/префабе/коде). Исправить для меча и проверить другие оружия/кулаки.

### 5. Alt-курсор и интерактивный HUD (как в Genshin)
- При **удержании Alt** показывать мышку (освобождать курсор, не блокировать клики), при отпускании — возвращать игровой захват; в этом режиме большинство объектов на экране интерактивны:
  - клик по **карте** (миникарта) → открывается полная карта; рядом с картой кнопки: **«Инвентарь»**, **«Настройки Дао»** — объединённая панель, где вместе **техники, Дао, крафт**;
  - клик по **HP** (полоса здоровья) → открывается окно **культивации** (не запускать медитацию, а только окно, где можно начать культивацию);
  - **меню подбора** интерактивно: у каждого предмета в списке есть кнопка **«Забрать»**, можно забрать конкретный предмет кликом;
  - **задания интерактивны** — прежде всего **«Знамения»**: клик по HUD-чипу/заданиям открывает панель «Знамения Небес» (и элементы внутри работают).
  - прочие видимые элементы HUD (хотбар, иконки, кнопки) — сделать интерактивными по возможности; не ломать боевой ввод, когда Alt не зажат.
- **Игровой UI должен скрываться при переходе в меню** (пауза/полноэкранные панели/меню — HUD: HP, Ци, бары, хотбар, миникарта, чип «Знамений» и т.п. — скрывать; при закрытии возвращать). Уточнить, какие панели считать «меню» (пауза, инвентарь, карта, настройки, культивация/знамения — как минимум pause/полноэкранные модалки; Critic должен предложить единое правило).
- Не ломать существующие `PauseStack`/`PauseCoordinator`, `RetentionPanelUI`, `PauseMenuButtonLayout`, туториал, `CultivationUIRoot.IsInputBlocked`.

### 6. Скиллы не активны / нельзя протестить
- Пользователь прислал скриншот окна «Скиллы» (Активные техники: 66; вкладки Техники/Пассивные/Древо Дао; строки Удар клинка, Стойка клинка, Дождь тысячи клинков, Beam Blue, Toon Beam Orange с кнопками «Снять», «В слот 4», «В слот 5»). Жалоба: **«скиллы не активные, их нельзя протестить»**.
- Нужно разобраться: почему техники не активны/не применяются/не наносят эффект, кнопки слотов не работают или требования блокируют; в окне «Скиллы» должно быть понятно, что доступно, и любую доступную технику можно назначить в слот и протестировать в бою визуально/по урону. Возможно, проблема в привязке слотов/`AbilitySystem`/`CultivationAbilityBridge`/требованиях/ресурсах Ци/оружии; также проверить, что 66 «активных техник» — не мусорные/недоступные дубли.

### 7. Атаки и магия должны наносить урон
- Сейчас, по словам пользователя, атаки и магия **не наносят урон**. Проверить реальную цепочку: ввод ЛКМ/слоты → `PlayerController`/`WeaponManager` → `CombatHitbox` (коллайдеры, `OnTriggerEnter`/Overlap, `LayerMask`, LOS, `team`, `DamageMultiplier`, `IsActive`, анимационные события) → `IDamageable.TakeDamage` у врагов/манекенов/животных; магия: `AbilitySystem` → `MagicProjectile`/`MagicZone`/`MagicBeam`/`MagicHitbox` → `CombatHitbox`/`TakeDamage`. Проверить и ближний бой, и все типы магии, и кулаки; добавить/починить EditMode/PlayMode-проверки и вручную подтвердить в Play Mode.

### 8. Вспышка на весь экран при уроне
- «При ударе и нанесении урона не должно быть гипер эффекта на весь экран (а то это будет ад эпилепсика в драках), просто должен быть небольшой эффект нанесения удара со звуком».
- Найти источник: `PlayerDamageFeedback` (full-screen Image flash, `flashAlpha`, `flashDuration`, Canvas order 500), возможные полноэкранные VFX/постэффекты/вспышки от `CombatFeedback`/`Red Impact`/`Fire Impact`, hit-stop/тряска; убрать/существенно уменьшить полноэкранные эффекты, оставить локальный небольшой эффект в точке удара + звук. Проверить, что `Red Impact`/`Fire Impact` не раздуты на весь экран.

### 9. Система подбора предметов (лут-контейнеры)
- Баг: навёл курсор на предмет → открылось окно лута; отвёл курсор → окно закрылось; **после этого оно больше не открывается**, что бы ни нажимал. Починить повторное открытие/наведение/выбор (проверить `LootPointerController` + `PointerGuard` + `LootPanelUI` + `LootKeyboardController` + `InputRemapManager` + состояние после `Hide`/`ReleaseSelection`/`IsApproaching`, повторные рейкасты, курсор, `raycastMask`, `OnStatus`).
- «Этот item (слот с предметом) имеет коллайдер, хотя это в корне неправильно» — убрать физический коллайдер с визуального предмета/слота (проверить `WorldLootContainer`, префабы дропа, слоты UI/3D-модели, `WorldLootService`), чтобы коллайдеры не мешали атакам/движению/рейкастам. При этом сам подбор по наведению должен работать через корректный слой/цель.
- Убедиться, что `LootPanelUI` строки интерактивны (см. п. 5): кнопка «Забрать» у выбранного предмета.

### 10. Выпадение ресурсов
- «Наладить выпадение ресурсов, например ...» — проверить и починить дроп ресурсов из узлов/манекенов/врагов/животных/сундуков: таблицы лута, `WorldLootService.TryDrop`, создание `WorldLootContainer`, визуальное появление на земле (не проваливается сквозь террейн, не улетает, коллайдеры корректны), подбор, сохранение в инвентарь. Убедиться, что ресурсы реально выпадают и их можно собрать; покрыть тестами/плейтестом.

### 11. Анимация медитации
- «То, как персонаж садится в медитацию — печально, выглядит вообще плохо; нужна анимация, как человек садится в позу лотоса и начинает медитировать».
- Проверить `MeditationController`/`MeditationScreenUI`/`PlayerAnimator`: сейчас, вероятно, просто выключается контроллер/меняется поза. Нужна убедительная поза лотоса (скрещённые ноги, руки на коленях/в жесте, плавный вход/выход, лёгкое дыхание/покачивание). Готового FBX медитации в проекте не найдено — можно сделать процедурную анимацию/позу через Humanoid-кости/`HumanPoseHandler`/`AnimationClip` или использовать подходящие локальные клипы; Mixamo недоступен без входа, но если есть способ — допустимо. Не ломать движение/бой после выхода из медитации.

### 12. Система Дао — понятность и прогрессия
- «Система Дао вообще не понятна, нет чёткой последовательной системы для пользователя: при медитации нет никакого прогресса; если прерву — возникает какая-то буря (бесполезная); ни один скилл не могу изучить; все пути закрыты; разблокировка через какие-то семена, которые фиг знает как найти».
- Нужно:
  - сделать понятную последовательную систему/подсказки в UI: что такое Дао, что даёт медитация, сколько очков/прогресса начислено за сессию, сколько до следующего уровня/техники, какие требования у техник;
  - во время медитации показывать реальный прогресс (очки Дао/опыт/Прозрение, заполнение, тики);
  - пересмотреть «бурю» при прерывании (сделать понятной/полезной/осмысленной или убрать бесполезный эффект, объяснить последствия; не оставлять «бесполезную бурю»);
  - обеспечить реальную возможность изучить первые техники (стартовые очки/снижение требований/открытый стартовый путь/ясные предпосылки — разобраться, почему все пути закрыты и ни один скилл не изучается; согласовать с п. 6);
  - семена Дао и разблокировка других путей: ясные источники получения (магазин/лавка, дроп, награды, туториал), понятные подсказки и запись в библиотеке знаний; не оставлять «фиг знает как найти».
  - Сохранить совместимость сейвов (старые `Cultivation.Save.v2`), тесты `SkillSystemTests`/`CultivationRulesTests` обновлять осмысленно.

### 13. Единая библиотека знаний (Codex) с hover-ссылками
- Создать **единую библиотеку знаний**: все объекты игры с описанием (предметы/ресурсы, техники, Дао/пути, семена Дао, знамения/испытания, станции — печь/Алтарь, статусы, книги, враги/животные/материалы и т.д.), откуда берётся информация.
- При упоминании объекта в текстах UI (например, «семя Дао») пользователь видит, что можно навести мышь: текст **подчёркнут, выделен другим цветом или более жирным шрифтом как ссылка**; при наведении во всплывающем дополнительном окне показывается вся информация об объекте. Реализовать через TMP `<link="id">`/link-обработчик или собственный компонент; поддержать hover в Alt-режиме/панелях (и по возможности клик для открытия статьи).
- Интегрировать ссылки минимум в: туториал, панель «Знамения Небес» (знамения, камни, лавка, семена, серия), окно «Скиллы»/Древо Дао (техники, Дао, семена, требования), инвентарь/тултипы предметов, окно алхимии/рецепты, подсказки у печи/Алтаря. Наполнить библиотеку реальными описаниями (из `ItemData`, `TechniqueData`, `DaoSystem`, `RetentionConfig` и лора в `design_brief_full.md`), data-driven, с возможностью расширения.

### 14. Процесс и качество
- Постоянно чередовать Критика и Исправителя с промтами; критик проверяет каждую итерацию, ищет баги/недочёты/регрессии, исправитель всё исправляет; повторять, пока критик не перестанет находить существенные проблемы.
- Если при тестировании/ревью всплывают баги других систем — фиксить, не игнорировать.
- Старые 451 EditMode-теста должны оставаться зелёными (или осмысленно обновляться при изменении поведения); новые фичи покрывать тестами; в конце — проверка в Unity EditMode + ручной Play Mode-прогон ключевых сценариев.

## Ресурсы, найденные в проекте

### Прикреплённые пользователем префабы (все существуют)
- Огонь: `Assets/Magic/Fire/Blue Fire.prefab`, `Pixel Fire.prefab`, `Real Fire.prefab`.
- Взрыв: `Assets/Magic/2Dammage/Toon Explosion.prefab` (также рядом есть `Explosion Bomb`, `Explosion Galaxy`, `Fire Tornado`, `Lightning Strike`, `Plasma Ball`, `Toon Beam Orange`, `Beam Blue`).
- Щиты: `Assets/Magic/Shield/Fire Shield.prefab`, `Sand Shield.prefab`, `SciFi Shield.prefab`, `SciFi Shield 2.prefab`, `Water Shield.prefab`.
- Трейлы: `Assets/Magic/Trail/Fire Trail.prefab`, `Ghost Trail.prefab`, `Ice Projectile.prefab`, `Pink Trail.prefab`.
- Прочие боевые эффекты: `Assets/Magic/FihtEffect/` (`Blue Impact.prefab`, `Red Impact.prefab`, `Fire Impact.prefab` и др.), `Assets/Effects/DeadEffect.prefab`.

### Локальные анимации/клипы
- `Assets/Assets/HumanLowPoly/Art/Animations/Animations_Starter_Pack/Combat/`: `CastingLoop.fbx`, `SpellCast.fbx`, `IdleCombat.fbx`, `BlockingLoop.fbx`, `Buff.fbx`, `GetHit.fbx`, `Death.fbx`, `StunnedLoop.fbx`, `PunchLeft/Right.fbx`, `MeleeAttack_OneHanded/TwoHanded.fbx`.
- `.../Movement/`: `Idle.fbx/.anim`, `RunForward/Backward/Left/Right.fbx`, `Sprint.fbx/.anim`, `StrafeLeft/Right.fbx`, `Roll*.fbx`, `Jumps.fbx`, `JumpWhileRunning.fbx`, `FallingLoop.fbx`.
- `Assets/PlayerAnimations/PlayerController.controller`, `Assets/Animations/Combat/PlayerCombat.controller`, `Player.prefab` (модель `Assets/Assets/HumanLowPoly/...` — проверить риг/аватар).
- Отдельного FBX/клипа «медитация/лотос» поиском не найдено (есть только меши лотоса и `Gathering.fbx`/`Crouch` у других паков) — для медитации, скорее всего, нужна процедурная поза/клип через код.
- Есть также мечи/анимации Fantacode (Third Person Controller/Melee Combat System) — можно использовать для референса/совместимости.

### Существующие системы/файлы для аудита
- Бой/магия: `Assets/Scripts/Combat/AbilitySystem.cs`, `MagicAimController.cs`, `MagicAimPreview.cs`, `MagicAimPrediction.cs`, `MagicBallistics.cs`, `MagicProjectile.cs`, `MagicZone.cs`, `MagicBeam.cs`, `MagicDotEffect.cs`, `MagicGroundZone.cs`, `WeaponManager.cs`, `WeaponData.cs`, `CombatFeedback.cs`, `PlayerDamageFeedback.cs`, `PlayerHealth.cs`, `CombatSystem/CombatHitbox.cs`, `CombatHitbox` (CombatSystem/CombatSystem?), `EnemyHealth.cs`, `IDamageable`/`CombatInterfaces.cs`, `Cultivation/Runtime/CultivationCastController.cs`, `CultivationAbilityBridge.cs`, `Cultivation/Runtime/UI/AbilityBarUI.cs` (в `Assets/Scripts/UI/AbilityBarUI.cs`?), `AbilitySlotUI.cs`.
- Камера: `Assets/Scripts/Player/Camera/BazeCharacterRotation.cs`, `CameraOcclusionDissolve.cs`, `FollowObjectView.cs`, `CameraFollow.cs`, `Player/PlayerController.cs` (ResolveViewCamera, настройки), `Player.prefab`, `AutoMap.unity`.
- Пауки: `Assets/Scripts/Enemy/SwarmSpider.cs`, `SwarmSpiderSpawner.cs`, `SwarmSpiderConfig.cs`, `Enemies/Spider/...`, `Player.prefab`/`AutoMap`.
- Лут: `Assets/Scripts/Inventary/Script/World/*`, `UI/LootPanelUI.cs`, `LootRowUI.cs`, `WorldLootService.cs`, `WorldLootContainer.cs`, `LootPointerController.cs`, `LootKeyboardController.cs`, `LootPickupController.cs`, `PointerGuard.cs`, `Drop/PlayerInteraction.cs`, префабы `WorldLootContainer`/дропа, `Assets/Scripts/Drop/AutoMapWorldContentBootstrap.cs`.
- Дао/культивация/скиллы: `Assets/Scripts/Cultivation/Runtime/DaoSystem.cs`, `CultivationSystem.cs`, `CultivationConfig.cs`, `Assets/Resources/Cultivation/CultivationConfig.asset`, `TechniqueData.cs`, `Assets/Resources/Cultivation/...` (техники/реалмы/рецепты), `UI/DaoTreeUI.cs`, `SkillListUI.cs`, `TechniqueListUI.cs`, `CultivationUI.cs`, `CultivationUIRoot.cs`, `Breakthrough*`, `Meditation/MeditationController.cs`, `MeditationScreenUI.cs`, `CultivationAbilityBridge.cs`, пассивки.
- Удержание/UI: `Assets/Scripts/Retention/*`, `UI/*`, `Assets/Scripts/UI/GameMenuController.cs`, `PauseMenuController.cs`, `PauseStack.cs`, `CultivationUIFactory.cs`, `TutorialContent.cs`/`TutorialController.cs`, `World/Debug/WorldMapOverlay.cs` (миникарта/полная карта), `PlayerVitalsUI.cs`, `AbilityBarUI.cs`, `RetentionHudChipUI.cs`, `RetentionPanelUI.cs`.
- Знания/кодекс: пока отдельной системы нет — создать. Источники описаний: `ItemData`, `TechniqueData`, `CultivationRealm`, `DaoType`/`DaoPath`, `RetentionOmens`, `RetentionConfig`, `AlchemyRecipe`, `design_brief_full.md`.

## Правила и договорённости
- Экран/Play Mode разрешены оркестратору; субагенты работают через файлы/shell (`dotnet build`) и не дёргают Unity MCP/GUI, чтобы не конфликтовать (Unity-тесты и ручной Play Mode запускает оркестратор между раундами).
- Не откатывать пользовательские незакоммиченные правки; сохранять их и интегрировать. `TestEffects*` не коммитить без необходимости. Не трогать `CallAverageApp` и чужие проекты.
- Предпочитать runtime-бутстрапы/фабрики/Resources и аккуратные точечные правки; правки `.unity`/`.prefab` допустимы только при необходимости и с проверкой импорта/сборки/тестов. Новые `.cs` — в `<Compile Include>` `.csproj` и с `.meta`.
- Каждый раунд заканчивается отчётом в `docs/improvement/` и обновлением `STATE.md`; коммиты атомарные, conventional commits на русском, без push; не коммитить чужие незакоммиченные файлы.
- Итерации: Critic Round 5 (аудит+план) → Fixer 5A/5B/5C... → Critic re-review → Fixer follow-up → ... до отсутствия существенных находок; финальный EditMode-прогон + ручной Play Mode-плейтест.
