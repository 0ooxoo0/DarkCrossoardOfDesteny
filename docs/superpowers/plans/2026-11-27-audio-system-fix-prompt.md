# Промт: подключить звук и настройки громкости

## РОЛЬ

Ты — senior Unity-инженер, отвечаешь за аудио, UI и геймплейные хуки. Работаешь в проекте `DarkCrossoardOfDesteny` (Unity, URP, PC, `DarkCrossroad.Runtime`). Твоя задача — сделать игру звучащей, не ломая бой, скиллы, ввод и культивацию.

## ГЛАВНАЯ ЦЕЛЬ

1. Вернуть звук в `Game.unity`: ровно один активный `AudioListener`, который переживает смену сцен.
2. Сделать единый аудио-сервис с категориями `Master / Music / UI / Ambience / Combat / Footsteps`.
3. Оживить уже нарисованную панель «Настройки звука» (`Canvas → PauseMenu → Настройки звука`): 4 существующих слайдера + тумблер + новый слайдер «Музыка», с сохранением в `PlayerPrefs`.
4. Подключить звуки UI, боя, движения, мира, инвентаря и культивации, используя **существующие** аудио-библиотеки.
5. Добавить музыку с кроссфейдом и затуханием на паузе.

Ничего не переписывай «с нуля»: в проекте уже есть клипы, события и панель. Нужно связать их.

## ИНВАРИАНТЫ (не нарушать)

- Не менять баланс, урон, кулдауны, стоимость Ци, логику боя/культивации.
- Не оживлять `Assets/Ideals/Pause_menu.cs`: он не прикреплён, импортирует `UnityEditor` в runtime и содержит мёртвые `AudioMixer`-поля. Новые настройки — отдельным компонентом.
- Не использовать `AudioListener.pause` для mute/паузы. Только `AudioListener.volume`/громкость источников. `AudioListener.pause` останавливает всё, включая музыку и UI, и не сохраняется.
- Сохранить публичный API `SoundManager.PlaySound(string)`, `PlaySound(string, float)`, `SoundExists`, чтобы не сломать `ConfirmationDialog` и старые вызовы.
- Ровно один активный `AudioListener` на сцену. Не добавлять слушатель на игрока, если он уже на камере.
- Все новые скрипты — в `Assets/Scripts/Audio/` (это `DarkCrossroad.Runtime`). Не создавай новый asmdef без необходимости.
- Не редактировать сторонние ассеты (InfinityPBR, Fantacode, Brackeys, JRPG Pack). Только ссылаться на клипы.
- Не писать `Debug.Log` на каждый звук. Ошибки — один раз на id, остальное — по флагу `verbose`.
- Фейды, кулдауны UI и панель работают на `Time.unscaledDeltaTime`/`Time.unscaledTime` (пауза ставит `Time.timeScale = 0`).
- Ключи `PlayerPrefs` стабильны: `audio.master`, `audio.music`, `audio.ui`, `audio.ambience`, `audio.combat`, `audio.footsteps`, `audio.muted`.
- Не трогать `InputRemapManager`, `ControlsSettingsPanel`, `SettingsManager` (кроме, при необходимости, чтения их паттернов).
- Не менять `Time.timeScale`-логику `UiManager`/`CombatFeedback`.

---

## СЛАЙС 0 — вернуть звук (P0)

### 0.1. `AudioListenerGuard`

Создай `Assets/Scripts/Audio/AudioListenerGuard.cs`.

Требования:

- Статический класс или `MonoBehaviour` с `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]` и подпиской на `SceneManager.sceneLoaded`.
- Найти все `AudioListener` в сцене, включая выключенные: `FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None)`.
- Выбрать лучший:
  1. слушатель на активной камере (`Camera.allCameras`, `camera.isActiveAndEnabled`);
  2. иначе слушатель на активном GameObject;
  3. иначе добавить `AudioListener` на первую активную камеру.
- Все остальные слушатели выключить (`listener.enabled = false`), не удаляя объекты.
- Если активной камеры нет — один `Debug.LogWarning` и выход.
- Сбросить `AudioListener.pause = false`.
- Выставить `AudioListener.volume = AudioSettingsStore.Muted ? 0f : AudioSettingsStore.Get(AudioChannel.Master)`.

Проверка в `Game.unity`:

- Сейчас единственный `AudioListener` — на `Main Camera` с `m_IsActive: 0`; активная `Camera` (URP) без слушателя.
- Гард должен добавить слушатель на активную `Camera` и выключить старый. Сцену вручную не правь, если гард справляется.
- В Play Mode не должно быть предупреждения Unity об отсутствии слушателя; `CombatAudio` должен быть слышен.

`Menu.unity`: два слушателя — гард оставит один. `Dungeon 2.0.unity` — бинарная сцена, проверь в редакторе; если она играется отдельно и там нет камеры/слушателя, добавь камеру или задокументируй, что сцена аддитивная.

### 0.2. `AudioBootstrap`

Создай `Assets/Scripts/Audio/AudioBootstrap.cs`:

```csharp
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
private static void Bootstrap()
{
    AudioSettingsStore.Load();
    AudioService.EnsureExists();
}
```

`AudioService` и `MusicDirector` — `DontDestroyOnLoad`, с guard от дублей.

---

## СЛАЙС 1 — аудио-сервис и настройки (P0)

### 1.1. `AudioChannel`

```csharp
public enum AudioChannel
{
    Master,
    Music,
    Ui,
    Ambience,
    Combat,
    Footsteps
}
```

### 1.2. `AudioSettingsStore`

Файл `Assets/Scripts/Audio/AudioSettingsStore.cs`.

Публичный API:

```csharp
public static class AudioSettingsStore
{
    public const string KeyMaster = "audio.master";
    // ... music/ui/ambience/combat/footsteps/muted

    public static float Get(AudioChannel channel);
    public static void Set(AudioChannel channel, float value); // clamp 0..1, пишет PlayerPrefs
    public static bool Muted { get; set; }
    public static event Action Changed;
    public static void Load();
    public static void Save();              // PlayerPrefs.Save()
    public static void ResetToDefaults();
}
```

Дефолты:

| Канал | Значение |
|---|---|
| Master | 0.8 |
| Music | 0.6 |
| UI | 0.8 |
| Ambience | 0.5 |
| Combat | 0.8 |
| Footsteps | 0.7 |
| Muted | false |

Правила:

- `Get(Master)` возвращает сохранённое значение; `Muted` — отдельный флаг.
- `Set` не пишет на диск каждый кадр: `PlayerPrefs.SetFloat` + `Changed`; `PlayerPrefs.Save()` — в `Save()` (вызывается панелью на `OnDisable`, `OnApplicationPause`, `OnApplicationQuit`).
- `Load` вызывается один раз до создания сервиса; повторный вызов не ломает значения.
- `ResetToDefaults` ставит дефолты, `Muted=false`, вызывает `Changed` и `Save`.

### 1.3. `SoundDefinition` + `SoundLibrary`

`Assets/Scripts/Audio/SoundDefinition.cs`:

```csharp
[Serializable]
public class SoundDefinition
{
    public string id;
    public AudioClip[] clips;          // варианты
    public AudioChannel channel;
    [Range(0f, 1f)] public float volume = 1f;
    public Vector2 pitchRange = new Vector2(0.97f, 1.03f);
    public float cooldown = 0.02f;
    public bool spatial;
    public float minDistance = 1f;
    public float maxDistance = 25f;
}
```

`Assets/Scripts/Audio/SoundLibrary.cs` — `ScriptableObject` с `List<SoundDefinition> sounds`, ленивым словарём `id → definition`, методами `Get(string id)`, `TryGet`, `Exists`.

Ассет: `Assets/Resources/Audio/SoundLibrary.asset` (создай папки). `AudioService` загружает его через `Resources.Load<SoundLibrary>("Audio/SoundLibrary")`; если ассета нет — один warning и работа с fallback-клипами.

### 1.4. `AudioService`

Файл `Assets/Scripts/Audio/AudioService.cs`.

Публичный API:

```csharp
public sealed class AudioService : MonoBehaviour
{
    public static AudioService Instance { get; }
    public static AudioService EnsureExists();

    public bool Exists(string id);
    public void Play(string id, float volumeScale = 1f, float pitch = 1f);
    public void PlayAt(string id, Vector3 position, float volumeScale = 1f, float pitch = 1f);
    public void PlayClip(AudioClip clip, AudioChannel channel, float volume = 1f,
                         float pitch = 1f, Vector3? position = null);
    public void StopAll();
}
```

Требования:

- Пул: 12 источников 2D + 8 источников 3D; `playOnAwake = false`, `loop = false`.
- Для 3D: `spatialBlend = 1`, `rolloffMode = Logarithmic`, `minDistance/maxDistance` из `SoundDefinition`.
- Для 2D: `spatialBlend = 0`.
- `Play`: найти определение; выбрать случайный клип; проверить кулдаун по id (`Time.unscaledTime`); выбрать свободный источник (или самый тихий); выставить `volume = channelVolume * definition.volume * volumeScale`, `pitch = Random.Range(pitchRange.x, pitchRange.y) * pitch`; `PlayOneShot`.
- `PlayAt`: то же, но `transform.position = position`, 3D.
- `PlayClip`: для обратной совместимости `CombatAudio`/`EnemyAttackTelegraph`; без библиотеки.
- `AudioListener.volume = Muted ? 0f : Get(Master)`; подписка на `AudioSettingsStore.Changed`.
- Если `SoundLibrary` не назначена/не найдена — `Play` пишет warning один раз на id и не спамит.
- Не логировать каждый звук.
- `StopAll` останавливает все источники (для смены сцены/выхода).

### 1.5. `SoundManager` — фасад

Измени `Assets/Scripts/Inventary/Script/Sound/SoundManager.cs`:

- Оставь `Instance`, `DontDestroyOnLoad`, `Awake`.
- `PlaySound(name)` → `AudioService.EnsureExists().Play(name)`.
- `PlaySound(name, volume)` → `AudioService.EnsureExists().Play(name, volume)`.
- `SoundExists(name)` → `AudioService.EnsureExists().Exists(name)`.
- `StopSound()` → `AudioService.EnsureExists().StopAll()`.
- `AddSound`/`RemoveSound` оставь, но помечай `[Obsolete]` и не используй; библиотека — источник правды.
- Убери `Debug.Log` на каждый звук; оставь warning только если id не найден (один раз).
- `soundList` в сцене можно оставить пустым; не удаляй поле, чтобы не ломать сериализацию.

### 1.6. `SoundLibraryBuilder` (Editor)

Файл `Assets/Editor/SoundLibraryBuilder.cs` (рядом с `CultivationGameSceneSetup.cs`, в `Assembly-CSharp-Editor`).

- `[MenuItem("Tools/Audio/Build Sound Library")]`.
- Создаёт/перезаписывает `Assets/Resources/Audio/SoundLibrary.asset`.
- Для каждой записи: `AssetDatabase.LoadAssetAtPath<AudioClip>(path)`; если путь — папка, загрузить все `.wav/.mp3/.ogg` в ней (рекурсивно) как варианты, отсортировать по имени.
- Для one-shot записей не добавляй файлы с `Loop` в имени (например, `Generic_Whooshing_Loop_S.wav`); для `world.fire.loop`/`cultivation.meditate.loop` указывай конкретный файл, а не папку.
- Заполни таблицу из раздела «Карта клипов» ниже. Если клип не найден — `Debug.LogWarning` с id и путём, не падай.
- После сборки: `AssetDatabase.SaveAssets()`, `AssetDatabase.Refresh()`.

---

## СЛАЙС 2 — панель «Настройки звука» (P0)

### 2.1. `AudioSettingsPanel`

Файл `Assets/Scripts/Audio/AudioSettingsPanel.cs`, `[DisallowMultipleComponent]`.

Поведение:

- `OnEnable`: `GameMenuController.Instance?.OpenPanel(gameObject)`; `BuildIfNeeded()`; `RefreshFromSettings()`.
- `OnDisable`: `GameMenuController.Instance?.NotifyClosed(gameObject)`; `AudioSettingsStore.Save()`; если панель закрыли вместе с родителем (`gameObject.activeSelf && !gameObject.activeInHierarchy`) — `gameObject.SetActive(false)`, чтобы она не всплыла при следующем открытии паузы (как в `ControlsSettingsPanel`).
- `public void Close()`: `gameObject.SetActive(false)`. Нужен, чтобы `GameMenuController.CloseTopPanel()` (он вызывает `SendMessage("Close")`) закрывал панель по Esc, а не всю паузу.
- `OnApplicationPause`/`OnApplicationQuit`: `AudioSettingsStore.Save()`.

### 2.2. Поиск элементов

Панель: `Canvas → PauseMenu → Настройки звука` (`m_IsActive: 0`).

Найди дочерние объекты по именам:

- `Кнопки` → `Slider` → `AudioChannel.Ui`
- `Окружение` → `Slider` → `AudioChannel.Ambience`
- `Удары` → `Slider` → `AudioChannel.Combat`
- `Передвижение` → `Slider` → `AudioChannel.Footsteps`
- `Звук (Кулючить/выключить)` → `Toggle` → mute
- `Музыка` → `Slider` → `AudioChannel.Music` (создать, см. 2.3)

Если элемент не найден — `Debug.LogWarning` с именем и списком детей, не падай.

### 2.3. Слайдер «Музыка»

Клонируй строку `Передвижение` (весь GameObject слайдера с подписью):

- имя `Музыка`;
- `RectTransform.anchoredPosition = new Vector2(0f, -97f)` (шаг строк 50 px: 103, 53, 3, -47, -97);
- `sizeDelta = new Vector2(300f, 40f)`;
- подпись внутри — `Музыка`;
- `Slider.minValue = 0f`, `maxValue = 1f`;
- подпиши на `AudioChannel.Music`.

Если хочешь добавить общий слайдер громкости (рекомендуется, но не обязательно): клонируй ещё одну строку, имя `Общая громкость`, `y = -147`, канал `Master`. Тумблер остаётся mute.

### 2.4. Подключение слайдеров

Для каждого слайдера:

```csharp
slider.minValue = 0f;
slider.maxValue = 1f;
slider.SetValueWithoutNotify(AudioSettingsStore.Get(channel));
slider.onValueChanged.RemoveAllListeners(); // снимает runtime-слушатели
slider.onValueChanged.AddListener(v =>
{
    AudioSettingsStore.Set(channel, v);
    UpdateValueLabel(slider, channel);
});
```

- Старые persistent-вызовы с `m_Target: 0` можно не трогать: Unity пропускает null-target. Но в редакторе лучше очистить `OnValueChanged` у четырёх слайдеров и тумблера, чтобы не путали.
- `UpdateValueLabel`: найди дочерний `Text (TMP)` и обнови текст до `"Кнопки: 80%"` (сохрани исходное имя). Если текст общий/не подходит — добавь отдельный `TMP_Text` справа от слайдера.
- Не вызывай `AudioSettingsStore.Save()` на каждый пиксель; сохраняй на `OnDisable`/`OnApplicationPause`/`OnApplicationQuit`.

### 2.5. Тумблер

```csharp
toggle.SetIsOnWithoutNotify(!AudioSettingsStore.Muted);
toggle.onValueChanged.RemoveAllListeners();
toggle.onValueChanged.AddListener(on => AudioSettingsStore.Muted = !on);
```

- `isOn = true` означает «звук включён».
- Не используй `AudioListener.pause`.

### 2.6. Кнопка «Назад»

- Убедись, что `Назад (1)` вызывает `AudioSettingsPanel.Close()` (можно добавить `Button.onClick` в рантайме, если старый persistent-вызов сломан).
- После закрытия панели хаб «Настройки» остаётся активным под ней — это нормально.
- Esc: `GameMenuController` закроет панель через `CloseTopPanel` → `SendMessage("Close")`; поэтому `Close()` обязателен.

### 2.7. `AudioSettingsBootstrap`

Файл `Assets/Scripts/Audio/AudioSettingsBootstrap.cs`:

- `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` + `SceneManager.sceneLoaded`.
- Найти GameObject с именем `Настройки звука` (по всем корням сцены, включая inactive).
- Если панели нет — тихо выйти.
- Если на панели уже есть `AudioSettingsPanel` — не добавлять.
- Если панель активна — выключить (как `ControlsSettingsBootstrap`).
- `panel.AddComponent<AudioSettingsPanel>()`.

### 2.8. Сброс и тест (P2, но полезно)

- Кнопка `Сброс` под слайдерами: `AudioSettingsStore.ResetToDefaults(); panel.RefreshFromSettings();`.
- Кнопка `Проверить`: проиграть `ui.confirm` на текущей громкости UI.
- Не обязательны для приёмки; сделай, если останется время.

---

## СЛАЙС 3 — UI-звуки (P1)

### 3.1. `UiSoundEmitter` + `UiSoundBinder`

Файлы:

- `Assets/Scripts/Audio/UiSoundEmitter.cs`
- `Assets/Scripts/Audio/UiSoundBinder.cs`
- `Assets/Scripts/Audio/UiSoundSuppressor.cs` (маркер «не добавлять звук»)

`UiSoundEmitter`:

- `[DisallowMultipleComponent]`.
- Реализует `IPointerEnterHandler`, `IPointerClickHandler`.
- `OnPointerEnter`: если `Selectable.interactable` — `AudioService.Play("ui.hover", 0.6f)` с кулдауном 0.05 с.
- `OnPointerClick`: если `Selectable.interactable` — `AudioService.Play("ui.click")`.
- Не играет, если на объекте/родителе есть `UiSoundSuppressor`.

`UiSoundBinder`:

- `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` + `SceneManager.sceneLoaded`.
- Найти все `Button` (включая inactive), добавить `UiSoundEmitter`, если его нет и нет suppressor.
- Раз в 2 секунды (unscaled) сканировать новые кнопки — панели культивации строятся в рантайме.
- Не сканировать каждый кадр.

### 3.2. Панели

Добавь `AudioService.Play("ui.open")` в начало `Open` и `AudioService.Play("ui.close")` в `Close` для:

- `InventoryPanelUI`
- `CultivationUI`
- `SkillListUI`
- `TechniqueListUI`
- `AlchemyPanelUI`
- `BreakthroughUI`
- `DaoTreeUI`
- `MeditationScreenUI`

Если панель открывается кнопкой, которая уже играет `ui.click`, звуки сложатся; это допустимо. Если слишком шумно — поставь `UiSoundSuppressor` на кнопку или не играй `ui.open` для этой панели.

`ConfirmationDialog` уже вызывает `SoundManager.PlaySound`; после фасада это заработает. Добавь `UiSoundSuppressor` на его кнопки, чтобы не было двойного клика, или оставь как есть (он не в сцене).

### 3.3. Слайдеры/тумблеры (опционально)

- `UiSelectableSound` на `Slider`: `ui.slider` с кулдауном 0.08 с.
- `UiSelectableSound` на `Toggle`: `ui.toggle`.
- Не обязательно для приёмки; UI-клики важнее.

---

## СЛАЙС 4 — бой и движение (P1)

### 4.1. `CombatAudio`

Измени `Assets/Scripts/Combat/CombatAudio.cs`:

- Оставь сериализованные `AudioClip` как fallback.
- Добавь строковые id:

```csharp
[SerializeField] private string swingId = "combat.swing.light";
[SerializeField] private string hitId = "combat.hit.flesh";
[SerializeField] private string blockId = "combat.block";
[SerializeField] private string deathId = "combat.death.humanoid";
[SerializeField] private string castId = "combat.cast.generic";
```

- `PlaySwing()`: `AudioService.Play(swingId, volume, RandomPitch(0.95f, 1.05f))`; если id нет — `PlayClip(swingClip, Combat, volume)`.
- `PlayCast()`: то же для `castId`.
- `HandleImpact`:
  - `Blocked` → `combat.block` (2D, у игрока).
  - `Killed`:
    - `impact.Victim.GetComponent<PlayerHealth>() != null` → `combat.death.player` + `music.death` (через `MusicDirector`).
    - `HarvestableObject` с `Resource == ResourceType.Tree` → `world.tree.fall`;
    - `Resource == ResourceType.Stone` → `world.stone.break`;
    - `Resource == ResourceType.Crate` → `world.crate.break`;
    - `EnemyHealth`/`AnimalAI` → `combat.death.humanoid`/`combat.death.animal`.
  - Обычный удар:
    - `PlayerHealth` → `combat.hurt.player` (голос) + `combat.hit.flesh`;
    - `HarvestableObject.Resource == Tree/Crate` → `combat.hit.wood`;
    - `HarvestableObject.Resource == Stone` → `combat.hit.stone`;
    - `EnemyHealth`/`AnimalAI` → `combat.hit.flesh`.
  - Мир — `AudioService.PlayAt(id, impact.Point)`; игрок — `AudioService.Play(id)`.
- Кулдаун 0.04 с сохрани; для `combat.hurt.player` добавь 0.15 с, чтобы голос не спамил.
- Не играй `combat.hit.flesh` и `combat.hurt.player` одновременно на игроке, если получается каша: оставь голос + тихий hit.

Добавь в `HarvestableObject`:

```csharp
public ResourceType Resource => resourceType;
```

### 4.2. `PlayerAudioFeedback`

Файл `Assets/Scripts/Audio/PlayerAudioFeedback.cs` (на игроке).

- Подписка на `PlayerHealth.OnDamaged` → `combat.hurt.player` (кулдаун 0.15 с).
- `OnDied` → `combat.death.player` + `MusicDirector.Instance?.PlayStinger("music.death")`.
- `OnRespawned` → `ui.respawn` (или `combat.respawn`).
- Не дублируй смерть, если `CombatAudio` уже сыграл `combat.death.player`: проверь, что `OnDied` и `CombatEvents.Impact` не дают два одинаковых звука в один кадр; для смерти игрока оставь один источник (лучше `PlayerAudioFeedback`, а `CombatAudio` для player victim не играет death).

### 4.3. `FootstepController`

Файл `Assets/Scripts/Audio/FootstepController.cs` (на игроке).

- Нужен `PlayerController.CurrentSpeed` (public) или `agent.velocity.magnitude`; если `currentSpeed` приватный — добавь `public float CurrentSpeed => currentSpeed;`.
- Интервал шага: 0.45 с при скорости < 0.6, 0.32 с при беге; не играй стоя.
- Поверхность: raycast вниз (`transform.position + Vector3.up * 0.2f`, 0.6 м, ground mask). Если `Terrain`/коллайдер содержит `sand` — `footstep.sand`; иначе `footstep.stone`; если ничего не найдено — `footstep.generic`.
- Варианты и питч — через `SoundLibrary` (3 варианта на поверхность).
- `PlayerController.TryJump` → `movement.jump`.
- При переходе `isLanding` в `true` в `UpdateJump` → `movement.land`.
- `TryDodge` → `movement.dodge`.
- Громкость шагов — `0.5–0.7`, чтобы не заглушали бой.

### 4.4. `EnemyAttackTelegraph`

- Замени `AudioSource.PlayClipAtPoint(warningClip, ...)` на `AudioService.PlayAt("combat.telegraph", transform.position + Vector3.up, volume)`.
- Если id нет — fallback на `warningClip` через `AudioService.PlayClip`.
- Кулдаун не нужен: телеграф и так по событию атаки.

### 4.5. `AbilitySystem`

- При успешном касте (`OnAbilityActivated` или в точке, где сейчас вызывается `PlayCast`) выбери id:
  - `ability.requiredDao == DaoType.Fire` → `combat.cast.fire`;
  - `DaoType.Thunder` → `combat.cast.thunder`;
  - иначе → `combat.cast.generic`.
- `OnAbilityActivationBlocked` → `combat.spell.fail` с кулдауном 0.25 с (причина уже приходит строкой; можно логировать только в verbose).
- Если способность использует `MagicProjectile`/`MagicZone` и урон идёт не через `CombatEvents.Impact`, добавь звук попадания:
  - в `MagicProjectile.Configure`/`MagicZone.Spawn` передай `impactSoundId` (Fire/Thunder/Generic) и играй `AudioService.PlayAt` в точке попадания;
  - или в `AbilitySystem` после применения урона.
- Не добавляй стихии, которых нет в `DaoType` (сейчас Sword/Fist/Body/Fire/Thunder).

### 4.6. `CultivationCastController`

- Подпишись на `OnCast` → `cultivation.cast.fire/thunder/generic` по `technique.DaoType`.
- Подпишись на `OnMessage` → если сообщение начинается с `Перезарядка`, `Не хватает Ци`, `Недоступно`, `Слот` — `combat.spell.fail` с кулдауном 0.25 с.
- `OnCast` также может играть `cultivation.impact.*` в точке цели; для MVP достаточно каста + `Spell Fail`.

---

## СЛАЙС 5 — мир, инвентарь, культивация (P1)

### 5.1. `HarvestableAudio`

Файл `Assets/Scripts/Audio/HarvestableAudio.cs` (на объектах с `HarvestableObject` или глобальный подписчик).

- `Damaged` → `world.harvest.wood/stone/flesh` по `Resource` (`Tree/Crate` → wood, `Stone` → stone, `Enemy` → flesh), `PlayAt`, кулдаун 0.08.
- `OnDied` → `world.tree.fall`/`world.stone.break`/`world.crate.break`/`combat.death.animal`, `PlayAt`.
- Не дублируй с `CombatAudio`: если `CombatAudio` уже играет hit по `CombatEvents.Impact`, `HarvestableAudio` может только death. Выбери один слой: `CombatAudio` — hit/death по impact; `HarvestableAudio` — только death, если impact не пришёл (например, магия через `SendMessage`). Для MVP: `CombatAudio` — hit, `HarvestableAudio` — death.

### 5.2. `InventoryAudio`

Файл `Assets/Scripts/Audio/InventoryAudio.cs`.

- `Inventory.OnItemAdded` → `ui.item.add` (кулдаун 0.1). Для лута из контейнера используй `world.loot.pickup` вместо `ui.item.add`, не оба.
- `Inventory.OnItemEquipped`/`Unequipped` → `ui.equip`.
- `LootPickupController.OnStatus` → только ошибки (текст содержит «нет места», «недостаточно», «нельзя») → `ui.denied`; успех не дублируй, он уже пришёл через `Inventory.OnItemAdded`.
- `WorldLootContainer.OnEmptied` → `world.chest.empty` (или `ui.close`).
- Не играй на каждый предмет в стаке; только на изменение.

### 5.3. Панели

`Open`/`Close` — `ui.open`/`ui.close` (см. 3.2).

### 5.4. `CultivationAudio`

Файл `Assets/Scripts/Audio/CultivationAudio.cs`.

- `BreakthroughSequence.OnBreakthroughStarted` → `cultivation.breakthrough.start`.
- `BreakthroughSequence.OnBreakthroughResult`:
  - `Success` → `cultivation.breakthrough.success` + `ui.reward` + `MusicDirector.PlayStinger("music.breakthrough")`;
  - `Failed` → `cultivation.breakthrough.fail` + `combat.spell.fail`.
- `CultivationSystem.OnBreakthroughSucceeded` → `cultivation.realm.up`.
- `DaoSystem.OnDaoUnlocked` → `cultivation.dao.unlock`.
- `DaoSystem.OnTechniqueLearned` → `cultivation.technique.learn`.
- `MeditationController.OnMeditationStarted` → `cultivation.meditate.start` + loop `cultivation.meditate.loop` (через `AudioService` ambience/loop source);
- `OnMeditationStopped` → stop loop;
- `OnMeditationInterrupted` → `combat.spell.fizzle`.
- `AlchemyService`: добавь `public event Action<AlchemyResult> OnCrafted;` и вызывай после `Craft`; `CultivationAudio` слушает:
  - success → `cultivation.alchemy.success`;
  - fail → `cultivation.alchemy.fail`.
  Если не хочешь менять сервис — подпишись в `AlchemyPanelUI` после `service.Craft(...)`.
- `CultivationHooks.BossDefeated` → `MusicDirector.PlayStinger("music.victory")` (если есть босс).

---

## СЛАЙС 6 — музыка и атмосфера (P1/P2)

### 6.1. `MusicDirector`

Файл `Assets/Scripts/Audio/MusicDirector.cs`, `DontDestroyOnLoad`.

- Два `AudioSource` для кроссфейда, `loop = true`, `playOnAwake = false`, `spatialBlend = 0`.
- `MusicContext` enum: `Menu`, `Exploration`, `Dungeon`, `Combat`.
- `PlayContext(MusicContext context, float fade = 1.5f)`.
- `PlayStinger(string id, float duckSeconds = 2f)` — отдельный источник, музыка приглушается на время.
- `SetDucked(bool)` — множитель 0.5 на музыку (пауза/диалог).
- Плейлисты:

| Контекст | Треки (Loops/ogg) |
|---|---|
| Menu | `1. Immortal Dream.ogg` (Tracks) |
| Exploration | `3. Whispers Beyond`, `7. Eternal Mists`, `10. Moonlit Journey`, `8. Azure Memories` |
| Dungeon | `4. Echoed Blades`, `12. Harmony Blades`, `9. Frostfire Tales` |
| Combat | `12. Harmony Blades` или `4. Echoed Blades` (опционально) |

- Смена трека — по завершении/кроссфейду; не повторять один и тот же два раза подряд.
- Сцена: `Game` → Exploration; `Dungeon 2.0` → Dungeon; `Menu` → Menu; `AutoMap` → ничего (редакторская сцена).
- Пауза: `GameMenuController`/`UiManager` при открытии паузы вызывают `MusicDirector.SetDucked(true)`, при закрытии — `false`. Музыка не останавливается.
- Бой (опционально): подписка на `CombatEvents.Impact`; если игрок — участник, `combatUntil = Time.unscaledTime + 8f`; в `Update` переключать Exploration ↔ Combat.
- Громкость: `source.volume = AudioSettingsStore.Get(Music) * duckMultiplier`; подписка на `Changed`.
- `Muted`/`Master` уже применяются через `AudioListener.volume` в `AudioService`; не дублируй.

### 6.2. Амбиент

- `AudioService` — один loop-источник для амбиента.
- `PlayAmbience(id)`/`StopAmbience(fade)`.
- `Fire_Loop_Medium_M` у кузницы/костра; `Water` лупы/всплески у воды.
- Ветер/лес/дождь/река — внешние CC0 (freesound.org, OpenGameArt). Если добавляешь — сохрани лицензии в `docs/audio-licenses.md` и не коммить без указания источника.
- `AmbienceZone` (опционально): триггер-коллайдер, включает/выключает луп с фейдом. Не обязателен для MVP.

### 6.3. Импорт музыки

- `Load Type = Streaming`, `Compression Format = Vorbis`, `Quality = 0.7`, `Preload Audio Data = false`, `Force To Mono = false`.
- Короткие SFX: `Decompress On Load`, `Compression Format = ADPCM` (или Vorbis), `Force To Mono = true` для 3D/2D one-shot.
- Длинные лупы магии/амбиента: `Compressed In Memory` или `Streaming`.
- Не менять импорт сторонних паков без необходимости; настройки применять к копиям/своим ассетам.

---

## КАРТА КЛИПОВ (заполнить `SoundLibrary`)

Пути относительно `Assets/`. Для папок — все аудиофайлы как варианты. Для краткости `Magic (Stereo)`, `Magic (Mono)`, `_Combined Clips (Magic)` и `Battle 1` — это `Sound/InfinityPBR/Sound Library/...`. Для `Sword_On_Wood/Metal/Flesh` в `combat.hit.*`/`world.harvest.*` бери файлы с `Impact` в имени; `Sword_*`/`Flesh_*` — это другие слои.

### UI

| id | Путь | Когда |
|---|---|---|
| `ui.hover` | `Ideals/Menu/MenuSaves/Brackeys/2D Mega Pack/Sounds/ButtonHover.wav` | наведение |
| `ui.click` | `.../ButtonPress.wav` | клик |
| `ui.back` | `.../Click.wav` | назад/закрыть |
| `ui.open` | `Scripts/Inventary/Sound/OpenWindow.mp3` | открытие панели/окна |
| `ui.close` | `Scripts/Inventary/Sound/OpenWindow.mp3` (pitch 0.9) | закрытие |
| `ui.confirm` | `.../Bonus.wav` | подтверждение |
| `ui.cancel` | `.../Click.wav` (pitch 0.8) | отмена |
| `ui.error` | `Sound/InfinityPBR/Sound Library/Magic (Stereo)/Generic/Spell Fail/Spell_Fail_1..5_S.wav` | ошибка/недоступно |
| `ui.tab` | `Ideals/Sounds/Buttons/CURSOL_SELECT.wav.mp3` | смена вкладки |
| `ui.slider` | `Ideals/Sounds/Buttons/c3490_move6.wav.mp3` | слайдер (throttle) |
| `ui.toggle` | `.../ButtonPress.wav` | тумблер |
| `ui.countdown` | `.../RespawnCountdown.wav` | отсчёт респавна |
| `ui.reward` | `.../Bonus.wav` | награда/уровень |
| `ui.item.add` | `.../Bonus.wav` (pitch 1.1, volume 0.6) | предмет получен |
| `ui.equip` | `.../ButtonPress.wav` (pitch 0.9) | экипировка |

### Бой

| id | Путь | Когда |
|---|---|---|
| `combat.swing.light` | `Unity Technologies/Fantacode Studios/Melee Combat System/Sfx/sword swoosh.wav` | замах |
| `combat.swing.heavy` | тот же, pitch 0.85 | тяжёлый замах |
| `combat.hit.flesh` | `.../sword-hit-flesh.wav` | попадание по живой цели |
| `combat.hit.wood` | `Sound/InfinityPBR/Sound Library/Battle 1/Sword/Sword_On_Wood` | дерево/ящик |
| `combat.hit.stone` | `.../Sword_On_Metal` | камень/металл |
| `combat.block` | `.../hit blocked.wav` | блок |
| `combat.clash` | `.../sword clash.wav` | столкновение клинков |
| `combat.death.humanoid` | `.../scream.wav` | смерть гуманоида |
| `combat.death.animal` | `Ideals/Menu/MenuSaves/Brackeys/2D Mega Pack/Sounds/GruntVoice01.wav` | смерть животного |
| `combat.death.player` | `.../DeathVoice.wav` | смерть игрока |
| `combat.hurt.player` | `Ideals/Sounds/Girl/TakeDamage/voice-fx-damage-m-1.wav.mp3` | игрок получил урон |
| `combat.telegraph` | `.../hand swoosh delayed.wav` | замах врага |
| `combat.cast.fire` | `Magic (Stereo)/Fire/Warmup Short/Fire_Warmup_Short_1..4_S.wav` | каст Fire |
| `combat.cast.thunder` | `Magic (Stereo)/Electric/Warmup Short/Electric_Warmup_Short_1..4_S.wav` | каст Thunder |
| `combat.cast.generic` | `Magic (Stereo)/Generic/Buff/Generic_Buff_1..3_S.wav` | прочий каст |
| `combat.impact.fire` | `Magic (Stereo)/Fire/Hit/Fire_Hit_1..3_S.wav` | попадание Fire |
| `combat.impact.thunder` | `Magic (Stereo)/Electric/Hit/Electric_Hit_1..3_S.wav` | попадание Thunder |
| `combat.impact.generic` | `Magic (Stereo)/Generic/Whoosh/Generic_Whoosh_1..3_S.wav` | прочее попадание |
| `combat.explosion.fire` | `Magic (Stereo)/Fire/Explosion/Fire_Explosion_1..3_S.wav` | AoE Fire |
| `combat.explosion.thunder` | `Magic (Stereo)/Electric/Explosion/Electric_Explosion_1..3_S.wav` | AoE Thunder |
| `combat.spell.fail` | `Magic (Stereo)/Generic/Spell Fail/Spell_Fail_1..5_S.wav` | нет Ци/КД/Дао |
| `combat.spell.fizzle` | `Magic (Stereo)/Generic/Spell Fizzle/Spell_Fizzle_1..3_S.wav` | прерывание |
| `combat.arrow.shot` | `Battle 1/Bow & Arrow/Arrow Shot/Arrow_Shot_1..4.wav` | выстрел |
| `combat.arrow.hit` | `Battle 1/Bow & Arrow/Arrow_On_Flesh` | попадание стрелы |
| `combat.miss` | `Battle 1/Miss/Miss_Hit_1..5.wav` | промах |
| `combat.break.armor` | `Battle 1/Breaks/Metal Armour/Metal_Armour_Break_1..4.wav` | броня сломана |
| `combat.break.weapon` | `Battle 1/Breaks/Metal Weapon` | оружие сломано |
| `combat.break.shield` | `Battle 1/Breaks/Shield Break` | щит сломан |

### Движение

| id | Путь | Когда |
|---|---|---|
| `footstep.sand` | `Ideals/Sounds/Girl/Movement/Sand Foot/foot_sand_r1..3.wav_1.mp3` | песок |
| `footstep.stone` | `.../Stone Foot/foot-stone-r1..3.wav.mp3` | камень |
| `footstep.generic` | `.../c3270_foot1..4.wav.mp3` | по умолчанию |
| `movement.jump` | `Ideals/Menu/MenuSaves/Brackeys/2D Mega Pack/Sounds/Whoosh.wav` (pitch 1.2) | прыжок |
| `movement.land` | `.../LandingFootsteps.wav` | приземление |
| `movement.dodge` | `.../Whoosh.wav` (pitch 1.1) | кувырок |
| `movement.sword.swing` | `Ideals/Sounds/Girl/Sword Movement/swing-sword.wav.mp3` | замах (опционально) |

### Мир

| id | Путь | Когда |
|---|---|---|
| `world.harvest.wood` | `Battle 1/Sword/Sword_On_Wood` | дерево/ящик |
| `world.harvest.stone` | `Battle 1/Sword/Sword_On_Metal` | камень |
| `world.harvest.flesh` | `Battle 1/Sword/Sword_On_Flesh` | животное |
| `world.tree.fall` | `Ideals/Menu/MenuSaves/Brackeys/2D Mega Pack/Sounds/Explosion.wav` (pitch 0.7) | дерево упало |
| `world.stone.break` | `Battle 1/Breaks/Metal Armour` | камень разрушен |
| `world.crate.break` | `Battle 1/Breaks/Wood Weapon` | ящик разрушен |
| `world.loot.pickup` | `.../Bonus.wav` | лут |
| `world.loot.denied` | `.../Click.wav` (pitch 0.7) | инвентарь полон |
| `world.chest.open` | `Scripts/Inventary/Sound/OpenWindow.mp3` (pitch 0.8) | сундук/дверь |
| `world.fire.loop` | `Magic (Mono)/Fire/Loop/Fire_Loop_Medium_M.wav` | костёр/кузница |
| `world.water.splash` | `Magic (Mono)/Water/Explosion/Water_Explosion_1..3_M.wav` | вода |

### Культивация

| id | Путь | Когда |
|---|---|---|
| `cultivation.cast.fire` | `combat.cast.fire` | каст техники Fire |
| `cultivation.cast.thunder` | `combat.cast.thunder` | каст техники Thunder |
| `cultivation.cast.generic` | `combat.cast.generic` | прочий каст |
| `cultivation.qi.gain` | `Ideals/Sounds/Girl/spark.WAV.mp3` | получение Ци |
| `cultivation.qi.empty` | `combat.spell.fizzle` | Ци закончилась |
| `cultivation.meditate.start` | `Magic (Stereo)/Generic/Humming & Pulsing/Generic_Pulsing_1_S.wav` | старт медитации |
| `cultivation.meditate.loop` | тот же, loop | медитация |
| `cultivation.breakthrough.start` | `Magic (Stereo)/HolyLight/Warmup Long/HolyLight_Warmup_Long_1_S.wav` | старт прорыва |
| `cultivation.breakthrough.success` | `Magic (Stereo)/HolyLight/Explosion/HolyLight_Explosion_1_S.wav` | успех |
| `cultivation.breakthrough.fail` | `Magic (Stereo)/EvilDark/Hit/EvilDark_Hit_1_S.wav` | провал |
| `cultivation.alchemy.start` | `Magic (Mono)/Fire/Loop/Fire_Loop_Small_M.wav` | старт алхимии |
| `cultivation.alchemy.success` | `_Combined Clips (Magic)/Buffs/BuffCombo_0.wav` | успех |
| `cultivation.alchemy.fail` | `combat.spell.fizzle` | провал |
| `cultivation.dao.unlock` | `Magic (Stereo)/HolyLight/Warmup Short/HolyLight_Warmup_Short_1_S.wav` | открытие Дао |
| `cultivation.technique.learn` | `ui.reward` | изучение техники |
| `cultivation.realm.up` | `cultivation.breakthrough.success` + `music.breakthrough` | новый реалм |

### Музыка

| id | Путь | Когда |
|---|---|---|
| `music.menu` | `Sound/Free JRPG Music Pack/Tracks/ogg/1. Immortal Dream.ogg` | меню |
| `music.exploration.1` | `Loops/ogg/3. Whispers Beyond (Loop).ogg` | исследование |
| `music.exploration.2` | `Loops/ogg/7. Eternal Mists (Loop).ogg` | исследование |
| `music.exploration.3` | `Loops/ogg/10. Moonlit Journey (Loop).ogg` | исследование |
| `music.exploration.4` | `Loops/ogg/8. Azure Memories (Loop).ogg` | исследование |
| `music.dungeon.1` | `Loops/ogg/4. Echoed Blades (Loop).ogg` | данж |
| `music.dungeon.2` | `Loops/ogg/12. Harmony Blades (Loop).ogg` | данж |
| `music.dungeon.3` | `Loops/ogg/9. Frostfire Tales (Loop).ogg` | данж |
| `music.combat` | `Loops/ogg/12. Harmony Blades (Loop).ogg` | бой (опционально) |
| `music.breakthrough` | `Tracks/ogg/6. Divine Echo.ogg` | стейтер прорыва |
| `music.death` | `Ideals/Menu/MenuSaves/Brackeys/2D Mega Pack/Sounds/GameOver.wav` | смерть |
| `music.victory` | `Tracks/ogg/11. Celestial Path.ogg` | победа |

### Амбиент

| id | Путь | Когда |
|---|---|---|
| `amb.fire` | `Magic (Mono)/Fire/Loop/Fire_Loop_Medium_M.wav` | костёр/кузница |
| `amb.water` | внешний CC0 | река/озеро |
| `amb.wind` | внешний CC0 | высокогорье |
| `amb.forest` | внешний CC0 | лес |

---

## КРИТЕРИИ ПРИЁМКИ (проверить в Play Mode)

1. `Game.unity`: в консоли нет предупреждения об отсутствии `AudioListener`; ровно один активный слушатель; `CombatAudio` слышен.
2. `Menu.unity`: один активный слушатель, нет предупреждения о дубликате.
3. Панель «Настройки звука» открывается из `PauseMenu → Настройки → Звук`; слайдеры «Кнопки/Окружение/Удары/Передвижение/Музыка» двигаются и мгновенно меняют громкость; тумблер выключает/включает всё; после перезапуска значения сохранены.
4. Esc на открытой панели закрывает панель, а не всю паузу; повторный Esc закрывает паузу.
5. Кнопки меню/паузы щёлкают; hover тише клика; панели открываются/закрываются со звуком.
6. Бой: замах, попадание по плоти/дереву/камню, блок, смерть, каст — разные звуки; повторные удары не трещат; смерть игрока/респавн слышны.
7. Fire/Thunder кастуются и попадают по-разному; при нехватке Ци/КД/неоткрытом Дао — `Spell Fail`, не чаще 0.25 с.
8. Шаги по песку/камню, прыжок, приземление, кувырок слышны.
9. Рубка дерева, добыча камня, смерть животного, лут, экипировка, алхимия, прорыв, Дао, медитация слышны.
10. Музыка играет в `Game`/`Dungeon`, кроссфейдится, не режется паузой, приглушается на паузе.
11. Нет `Debug.Log` на каждый звук; нет ошибок/спама в консоли; настройки работают при `Time.timeScale = 0`.
12. Смена сцены не создаёт второй `AudioService`/`MusicDirector`/`AudioListener`.

---

## ЧЕГО НЕ ДЕЛАТЬ

- Не оживлять `Pause_menu.cs` и не добавлять его в сцену.
- Не использовать `AudioListener.pause` для mute.
- Не добавлять второй `AudioListener` на игрока/камеру.
- Не вызывать `PlayClipAtPoint` для частых звуков (удары, шаги, UI).
- Не писать `Debug.Log` на каждый `Play`.
- Не создавать `AudioMixer` в этом проходе, если не уверен, что сможешь назначить группы всем источникам; кодовая громкость достаточна для MVP.
- Не менять `soundList` в сцене вручную на сотни записей — используй `SoundLibrary` и билдер.
- Не трогать сторонние ассеты и их импорт без необходимости.
- Не менять урон/кулдауны/стоимость Ци ради «чтобы звучало».
- Не добавлять стихии, которых нет в `DaoType` (Sword/Fist/Body/Fire/Thunder).
- Не коммитить внешние аудиофайлы без лицензии/атрибуции.

---

## ФОРМАТ ОТЧЁТА

В конце работы пришли:

1. **Что сделано** — по слайсам, с путями новых/изменённых файлов.
2. **Карта звуков** — таблица `id → клип → канал → где играет` (можно ссылкой на `SoundLibrary`).
3. **Проверка** — что запускал (EditMode/PlayMode), какие сцены, какие кнопки/слайдеры, какие звуки слышал.
4. **Консоль** — нет ли ошибок/предупреждений; если есть, почему.
5. **Что осталось** — внешняя атмосфера, боевая музыка, `AudioMixer`, лицензии, известные ограничения.
6. **Не трогал** — подтверждение, что бой/скиллы/ввод/культивация не менялись по логике.
