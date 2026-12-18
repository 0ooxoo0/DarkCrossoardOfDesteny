# Контекст для субагентов (проект Dark Crossroad of Destiny)

## Что за проект
- Unity 6 (6000.2.10f1), C#, cultivation/wuxia RPG по мотивам Martial Peak («Пик боевых искусств»).
- Рабочая папка: `D:\.Programm\UnitySave\DarkCrossoardOfDesteny`.
- Основная игровая сцена: `Assets/Scenes/AutoMap.unity` (открытый мир со стримингом чанков). Также есть `Menu.unity`, `Dungeon 2.0.unity`, `Game.unity`.
- Ассембли: `Assets/Scripts/DarkCrossroad.Runtime.asmdef`, `Assets/Scripts/World/DarkCrossroad.World.asmdef`, `Assets/Scripts/ThirdParty/DarkCrossroad.ThirdParty.asmdef`, тесты — `Assets/Tests/EditMode/DarkCrossroad.EditModeTests.asmdef` и `Assets/Tests/PlayMode/DarkCrossroad.PlayModeTests.asmdef`.
- Многие системы автоподключаются через `[RuntimeInitializeOnLoadMethod]` (`CultivationBootstrap`, `TutorialBootstrap`, `AudioBootstrap`, `GameMenuController` и др.) и сами создают UI в рантайме — новые фичи можно подключать без ручной правки `.unity`-сцены.
- Сохранения: `PlayerPrefs` (`CultivationStateCache`, настройки) и JSON в `Application.persistentDataPath` (`InventorySaveSystem`).
- Уже есть: культивация (реалмы/стадии, Ци, медитация, прорывы, `DaoSystem`/дерево Дао, пассивки), боевка (`AbilitySystem`, техники, магия, оружие, блок, враги, телеграфы), алхимия (`AlchemyService`/`AlchemyStation`/UI), инвентарь/экипировка/лут, животные и собираемые объекты (`HarvestableObject`), стриминг мира/дороги/POI/трава, туториал, настройки управления/звука/графики, меню паузы, звук/музыка, UI-фабрики, EditMode/PlayMode тесты.
- Отсутствуют или неполны (проверить в аудите): ежедневные задания / валюта / магазин / удержание, крафт предметов (кроме алхимии), сбор дерева и камня, полет на мече, часть систем из описания.

## Описание игры (источник истины)
- Свежий полный текст 42 `.docx` из вложения: `docs/improvement/design_brief_full.md` (извлечено pandoc, UTF-8).
- Ключевые документы: «План на ближайшую разработку», «Ui/UI», «Разрозненные фичи/*», «Нужное для качественной игры/Микро детали», «⚔️ Боевые механики/*», «🌌 Мир и взаимодействие/*», «🧪 Экономика и ремесла/*», «🧬 Прогрессия и развитие/*», «Нпс», «Оптимизация/*».
- ВАЖНО: часть `.docx` пустые/недописанные (в `design_brief_full.md` это видно как `---`). Не выдумывай требования, опирайся на реальный текст.
- В репозитории также есть старый экспорт `docs/PlanPeak_ALL_TEXT.txt` и `docs/design/magic-design-spec.md` — можно использовать как дополнительный контекст, но источник истины по описанию — `design_brief_full.md`.

## Цели пользователя на текущую итерацию
1. Улучшить игру, чтобы она соответствовала описанию (закрыть важные пробелы и несоответствия).
2. Устранить недочёты/баги/слабые места, повысить стабильность.
3. Повысить лояльность игроков: добавить «изюминку» и петлю удержания, чтобы хотелось играть стабильно, ежедневно, а не за один подход. Можно добавлять ежедневные задания, валюту, магазин, серию дней, «знамение дня» и т.п. — в духе лора культивации.
4. Работать в фоне, не забирать внимание экрана пользователя (никаких GUI/desktop-инструментов, не фокусировать окна Unity/браузера).

## Правила для субагентов
- Только рабочая папка проекта. Не трогать соседние проекты (например, `CallAverageApp`) и не коммитить их.
- Не использовать `agent-desktop` / `desktop_*` инструменты, не открывать и не фокусировать окна, не запускать браузер. Unity Editor может быть уже запущен в фоне — не вызывать его GUI; для проверки компиляции использовать `dotnet build`.
- **Критик** НЕ меняет код игры/ассеты/сцены — только пишет отчёт(ы) в `docs/improvement/`.
- **Исправлятель** меняет только то, что нужно по брифу; стиль кода — как в окружающих файлах (обычно глобальный namespace, русские комментарии и UI-тексты, `[SerializeField] private`, runtime-фабрики UI).
- Проверка сборки (все команды из корня проекта):
  ```
  dotnet build DarkCrossroad.ThirdParty.csproj --nologo -v:q -p:BuildProjectReferences=false
  dotnet build DarkCrossroad.World.csproj --nologo -v:q -p:BuildProjectReferences=false
  dotnet build DarkCrossroad.Runtime.csproj --nologo -v:q -p:BuildProjectReferences=false
  dotnet build DarkCrossroad.EditModeTests.csproj --nologo -v:q -p:BuildProjectReferences=false
  ```
  При изменении World/ThirdParty пересобирать зависимые проекты; в конце — 0 ошибок. В `Runtime` бывает 1 предупреждение (`CS...`) — смотреть, не новое ли оно.
- Тесты EditMode лежат в `Assets/Tests/EditMode` (NUnit, `UnityEngine.TestTools`). Новую логику делать по возможности в чистых C# классах, покрывать тестами.
- Не ломать существующие сохранения и сцены; новые поля сохранений — с `version`/обратной совместимостью.
- Коммиты — атомарные, conventional commits на русском (как в истории репо), без push: `feat(...)`, `fix(...)`, `test(...)`, `docs(...)`.
- После каждого раунда обновлять `docs/improvement/STATE.md` (что сделано, коммиты, что дальше) — на случай перезапуска сервера.
