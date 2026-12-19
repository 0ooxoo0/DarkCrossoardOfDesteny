# Багфикс после Round 7: штраф «Срыв Ци» после заполнения ступени медитации

- **Дата:** 19.12.2026.
- **Сообщение пользователя:** «после медитации которая завершилась автоматически переходом на следующую ступень, начислился штраф за срыв медитации».
- **Рабочая точка:** `HEAD 054a064a` (после Round 7; EditMode 591/591 перед багфиксом).

## 1. Что показали лог и сейв

В `Editor.log` последней игровой сессии:

- `[Cultivation] Прогресс восстановлен.` → `[Cultivation] Подключено: Смертное тело 1/3...`
- 8 тиков медитации (`[DaoSystem] Путь Sword не разблокирован — очки не начислены.` каждый тик)
- `[Meditation] Damage: Отклонение Ци (стадия 2), потеряно 45 опыта.`
  - стек: `SwarmSpider.TryBite () (SwarmSpider.cs:282)` → `PlayerHealth.TakeDamage (PlayerHealth.cs:211)` → `MeditationController.HandlePlayerDamaged (MeditationController.cs:748)` → `Interrupt(Damage)` → `MeditationConsequenceService.Apply (MeditationConsequenceService.cs:86)`.
- `[Meditation] Медитация недоступна ещё 12 с (последствия срыва Ци)`.
- `Setting the duration while system is still playing is not supported...` из `CultivationVfxFactory.CreateCastBurst`.

Итог в сейве после сессии: `stage: 1`, `experienceQi: 55` (100 → 55: потеряно 45 опыта), `debuffSeverity` затем спал до 0, HP 97.

## 2. Корневые причины

1. **Старт не входил в безопасную зону Алтаря.** По плану мира (`WorldResourceConfig`: `stationDistance: 4`, `altarAngleDegrees: -35`) Алтарь появляется примерно в 4 м от стартовой площадки, а `AutoMapWorldContentBootstrap.SpawnAltar` вешал на Алтарь `BoxCollider` 3×3 м. Безопасная зона `MeditationZone` добавлялась на тот же объект и использовала этот же маленький бокс. Игрок, начав медитацию на старте (рядом с Алтарём, как учит туториал), оказывался вне зоны: множитель ×1, `WasSafe=false`. Пауки спавнятся за 14 м и доходят до игрока; укус в момент, когда шкала опыта заполнена, прервал медитацию и начислил «Отклонение Ци» (стадия 2 из-за старого `debuffSeverity=1` в сейве). Визуально это выглядело как штраф «за завершение ступени».
2. **Зона медитации регистрировалась только на `OnTriggerEnter`.** Если игрок появлялся уже внутри зоны (или `MeditationController` создавался позже триггера), повторной регистрации не было.
3. **Латентный дефект перехода ступени.** `BreakthroughSequence.StartBreakthrough` вызывал `meditation.ExitMeditation()` до секвенции прорыва, но любой другой путь смены ступени/реалма при активной медитации (внешний хук, прямой `TryBreakthrough`, будущий автопрорыв) не гарантировал мягкий выход — медитация оставалась активной и следующий укус мог начислить штраф.
4. **Старый сейв с `unlockedMask = 0`.** `DaoSystem.RestoreState` оставлял все пути закрытыми, а активный `Sword` — «висящим»; каждый тик медитации писал предупреждение и не начислял очки Дао. Это также объясняет «все пути закрыты / нет прогресса» на старых профилях.
5. **Предупреждение VFX.** `CreateCastBurst` менял `main.duration` у только что созданной играющей `ParticleSystem` (в отличие от `CreateSystem`, где есть `Stop(..., StopEmittingAndClear)`).

## 3. Исправления

- `Assets/Scripts/Cultivation/Runtime/Altar.cs`: безопасная зона медитации вынесена в отдельный дочерний объект `Meditation Safe Zone` со `SphereCollider` (радиус `meditationSafeZoneRadius = 5.5f`, центр +1 м по Y). Покрывает стартовую площадку (~3.7 м до центра зоны), не расширяя при этом триггер взаимодействия `E` с Алтарём. Множитель ×2 сохранён.
- `Assets/Scripts/Cultivation/Runtime/Meditation/MeditationZone.cs`: добавлен `OnTriggerStay`, идемпотентно регистрирующий `MeditationController` (страховка для спавна внутри зоны/позднего создания контроллера).
- `Assets/Scripts/Cultivation/Runtime/Meditation/MeditationController.cs`: подписка на `CultivationSystem.OnStageChanged`; при смене ступени/реалма во время медитации — мягкий `ExitMeditation()`, `LastInterruption = { Applied=false, Severity=0, Message="Ступень пройдена — медитация завершена без штрафа" }`, `Session.Reset()`, без потери опыта/дебафа/блока и без `QiSurge`-всплеска.
- `Assets/Scripts/Cultivation/Runtime/DaoSystem.cs`: миграция очень старых сейвов с `unlockedMask = 0` к стартовым путям (с сохранением уровней/очков из массивов); если активный путь из сейва закрыт/невалиден — выбирается первый открытый, а не остаётся закрытый активный.
- `Assets/Scripts/Cultivation/Runtime/VFX/CultivationVfxFactory.cs`: `CreateCastBurst` останавливает систему перед записью `duration` (убирает предупреждение).
- Тесты (EditMode):
  - `DaoProgressionTests.MeditationStageAdvance_EndsMeditationSoftly_WithoutPenaltyOrQiSurge`
  - `DaoProgressionTests.AltarMeditationSafeZone_CoversSpawn_AndRegistersStayInsideZone`
  - `SkillSystemTests.DaoSystem_RestoreState_EmptyUnlockedMask_MigratesToStarterPathsAndActiveDao`
  - `SkillSystemTests.DaoSystem_RestoreState_ActiveIndexLocked_FallsBackToUnlockedPath`
  - ожидается **595** EditMode-тестов (591 + 4).

## 4. Проверка

- `dotnet build` четырёх проектов (`ThirdParty`, `World`, `Runtime`, `EditModeTests`) — **0 ошибок**; в `Runtime` только старое предупреждение `CS0414` (`PlayerController.comboQueued`).
- Unity 6000.2.10f1 EditMode после фикса — **595/595 passed, 0 failed** (34.7 с; 591 прежний + 4 новых теста).
- Play Mode (проверить вручную после открытия проекта):
  - старт → `B`: медитация у старта должна показывать безопасную зону ×2, пауки не подходят/не кусают, штрафа нет;
  - заполнить ступень → Tab → «Прорыв»: переход ступени проходит без «Срыва Ци», опыта/дебафа/блока и без `QiSurge`-всплеска;
  - старый профиль с `unlockedMask:0`: после загрузки стартовые пути открыты, медитация начисляет очки Дао без предупреждения `[DaoSystem] Путь Sword не разблокирован`;
  - после снятия безопасной зоны (медитация вдали от Алтаря) укус паука по-прежнему прерывает медитацию со штрафом.
