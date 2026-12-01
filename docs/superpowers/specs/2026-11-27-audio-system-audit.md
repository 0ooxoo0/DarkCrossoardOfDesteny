# Аудит системы звука (менеджер, музыка, SFX, настройки)

Дата: 2026-11-27  
Статус: только аудит. Код, ассеты, префабы и сцены не изменялись.  
Область: `SoundManager`, `CombatAudio`, `EnemyAttackTelegraph`, музыка, UI/мир/культивация, панель «Настройки звука», `AudioListener`, аудио-библиотеки.

---

## 1. Краткий вывод

- **Главная причина тишины — не отсутствие клипов, а отсутствие активного `AudioListener`.** В `Game.unity` единственный слушатель висит на объекте `Main Camera`, у которого `m_IsActive: 0`. Активная камера `Camera` (URP) слушателя не имеет. Поэтому любой звук, даже уже назначенный в `CombatAudio`, физически не выводится.
- **`SoundManager` существует, но пуст и не используется.** В сцене у него `soundList: []`; единственные вызовы `PlaySound` — в `ConfirmationDialog`, которого нет ни в одной сцене/префабе. Остальные системы о `SoundManager` не знают.
- **Бой озвучен только частично.** На `Player.prefab` висит `CombatAudio` с пятью клипами (замах, попадание, блок, смерть, каст) из Fantacode. Это хороший фундамент, но он не проходит через настройки, не имеет вариантов/питча/3D и всё равно не слышен из-за listener.
- **Музыки нет вообще.** Ни `MusicManager`, ни музыкального `AudioSource`, ни плейлистов, ни кроссфейда. Пак `Free JRPG Music Pack` (12 треков) лежит неиспользованным.
- **UI, шаги, мир, инвентарь и культивация не озвучены.** Кнопки молчат, панели открываются беззвучно, шагов/прыжка/кувырка нет, рубка дерева и добыча камня беззвучны, алхимия/прорыв/Дао/медитация беззвучны.
- **Панель «Настройки звука» уже нарисована, но это мёртвый макет.** Четыре слайдера («Кнопки», «Окружение», «Удары», «Передвижение») и тумблер имеют `m_Target: {fileID: 0}`; методы `SetVolumeButton` и др. есть только в `Pause_menu.cs`, который **не прикреплён** ни к одной сцене/префабу. Микшера в проекте нет.
- **Хорошая новость:** в проекте много готового аудио (InfinityPBR, Fantacode, Brackeys, JRPG, шаги, UI). 80–90% потребностей MVP можно закрыть существующими файлами; докупать/скачивать нужно в основном атмосферу (ветер, лес, дождь, река) и, при желании, босс-музыку.

---

## 2. Как звук устроен сейчас

### 2.1 Карта систем

| Система | Где | Роль | Фактический статус |
|---|---|---|---|
| `SoundManager` | `Assets/Scripts/Inventary/Script/Sound/SoundManager.cs`; объект `SoundManager` в `Game.unity` (~строка 172730) | Синглтон, один `AudioSource`, словарь `name → clip` | **Мёртв**: `soundList: []`, вызовов нет |
| `CombatAudio` | `Assets/Scripts/Combat/CombatAudio.cs`; `Player.prefab` (~строка 5284) | 5 боевых клипов, подписка на `CombatEvents.Impact` | **Клипы есть, но не слышны** из-за listener; не связан с настройками |
| `EnemyAttackTelegraph` | `Assets/Scripts/CombatSystem/EnemyAttackTelegraph.cs`; `Assets/Prefabs/Enemies/EnemyCombat.prefab` (~строка 391) | Звук замаха врага через `AudioSource.PlayClipAtPoint` | Клип назначен (`hand swoosh delayed.wav`), но не слышен; нет категории/настроек |
| `Pause_menu` | `Assets/Ideals/Pause_menu.cs` | Легаси-пауза: `AudioMixer`-поля, `SetVolume*`, `Sound()` | **Не прикреплён**; методы мёртвые; импортирует `UnityEditor` в runtime-скрипте |
| `GameMenuController` | `Assets/Scripts/UI/GameMenuController.cs` | Стек панелей, Esc, кнопки паузы | Работает, но о звуковой панели не знает |
| `UiManager` | `Assets/Scripts/Legacy/UiManager.cs` | Пауза через `Time.timeScale = 0` | Работает; звук не трогает |
| `AudioListener` | `Game.unity` | Вывод звука | **Один, на выключенной `Main Camera`** |
| Панель «Настройки звука» | `Game.unity` (~строка 228423), `Canvas → PauseMenu → Настройки звука` | 4 слайдера + тумблер | **Макет**: все `OnValueChanged` с `m_Target: 0` |
| `SettingsManager` | `Assets/Scripts/Managers/SettingsManager.cs` | Легаси-настройки | Только биндинги; аудио-настроек нет |

### 2.2 `SoundManager`

Что делает:

- `Awake`: синглтон, `DontDestroyOnLoad`, берёт/создаёт один `AudioSource`, строит `Dictionary<string, AudioClip>` из `soundList`.
- `PlaySound(string)`: `audioSource.PlayOneShot(clip)` + `Debug.Log("Playing sound: ...")`.
- `PlaySound(string, float)`: то же с громкостью.
- `StopSound`, `SoundExists`, `AddSound`, `RemoveSound`.
- `OnValidate`: пересобирает словарь.

Что в сцене:

- Объект `SoundManager` активен, `soundList: []`.
- `AudioSource`: `m_PlayOnAwake: 1`, `m_Volume: 1`, клип пустой, `OutputAudioMixerGroup: {fileID: 0}`.
- Слушателя рядом нет (см. 2.8).

Кто вызывает:

- `ConfirmationDialog.cs:118/129/140` — `OpenWindow`, `Crushed`, `OpenWindow`.
- `ConfirmationDialog` **не встречается** ни в `Game.unity`, ни в префабах. То есть в живой игре вызовов `SoundManager.PlaySound` нет.
- Комментарий в `Assets/Editor/CultivationGameSceneSetup.cs` про «InventorySlotUI зовёт SoundManager» устарел: в `InventorySlotUI` вызовов нет.

Следствие: даже если добавить listener, `SoundManager` ничего не сыграет — словарь пуст. Его нужно либо наполнить, либо заменить на новый сервис с библиотекой.

### 2.3 `CombatAudio` (единственный живой звук боя)

Компонент на `Player.prefab`:

| Поле | Клип | Путь |
|---|---|---|
| `swingClip` | `sword swoosh.wav` | `Assets/Unity Technologies/Fantacode Studios/Melee Combat System/Sfx/` |
| `hitClip` | `sword-hit-flesh.wav` | там же |
| `blockClip` | `hit blocked.wav` | там же |
| `deathClip` | `scream.wav` | там же |
| `castClip` | `Slam.wav` | там же |

Настройки: `volume: 0.7`, `impactCooldown: 0.04`, `audioSource: {fileID: 0}` (создаётся в `EnsureInitialized`), `spatialBlend = 0` (2D).

Логика:

- `OnEnable` подписывается на `CombatEvents.Impact`.
- `HandleImpact`: `Blocked` → `blockClip`; иначе с кулдауном 0.04 с → `deathClip` при `Killed`, иначе `hitClip`.
- `PlaySwing()` вызывается из `PlayerController.cs:854` на старте атаки.
- `PlayCast()` вызывается из `AbilitySystem.cs:475` при касте.

Сильные стороны: одна шина, различение блока/смерти, кулдаун от «треска», уже назначенные клипы.

Пробелы:

- Нет listener → не слышно.
- Один клип на действие, без вариантов и питча; повторные удары звучат одинаково.
- Нет 3D-затухания: все звуки 2D, даже смерть врага вдалеке.
- Нет различия «плоть / дерево / камень / металл».
- Нет звука получения урона игроком, смерти игрока, респавна, промаха, провала каста.
- Не проходит через настройки громкости; `volume` фиксирован в 0.7.
- Не использует богатую библиотеку InfinityPBR (Sword/Fist/Shield/Bow/Breaks).
- `AudioSource.volume` выставляется один раз в `EnsureInitialized`; изменение настроек не подхватится без переделки.

### 2.4 `EnemyAttackTelegraph`

- На `EnemyCombat.prefab`, клип `hand swoosh delayed.wav`, `volume: 0.6`.
- `Play()` запускает вспышку и `AudioSource.PlayClipAtPoint(warningClip, transform.position + Vector3.up, volume)`.
- `PlayClipAtPoint` создаёт временный GameObject на каждый замах; нет категории, нет настроек, нет пула.
- Клип назначен, но из-за listener не слышен.

### 2.5 Музыка

- Нет `MusicManager`, нет музыкального `AudioSource`, нет плейлистов/кроссфейда/затухания на паузе.
- `SoundManager` — только one-shot, музыку им не запустить (нет loop/фейда).
- `Assets/Sound/Free JRPG Music Pack`:
  - `Tracks` — 12 треков в `wav`, `ogg`, `mp3` (Immortal Dream, Echoes of The Past, Whispers Beyond, Echoed Blades, Starfall Dreams, Divine Echo, Eternal Mists, Azure Memories, Frostfire Tales, Moonlit Journey, Celestial Path, Harmony Blades).
  - `Loops` — 10 зацикленных версий (3–12); для 1–2 луп-версий нет.
- Ни один трек не назначен и не импортирован под музыку (Load Type/compression не проверялись).

### 2.6 UI, мир, инвентарь, культивация

| Область | Что есть | Звук |
|---|---|---|
| UI-кнопки | `Button` в `PauseMenu`, `Menu`, панелях культивации | Нет; только `ConfirmationDialog` (и тот не в сцене) |
| Панели | `InventoryPanelUI.Open/Close`, `CultivationUI.Open/Close`, `SkillListUI`, `TechniqueListUI`, `AlchemyPanelUI`, `BreakthroughUI`, `DaoTreeUI`, `MeditationScreenUI` | Нет |
| Инвентарь | `Inventory.OnItemAdded/Removed/Equipped/Unequipped`, `LootPickupController.OnStatus` | Нет |
| Шаги | `PlayerController` (NavMeshAgent, `currentSpeed`), ассеты Sand/Stone Foot | Нет |
| Прыжок/кувырок | `TryJump`, `UpdateJump`, `TryDodge`, `CancelDodge` | Нет |
| Добыча | `HarvestableObject.Damaged/OnDied`, `ResourceType` (Tree/Stone/Crate/Enemy) | Нет |
| Магия | `AbilitySystem.OnAbilityActivated/OnAbilityActivationBlocked`, `CultivationCastController.OnCast/OnMessage` | Только общий `Slam.wav` на каст |
| Игрок | `PlayerHealth.OnDamaged/OnDied/OnRespawned`, `PlayerRespawnService.OnDied/OnRespawned` | Нет |
| Культивация | `CultivationSystem` (realm/breakthrough/qi), `BreakthroughSequence`, `DaoSystem`, `MeditationController`, `AlchemyService` | Нет |

Все точки подключения уже есть в виде событий/методов; не хватает самого аудио-слоя и вызовов.

### 2.7 Панель «Настройки звука» в меню

Путь: `Canvas → PauseMenu → Настройки звука` (`m_IsActive: 0`). Открывается кнопкой `PauseMenu → Настройки → Звук` (persistent `SetActive(true)`); в том же `OnClick` есть мёртвые вызовы `Pause_menu.Click` и `Using.GirlScript.Save` с `m_Target: 0`.

Содержимое панели:

| Элемент | Позиция | Состояние |
|---|---|---|
| Заголовок `Text (TMP) (1)` | y = -40 | Есть |
| `Кнопки` (Slider) | y = 103 | `min=0.0001`, `max=1`, `value=0.0001`, `OnValueChanged → SetVolumeButton`, target 0 |
| `Окружение` (Slider) | y = 53 | `SetVolumeOcrujenie`, target 0 |
| `Удары` (Slider) | y = 3 | `SetVolumeFith`, target 0 |
| `Передвижение` (Slider) | y = -47 | `SetVolumeMove`, target 0 |
| `Звук (Кулючить/выключить)` (Toggle) | x = 310, y = 30 | `m_IsOn: 1`, `OnValueChanged → Sound`, target 0 |
| `Назад (1)` | x = 150, y = 100 (от левого низа) | Закрывает только панель |

Почему это макет:

- У всех слайдеров и тумблера `m_Target: {fileID: 0}`. Unity пропускает вызов, но ничего не происходит.
- Методы `SetVolumeButton/Ocrujenie/Fith/Move` и `Sound()` есть в `Assets/Ideals/Pause_menu.cs` (строки 108–132), но сам `Pause_menu` **не прикреплён** ни к одному объекту: guid `acc0bd460518bf24ab16245754d31173` не встречается в сценах/префабах.
- `Pause_menu` — легаси: `using UnityEditor;` в runtime-скрипте, поля `AudioMixer` без микшера, `Sound()` переключает `AudioListener.pause` (глобальная пауза всего аудио, не громкость).
- `min=0.0001`: при крайнем левом положении `Mathf.Log10(0.0001) * 20 = -80 dB` — фактическая тишина; дефолт панели — почти выключенный звук.
- Нет слайдера музыки, нет подписей значений, нет сброса, нет сохранения, нет тестового звука.
- `SettingsManager` аудио не занимается — только биндинги.
- Панель не зарегистрирована в `GameMenuController`: Esc закрывает всю паузу, а не панель. `ControlsSettingsPanel` уже делает правильно (`OpenPanel`/`NotifyClosed`) — это готовый образец.
- Кнопка «Назад» закрывает панель, но не возвращает в хаб настроек; впрочем, хаб остаётся активным под панелью, так что после закрытия он снова виден.

Рабочая панель «Настройки Управления» (`ControlsSettingsPanel`) при этом не трогается: звук встраивается в соседнюю «Настройки звука» тем же паттерном (`Bootstrap` + компонент на панели + `OpenPanel/NotifyClosed`), чтобы обе панели вели себя одинаково.

### 2.8 `AudioListener` и сцены

| Сцена | Формат | `AudioListener` | Вывод |
|---|---|---|---|
| `Game.unity` | text YAML | 1, на `Main Camera` с `m_IsActive: 0` | **Активного слушателя нет** → звука нет |
| `Menu.unity` | text YAML | 2 (Main Camera active=1 + второй Camera) | Звук возможен, но два слушателя — предупреждение/непредсказуемость |
| `AutoMap.unity` | text YAML | 1 (FlyCamera) | Звук возможен |
| `Dungeon 2.0.unity` | binary | текстовый подсчёт ненадёжен | Нужна проверка в редакторе; в сцене есть `Main Camera`/`CameraFollow` |

Детали по `Game.unity`:

- `Main Camera` (GO `330585543`) — `m_IsActive: 0`, на ней `AudioListener` (`m_Enabled: 1`).
- Активная `Camera` (GO `1927667282`) — `m_IsActive: 1`, компоненты: `Transform`, `Camera`, `UniversalAdditionalCameraData`; `AudioListener` нет.
- Ни одна камера не имеет тега `MainCamera`; `Camera.main` в сцене `null`. Это подтверждает комментарий в `AimResolver.cs:5`: «Camera.main в сцене выключен».
- `ProjectSettings/AudioManager.asset`: `m_DisableAudio: 0`, `m_Volume: 1`, 32 real voices. Аудио в проекте не отключено — проблема именно в listener.

### 2.9 Аудио-библиотеки: что уже есть

| Библиотека | Путь | Объём | Для чего |
|---|---|---|---|
| InfinityPBR Battle 1 | `Assets/Sound/InfinityPBR/Sound Library/Battle 1` | Sword 45, Fist 45, Shield 15, Bow & Arrow 75, Axe 45, Club 45, Breaks 25, Miss 5 (аудиофайлы, без `.meta`) | Удары по плоти/металлу/дереву, блок, промах, лук, топор, дубина, разрушение брони/оружия/щита |
| InfinityPBR Battle | `.../Battle` | та же структура | Дубликат/альтернативные варианты |
| InfinityPBR Magic (Mono/Stereo) | `.../Magic (Mono)`, `.../Magic (Stereo)` | 10 стихий: Air, Earth, Electric, EvilDark, Fire, Generic, HolyLight, Ice, Poison, Water; подпапки Warmup Short/Long, Hit, Explosion, Loop, Burn, Vibration | Каст, попадание, AoE, луп, провал |
| InfinityPBR Combined Magic | `.../_Combined Clips (Magic)` | Air, Buffs, Earth, Electric, EvilDark, Fire, HolyLight, Ice, Lances, Poison, Water; `BuffCombo_0..` | Готовые комбинированные эффекты, баффы |
| InfinityPBR Combined Battle | `.../_Combined Clips (Battle)` | Arrow, Axe, Club, Fist, Shield, Sword | Комбинированные боевые клипы |
| Fantacode Melee Combat | `Assets/Unity Technologies/Fantacode Studios/Melee Combat System/Sfx` | 17 клипов | Уже используются `CombatAudio`; запас: `hit 2/3`, `sword clash`, `Slam`, `hand swoosh`, `Fall and Take Hit` |
| Brackeys 2D Mega Pack | `Assets/Ideals/Menu/MenuSaves/Brackeys/2D Mega Pack/Sounds` | 15 клипов | UI (Hover/Press/Click/Bonus), смерть (DeathVoice/GameOver), шаги (LandingFootsteps), респавн (RespawnCountdown), выстрел/взрыв |
| Ideals Buttons | `Assets/Ideals/Sounds/Buttons` | 4 клипа | `CURSOL_OK`, `CURSOL_SELECT`, `c3490_move6`, `dark-souls-2-start-menu-sound` |
| Ideals Girl | `Assets/Ideals/Sounds/Girl` | Sand Foot 6, Stone Foot 6, общие шаги 4, Sword Movement 5, TakeDamage 5, spark 3 | Шаги по песку/камню, взмахи, голос урона, искры |
| OpenWindow | `Assets/Scripts/Inventary/Sound/OpenWindow.mp3` | 1 | Открытие окна/сундука/двери |
| Free JRPG Music Pack | `Assets/Sound/Free JRPG Music Pack` | 12 треков + 10 лупов | Музыка меню/исследования/данжа/прорыва |

Чего в проекте нет:

- Атмосфера: ветер, лес, птицы, дождь, река/водопад, пещера, ночь, костёр (есть только `Fire_Loop_*` из магической библиотеки).
- Босс-музыка/боевой трек с интенсивностью (можно собрать из JRPG-пака).
- Голоса NPC/торговца, звуки квестов, монет, дверей/сундуков (кроме `OpenWindow`).
- Отдельные звуки для разных типов оружия в `CombatAudio` (клипы есть, но не подключены).

---

## 3. Что слышит игрок: сценарии

### 3.1 Первый запуск `Game`

Тишина. Даже если нажать атаку, `CombatAudio` вызовет `PlayOneShot`, но активного `AudioListener` нет — вывода нет. В консоли может появиться предупреждение Unity об отсутствии слушателя (если звук действительно попытается играть).

### 3.2 Пауза и настройки

Пауза открывается, музыка (которой нет) не меняется. В «Настройки → Звук» слайдеры двигаются, но ничего не меняют: их `OnValueChanged` смотрит в `null`. Тумблер «Звук» визуально переключается, но `Sound()` не вызывается; даже если бы вызвался, он бы ставил на паузу весь `AudioListener`, а не громкость, и не сохранялся бы.

### 3.3 Бой

Если добавить listener: слышны пять клипов Fantacode. Повторные удары звучат одинаково, смерть любого врага — один и тот же `scream.wav`, удар по дереву/камню — тот же `sword-hit-flesh.wav`. Нет шагов, нет звука получения урона игроком, нет промаха, нет звука смерти игрока/респавна.

### 3.4 Магия

Каст любой стихии — `Slam.wav`. Попадание — общий `hitClip`. Нет различия Fire/Thunder, нет `Spell Fail` при нехватке Ци/КД, нет `Spell Fizzle` при прерывании. Библиотека InfinityPBR с готовыми стихиями не используется.

### 3.5 Мир, инвентарь, культивация

Рубка дерева, добыча камня, смерть животного, лут, открытие сумки, экипировка, алхимия, прорыв, открытие Дао, медитация — всё беззвучно. События для подключения уже есть (см. 2.6).

### 3.6 Смена сцены

`SoundManager` переживает смену сцены (`DontDestroyOnLoad`), но пуст. Музыки нет, поэтому смена сцены ничего не меняет. В `Menu` два слушателя; в `Dungeon 2.0` формат бинарный — проверять в редакторе.

---

## 4. Находки

### P0 — без этого звука нет

**A-01. В `Game.unity` нет активного `AudioListener`.**
Единственный слушатель — на выключенной `Main Camera` (`m_IsActive: 0`). Активная `Camera` без слушателя. Это блокирует **весь** звук в главной игровой сцене, включая уже назначенные боевые клипы. Лечение: гарантировать ровно один активный слушатель на активной камере (рантайм-гард), убрать/выключить слушатель с неактивной камеры.

**A-02. `SoundManager` пуст и не вызывается.**
`soundList: []`; живых вызовов нет (`ConfirmationDialog` не в сцене). Даже с listener менеджер ничего не сыграет. Лечение: библиотека клипов + новый сервис, `SoundManager` оставить фасадом для совместимости.

**A-03. Панель «Настройки звука» — мёртвый макет.**
Все слайдеры/тумблер смотрят в `m_Target: 0`; методы есть только в неприкреплённом `Pause_menu`; микшера нет; `min=0.0001`; нет музыки, сохранения, подписей. Лечение: рантайм-компонент панели, который находит слайдеры по именам, снимает старые вызовы, подписывается на новый сервис, добавляет слайдер музыки и сохраняет в `PlayerPrefs`.

**A-04. Музыки нет.**
Ни менеджера, ни источников, ни плейлистов. Лечение: `MusicDirector` с двумя источниками, кроссфейдом, плейлистами по сценам/контексту, затуханием на паузе.

**A-05. UI-звуков нет.**
Кнопки, панели, подтверждения, ошибки — беззвучны. Лечение: глобальный `UiSoundBinder` + звуки открытия/закрытия панелей.

**A-06. Боевой звук не проходит через настройки и не имеет вариантов.**
`CombatAudio` фиксирован на 0.7, один клип на действие, 2D, без стихий/материалов/промаха/урона игроку. Лечение: маршрутизация через `AudioService`, варианты/питч, 3D, категория `Combat`, хуки на `PlayerHealth`, `AbilitySystem`, `CultivationCastController`.

### P1 — без этого звук есть, но игра «немая» в важных местах

**A-07. Нет шагов, прыжка, приземления, кувырка.**
`PlayerController` знает `currentSpeed`, `TryJump`, `UpdateJump`, `TryDodge`; ассеты Sand/Stone Foot есть. Лечение: `FootstepController` + вызовы в jump/dodge/land.

**A-08. Нет звуков мира и добычи.**
`HarvestableObject.Damaged/OnDied`, `ResourceType` (Tree/Stone/Crate/Enemy) есть; клипы InfinityPBR есть. Лечение: `HarvestableAudio`/выбор по `ResourceType`, звук падения дерева/разрушения камня/ящика.

**A-09. Нет звуков инвентаря и лута.**
`Inventory.OnItemAdded/Equipped`, `LootPickupController.OnStatus`, `WorldLootContainer.OnEmptied` есть. Лечение: подписки + `ui.item.add`, `ui.equip`, `world.loot.pickup`, `ui.denied`.

**A-10. Нет звуков культивации.**
`CultivationSystem.OnBreakthroughAttempted/Succeeded`, `BreakthroughSequence.OnBreakthroughResult`, `DaoSystem.OnDaoUnlocked`, `MeditationController`, `AlchemyService.Craft` есть. Лечение: подписки + успех/провал/старт/луп.

**A-11. Нет обратной связи на провал каста.**
`AbilitySystem.OnAbilityActivationBlocked` (причина: пустой слот, КД, нет Ци, нет Дао, нет оружия) и `CultivationCastController.Message` есть. Лечение: `combat.spell.fail` с кулдауном, чтобы не спамить.

**A-12. Нет звука урона/смерти/респавна игрока.**
`PlayerHealth.OnDamaged/OnDied/OnRespawned`, `PlayerRespawnService.OnDied/OnRespawned`, `RespawnCountdown.wav` есть. Лечение: голос урона, смерть, отсчёт, респавн.

**A-13. Нет 3D-затухания и пула источников.**
`CombatAudio` — 2D; `EnemyAttackTelegraph` использует `PlayClipAtPoint` (временный GameObject на каждый замах). Лечение: пул `AudioSource`, `PlayAt` с `spatialBlend=1`, `minDistance/maxDistance`.

**A-14. Дублирование `AudioListener` в `Menu.unity`.**
Два слушателя (Main Camera + второй Camera). Unity предупреждает и использует один; поведение зависит от порядка. Лечение: оставить один активный, второй выключить/удалить.

**A-15. `SoundManager` логирует каждый звук.**
`Debug.Log` на каждый `PlaySound` — спам в консоли при активной игре. Лечение: убрать или включать только в редакторе/по флагу.

**A-16. Легаси `Pause_menu` — мина.**
Импортирует `UnityEditor` в runtime-скрипте (потенциальная ошибка сборки плеера), содержит `AudioMixer`-поля без микшера, `Sound()` через `AudioListener.pause`, не прикреплён. Лечение: не оживлять; новые настройки делать отдельным компонентом. Сам скрипт — кандидат на удаление/перенос в `Editor`/архив, но это вне рамок звукового промта.

### P2 — полировка

**A-17. Нет микшера/дакинга.**
Нет `AudioMixer`, нет групп, нет приглушения музыки на паузе/касте/диалоге. Для MVP достаточно кодового микшера; полноценный `AudioMixer` — опционально.

**A-18. Нет подписей значений, сброса, тестового звука.**
Пользователь не видит «80%», не может сбросить настройки, не может проверить звук без выхода из меню.

**A-19. Нет атмосферных лупов.**
Ветер/лес/дождь/река отсутствуют; есть только огонь/вода из магической библиотеки. Нужны внешние CC0-ассеты или генерация.

**A-20. Импорт аудио не проверен под игру.**
Музыка должна быть `Streaming`/Vorbis, короткие SFX — `Decompress On Load`, 3D — Force Mono; иначе память/качество/размер сборки поедут. Проверить в редакторе.

**A-21. Нет боевой музыки/стейтеров.**
Музыка не меняется на бой, смерть, победу, прорыв. Для MVP можно оставить один исследовательский плейлист; стейтеры — P2.

**A-22. Лицензии не сведены и не проверены.**
InfinityPBR/Fantacode/Brackeys/JRPG-пак — проверить условия перед релизом; для внешних CC0 — сохранить attribution в `docs/audio-licenses.md`.

---

## 5. Что и как исправлять

### Волна 0 — вернуть звук (P0, ~0.5 дня)

1. **`AudioListenerGuard`** (рантайм, `AfterSceneLoad` + `SceneManager.sceneLoaded`):
   - найти все `AudioListener` (включая inactive);
   - выбрать один на активной камере (`Camera.allCameras`), иначе на активном GameObject;
   - если активного слушателя нет — добавить `AudioListener` на первую активную камеру;
   - остальные выключить (`enabled = false`), не удаляя объекты;
   - сбросить `AudioListener.pause = false` и выставить `AudioListener.volume` из настроек.
2. **Проверить `Game.unity` в Play Mode**: в консоли не должно быть предупреждения об отсутствии слушателя; `CombatAudio` должен быть слышен.
3. **`Menu.unity`**: оставить один слушатель.
4. **`Dungeon 2.0`**: проверить в редакторе (бинарная сцена); если играется отдельно — добавить камеру/слушатель, если аддитивно — задокументировать.

### Волна 1 — аудио-сервис и настройки (P0, ~1–1.5 дня)

1. `AudioChannel` (Master, Music, Ui, Ambience, Combat, Footsteps).
2. `AudioSettingsStore` (PlayerPrefs, ключи `audio.master/music/ui/ambience/combat/footsteps/muted`, дефолты, `Changed`, `ResetToDefaults`).
3. `SoundDefinition` + `SoundLibrary` (id, варианты клипов, канал, громкость, питч, кулдаун, 3D-параметры).
4. `AudioService` (синглтон, пул SFX/амбиент, `Play/PlayAt/PlayClip`, применение громкостей) + `MusicDirector` (два музыкальных источника, кроссфейд, плейлисты).
5. `SoundManager` — тонкий фасад над `AudioService` (сохранить `PlaySound`/`SoundExists`, убрать спам).
6. `AudioSettingsPanel` + `AudioSettingsBootstrap`: найти панель «Настройки звука», снять старые вызовы, подписать 4 слайдера + тумблер, добавить слайдер «Музыка», сохранять/загружать, обновлять подписи.
7. `AudioListenerGuard` + `AudioService` переживают смену сцены; панель работает при `Time.timeScale = 0`.

### Волна 2 — UI и бой (P1, ~1.5–2 дня)

1. `UiSoundBinder` + `UiSoundEmitter`: hover/click для всех `Button`, опт-аут `UiSoundSuppressor`, сканирование новых кнопок.
2. Звуки открытия/закрытия панелей: инвентарь, культивация, скиллы, техники, алхимия, прорыв, Дао, медитация.
3. `CombatAudio` → `AudioService`:
   - `combat.swing.*`, `combat.hit.flesh/wood/stone`, `combat.block`, `combat.death.*`, `combat.cast.*`;
   - выбор по `ImpactKind`, `HarvestableObject.ResourceType`, `PlayerHealth`;
   - 3D для мира, 2D для игрока; кулдауны; варианты/питч.
4. `AbilitySystem`/`CultivationCastController`: каст по `DaoType` (Fire/Thunder/Generic), `Spell Fail` на blocked, `Spell Fizzle` на прерывании.
5. `PlayerHealth`/`PlayerRespawnService`: урон, смерть, отсчёт, респавн.
6. `PlayerController` + `FootstepController`: шаги по поверхности, прыжок, приземление, кувырок.

### Волна 3 — мир, инвентарь, культивация (P1, ~1.5–2 дня)

1. `HarvestableObject`: публичный `ResourceType`; `HarvestableAudio` на `Damaged/OnDied`; звуки дерева/камня/ящика/животного.
2. Инвентарь/лут: `OnItemAdded/Equipped`, `LootPickupController.OnStatus`, `WorldLootContainer.OnEmptied`.
3. Культивация: прорыв (старт/успех/провал), Дао, медитация (старт/луп/стоп), алхимия (старт/успех/провал), изучение техники, повышение реалма.
4. Босс/победа: `CultivationHooks.BossDefeated` → стейтер.

### Волна 4 — музыка и атмосфера (P1/P2, ~1–2 дня)

1. `MusicDirector`: два источника, кроссфейд 1.5–2 с, плейлисты:
   - меню — `Immortal Dream`;
   - исследование — `Whispers Beyond`, `Eternal Mists`, `Moonlit Journey`, `Azure Memories`;
   - данж — `Echoed Blades`, `Harmony Blades`, `Frostfire Tales`;
   - прорыв — `Divine Echo` (стейтер);
   - смерть — `GameOver` (стейтер).
2. Пауза: музыка продолжает играть, приглушается до ~50% (не `AudioListener.pause`).
3. Бой (опционально): `Harmony Blades`/`Echoed Blades` на 8–10 с после последнего боевого impact, затем возврат к исследованию.
4. Амбиент: `Fire_Loop_*` у кузницы/костра; вода — `Water` лупы/всплески; ветер/лес/дождь — внешние CC0.

### Волна 5 — полировка (P2)

- подписи процентов, сброс, тестовый звук;
- импорт-настройки музыки/SFX;
- лимит одновременных one-shot, кулдауны, пул;
- лицензионный файл;
- опционально `AudioMixer` с группами и ducking.

---

## 6. Критерии приёмки (глазами игрока)

- В `Game.unity` есть звук; в консоли нет предупреждения об отсутствии `AudioListener`; ровно один активный слушатель.
- В `Menu.unity` нет дублирующего слушателя.
- Кнопки меню/паузы щёлкают; hover — тише клика; панели открываются/закрываются со звуком.
- Слайдеры «Кнопки/Окружение/Удары/Передвижение/Музыка» мгновенно меняют громкость соответствующих категорий; тумблер «Звук» выключает/включает всё; после перезапуска значения сохраняются.
- Бой: замах, попадание по плоти/дереву/камню, блок, смерть, каст — разные звуки; повторные удары не трещат; смерть игрока/респавн слышны.
- Магия Fire/Thunder звучит по-разному; при нехватке Ци/КД/неоткрытом Дао — `Spell Fail`, не спамит.
- Шаги по песку/камню, прыжок, приземление, кувырок слышны.
- Рубка дерева, добыча камня, смерть животного, лут, экипировка, алхимия, прорыв, Дао, медитация слышны.
- Музыка играет в исследовании/данже, кроссфейдится, не режется паузой, приглушается на паузе.
- Нет `Debug.Log` на каждый звук; нет клипов, играющих «в пустоту»; нет ошибок в консоли.
- Настройки звука работают при `Time.timeScale = 0` и переживают смену сцены.

---

## 7. Риски и ограничения

- **`AudioListener.pause` нельзя использовать как mute.** Он останавливает всё аудио, включая музыку и UI, и не сохраняется. Для mute — `AudioListener.volume = 0` или микшер.
- **`DontDestroyOnLoad` и дубли.** `SoundManager`/`AudioService` должны иметь guard от повторного создания при перезагрузке сцены.
- **`Time.timeScale = 0`.** Аудио не останавливается, но корутины на `Time.deltaTime` в паузе стоят; фейды/кулдауны UI делать на `Time.unscaledDeltaTime`.
- **Панель — дочерняя к PauseMenu.** При закрытии паузы она скрывается; это нормально. Но Esc должен закрывать её через стек `GameMenuController`, иначе закроется вся пауза.
- **`Pause_menu` — легаси.** Не оживлять: `UnityEditor` в runtime, `AudioMixer` без микшера, `AudioListener.pause`. Новый компонент панели — отдельный.
- **Ассембли.** `Assets/Scripts/DarkCrossroad.Runtime.asmdef` покрывает все скрипты в `Assets/Scripts`, включая `SoundManager` и `GameMenuController`. Новые аудио-скрипты класть в `Assets/Scripts/Audio/` — они попадут в `DarkCrossroad.Runtime`. `Pause_menu` лежит вне `Assets/Scripts` (в `Assembly-CSharp`) и не должен использоваться.
- **Бинарные сцены.** `Dungeon 2.0.unity` — бинарный формат; текстовый анализ ненадёжен. Проверять listener/камеру в редакторе.
- **Лицензии.** Перед релизом проверить условия InfinityPBR/Fantacode/Brackeys/JRPG-пака; для внешних CC0 — сохранить attribution.
- **Размер/память.** Музыку — `Streaming`/Vorbis; короткие SFX — `Decompress On Load`; 3D — Force Mono. Иначе сборка/память вырастут.
- **Не все стихии есть в геймплее.** Сейчас `DaoType` = Sword/Fist/Body/Fire/Thunder; библиотека покрывает все 10 стихий на будущее. Не подключай все 10 в UI, пока нет контента.

---

## 8. Карта файлов

| Файл | Роль | Что делать |
|---|---|---|
| `Assets/Scripts/Inventary/Script/Sound/SoundManager.cs` | Старый синглтон | Оставить фасадом, наполнить/делегировать в `AudioService` |
| `Assets/Scripts/Combat/CombatAudio.cs` | Боевые звуки | Маршрутизировать в `AudioService`, добавить варианты/3D/категории |
| `Assets/Scripts/CombatSystem/EnemyAttackTelegraph.cs` | Звук замаха врага | Заменить `PlayClipAtPoint` на `AudioService.PlayAt` |
| `Assets/Scripts/Combat/AbilitySystem.cs` | Каст/блокировка | Каст по `DaoType`, `Spell Fail` на blocked |
| `Assets/Scripts/Combat/PlayerHealth.cs` | Урон/смерть игрока | Подписка на `OnDamaged/OnDied/OnRespawned` |
| `Assets/Scripts/Combat/PlayerRespawnService.cs` | Респавн | Отсчёт/респавн |
| `Assets/Scripts/Player/PlayerController.cs` | Движение/прыжок/кувырок | Хуки шагов/jump/land/dodge |
| `Assets/Scripts/Drop/HarvestableObject.cs` | Добыча | Публичный `ResourceType`, звуки по типу |
| `Assets/Scripts/Inventary/Script/Inventory.cs` | Инвентарь | `OnItemAdded/Equipped` |
| `Assets/Scripts/Inventary/Script/UI/InventoryPanelUI.cs` | Панель инвентаря | Open/Close |
| `Assets/Scripts/Inventary/Script/World/LootPickupController.cs` | Лут | `OnStatus` |
| `Assets/Scripts/Cultivation/Runtime/CultivationSystem.cs` | Прорыв/реалм | События прорыва |
| `Assets/Scripts/Cultivation/Runtime/CultivationCastController.cs` | Каст техник | `OnCast`/`OnMessage` |
| `Assets/Scripts/Cultivation/Runtime/DaoSystem.cs` | Дао | `OnDaoUnlocked` |
| `Assets/Scripts/Cultivation/Runtime/Breakthrough/BreakthroughSequence.cs` | Прорыв | `OnBreakthroughResult` |
| `Assets/Scripts/Cultivation/Runtime/UI/AlchemyPanelUI.cs` | Алхимия | Старт/успех/провал |
| `Assets/Scripts/Cultivation/Runtime/Meditation/MeditationController.cs` | Медитация | Старт/луп/стоп |
| `Assets/Scripts/UI/GameMenuController.cs` | Стек панелей | Регистрация звуковой панели |
| `Assets/Scripts/Input/ControlsSettingsPanel.cs` | Образец панели | Паттерн `OpenPanel/NotifyClosed` |
| `Assets/Ideals/Pause_menu.cs` | Легаси | Не оживлять |
| `Assets/Scenes/Game.unity` | Главная сцена | Listener, панель, SoundManager |
| `Assets/Scenes/Menu.unity` | Меню | Дублирующий listener |
| `Assets/Player.prefab` | Игрок | `CombatAudio` |
| `Assets/Prefabs/Enemies/EnemyCombat.prefab` | Враг | `EnemyAttackTelegraph` |

---

## 9. Что уже работает (не ломать)

- `CombatEvents.Impact` и `CombatAudio`: рабочая шина и назначенные клипы; смерть/блок различаются.
- `EnemyAttackTelegraph`: клип замаха и вспышка уже настроены.
- `GameMenuController`: стек панелей, Esc, кнопки культивации/техник/крафта; звуковую панель нужно только зарегистрировать.
- `ControlsSettingsPanel`: готовый образец рантайм-панели с `OpenPanel/NotifyClosed`, `PlayerPrefs` и работой при `Time.timeScale = 0`.
- `UiManager`: пауза и курсор; не трогать логику `Time.timeScale`.
- `InputRemapManager`/`SettingsManager`: биндинги; аудио не затрагивать.
- Библиотеки аудио: клипы уже в проекте; не нужно покупать базовый набор.

---

## 10. Приложение: быстрый маппинг «действие → библиотека»

| Действие | Библиотека | Примеры |
|---|---|---|
| Клик/hover UI | Brackeys, Ideals Buttons | `ButtonPress`, `ButtonHover`, `Click`, `CURSOL_OK`, `CURSOL_SELECT` |
| Открытие окна/сундука | `Inventary/Sound` | `OpenWindow.mp3` |
| Замах/удар мечом | Fantacode, InfinityPBR Sword | `sword swoosh`, `Sword_On_Flesh/Metal/Wood` |
| Удар кулаком | InfinityPBR Fist | `Fist_On_Flesh`, `Fist_On_Metal` |
| Блок/щит | Fantacode, InfinityPBR Shield | `hit blocked`, `Shield_On_Flesh` |
| Лук | InfinityPBR Bow & Arrow | `Arrow_Shot_1..4`, `Arrow_On_Flesh` |
| Промах | InfinityPBR Miss | `Miss_Hit_1..5` |
| Разрушение брони/оружия | InfinityPBR Breaks | `Metal_Armour_Break_1..4`, `Shield Break` |
| Каст Fire | Magic (Stereo)/Fire | `Fire_Warmup_Short_1..4_S` |
| Каст Thunder | Magic (Stereo)/Electric | `Electric_Warmup_Short_1..4_S` |
| Попадание Fire/Thunder | Magic (Stereo)/Fire, Electric | `Fire_Hit_1..3_S`, `Electric_Hit_1..3_S` |
| Провал каста | Magic (Stereo)/Generic | `Spell_Fail_1..5_S`, `Spell_Fizzle_1..3_S` |
| Шаги песок/камень | Ideals Girl/Movement | `foot_sand_r1..3`, `foot-stone-r1..3` |
| Прыжок/кувырок/приземление | Brackeys | `Whoosh`, `LandingFootsteps` |
| Смерть игрока | Brackeys | `DeathVoice`, `GameOver`, `RespawnCountdown` |
| Смерть врага | Fantacode, Brackeys | `scream`, `GruntVoice01/02` |
| Дерево/камень/ящик | InfinityPBR Sword/Breaks | `Sword_On_Wood`, `Sword_On_Metal`, `Metal_Armour_Break` |
| Огонь/кузница | Magic (Mono)/Fire/Loop | `Fire_Loop_Small/Medium/Large_M` |
| Вода | Magic (Mono)/Water | `Water_Explosion_1..3_M`, `Water_Hit_1..3_M` |
| Музыка исследования | JRPG Loops | `Whispers Beyond`, `Eternal Mists`, `Moonlit Journey`, `Azure Memories` |
| Музыка данжа | JRPG Loops | `Echoed Blades`, `Harmony Blades`, `Frostfire Tales` |
| Прорыв/победа | JRPG Tracks | `Divine Echo`, `Celestial Path` |

Этого набора достаточно, чтобы закрыть MVP без покупки новых ассетов; внешними остаются только атмосфера (ветер/лес/дождь/река) и, при желании, босс-музыка.
