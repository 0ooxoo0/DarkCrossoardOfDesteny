# Промт: полное звуковое сопровождение + RPG-настройки звука

> Замена `2026-11-27-audio-system-fix-prompt.md`. Прошлый промт строился на догадках;
> здесь всё ниже — **проверенные факты репозитория** (пути, строки, GUID, asmdef, сцены).

## РОЛЬ

Ты — senior Unity-инженер (Unity 6000.2.10f1, URP, PC, `DarkCrossroad.Runtime`).
Отвечаешь за аудио, UI и геймплейные хуки в `DarkCrossoardOfDesteny`.

## ЦЕЛЬ

1. `AutoMap.unity` — **полноценное звучание**: музыка с кроссфейдом, эмбиент, UI-звуки, клики по карте.
2. `Game.unity` — бой, движение, мир, культивация, музыка (см. карту клипов).
3. **Один** `AudioSettingsStore` + **одна** RPG-панель настроек, которая:
   - в `Game.unity` цепляется к уже нарисованной панели `Canvas → PauseMenu → Настройки звука`;
   - в сценах без UI (`AutoMap`) **строится в рантайме** и выглядит как штатное RPG-меню;
   - значения общие (`PlayerPrefs`), подхватываются при старте любой сцены.

## ПРОВЕРЕННЫЕ ФАКТЫ РЕПО (не перепроверяй, но и не противоречь)

### Сцены

| Файл | Содержимое | Что делать |
|---|---|---|
| `Assets/Scenes/AutoMap.unity` (32 КБ, текстовая) | `FlyCamera` (единственная `Camera`, `m_IsActive: 1`, tag `Untagged`), **0 `AudioListener`**, **0 `AudioSource`**, **0 `Canvas`**, **0 `EventSystem`**, экземпляр `Player.prefab` (guid `515408867bd7d844691cdde1e3d9b603`) | добавить слушатель на `FlyCamera`, музыку, эмбиент, рантайм-панель настроек |
| `Assets/Scenes/Game.unity` (9.1 МБ) | `Main Camera` с `AudioListener`, но `m_IsActive: 0` (строка 30682); активная `Camera` без слушателя; `Canvas ×3`; `EventSystem` + `InputSystemUIInputModule`; панель `Настройки звука` (`m_IsActive: 0`, строка 228423) | гард слушателя + привязка панели |
| `Assets/Scenes/Menu.unity` | **2** `AudioListener`, 2 `Camera` | гард оставит один |
| `Assets/Scenes/Dungeon 2.0.unity` | **бинарь**, текстовый греп невозможен | проверить только через MCP `manage_scene`, иначе — задокументировать |

Build Settings: `Game`, `Dungeon 2.0`, `AutoMap` (все `enabled: 1`).

### Панель «Настройки звука» в `Game.unity`

Существует. Дочерние имена (в YAML — `\uXXXX`):
`Кнопки` (строка 213827), `Окружение` (221948), `Удары` (226777), `Передвижение` (213811),
`Звук (Кулючить/выключить)` (211666), подпись `Передвижение` (231334).

**Ловушка:** имена `Кнопки` и `Окружение` встречаются в сцене **дважды** (вторая пара — 213827/221913 вне панели; плюс `Настройки` трижды).
→ Искать **только внутри поддерева** объекта `Настройки звука`, не глобальным `Find`.

### Сборки (asmdef)

| Файл | asmdef | Можно ли ссылаться на аудио-код |
|---|---|---|
| `Assets/Scripts/**` (кроме `World/`, `ThirdParty/`) | `DarkCrossroad.Runtime` | да, сюда писать |
| `Assets/Scripts/World/**` | `DarkCrossroad.World` (refs: ThirdParty, Burst, Collections, Mathematics) | **нет** — не добавляй ссылку на Runtime |
| `Assets/Scripts/Inventary/Script/Sound/SoundManager.cs` | `Assembly-CSharp` (вне asmdef) | из Runtime **не виден** |
| `Assets/Ideals/Pause_menu.cs` | `Assembly-CSharp` | не трогать |

**Следствия (важно):**
- `SoundManager` нельзя использовать из новых `Runtime`-скриптов. Фасад `SoundManager` → `AudioService` делается **в одну сторону**: `SoundManager` (Assembly-CSharp) вызывает `AudioService`, но не наоборот. `Assembly-CSharp` видит `DarkCrossroad.Runtime` автоматически — это работает.
- `CombatAudio` (`DarkCrossroad.Runtime`) в сцене ищется как `GetComponent<CombatAudio>()` из `PlayerController` (Assembly-CSharp) — уже работает.
- `WorldMapOverlay`, `WorldDebugHUD`, `FlyCameraController`, `WaterFollower` — `DarkCrossroad.World`, аудио-типов не видят. Звук на них навешивать **только снаружи** (Runtime-скрипт слушает ввод/позицию), не правя их.

### Уже существующее (не переизобретать)

- `Assets/Player.prefab`: `CombatAudio` **есть**, все 5 клипов назначены (`swingClip/hitClip/blockClip/deathClip/castClip`, `volume: 0.7`, `impactCooldown: 0.04`), `audioSource: {fileID: 0}` (создаётся в `Awake`). `AudioListener` и `AudioSource` на префабе **нет** — и не надо.
- `Player.prefab` инстанцируется и в `Game.unity` (212 ссылок), и в `AutoMap.unity` (1 инстанс) → `CombatAudio` в AutoMap уже есть и будет слышен после появления слушателя.
- `CombatEvents.Impact` (`Assets/Scripts/Combat/CombatImpact.cs`): поля `Point`, `Damage`, `Attacker`, `Victim`, `Kind` (`Hit/Blocked/Killed`), `IsCritical`.
- `AbilitySystem`: `OnAbilityActivated(int, AbilityData)`, `OnAbilityActivationBlocked(int, AbilityData, string)`.
- `CultivationCastController`: `OnSlotChanged`, `OnCast(int, TechniqueData)`, `OnMessage(string)` (тексты: `Перезарядка`, `Не хватает Ци`, `Недоступно`, `Слот`).
- `HarvestableObject`: `GetResourceType()`, `ResourceType` (`Drop/DropManager.cs`); `PlayerController`: `TryJump()`, `TryDodge()`, приватные `isLanding`, `UpdateJump()`.
- `GameMenuController`: `Instance`, `RegisterPanel`, `OpenPanel`, `NotifyClosed`, `CloseTopPanel` (через `SendMessage("Close")`), `IsAnyPanelOpen`.
- `ControlsSettingsBootstrap` (`Assets/Scripts/Input/`) — готовый образец «найти панель по имени в корнях сцены, выключить, добавить компонент».
- `AudioMixer` в проекте **нет ни одного** (`*.mixer` = 0). Кодовой громкости достаточно.
- Музыка JRPG: `Assets/Sound/Free JRPG Music Pack/Loops/ogg/*.ogg` — 10 треков по 4.4–5.6 МБ (нужен `Streaming`).
- `activeInputHandler: 2` (Both) → можно использовать и legacy `Input.*`, и Input System.

### Кодировки (сломает правку, если не знать)

Файлы **не в UTF-8** (CP1251, CRLF): `Assets/Scripts/Inventary/Script/Sound/SoundManager.cs`,
`Assets/Scripts/Drop/DropManager.cs`, `Assets/Scripts/Managers/SettingsManager.cs` и часть `Assets/Scripts/World/**`.
`read`-инструмент на них падает с `invalid UTF-8`.

**Правило:** такие файлы читать и писать через PowerShell с явной кодировкой:
```powershell
$enc = [System.Text.Encoding]::GetEncoding(1251)
[System.IO.File]::ReadAllText($p, $enc)
[System.IO.File]::WriteAllText($p, $text, $enc)
```
Не перезаписывай их «как UTF-8» — получишь кракозябры в `Debug.Log` и комментариях.

### Железо/процесс

- `Temp/UnityLockfile` присутствует, процесса Unity нет (только Unity Hub) → **редактор не запущен**.
- Файловая политика сессии: `danger-full-access`, апрувы отключены → писать можно без подтверждений.

---

## ПОРЯДОК РАБОТЫ

0. **Сначала Unity, потом код.** Открой проект через MCP: `refresh_unity` → дождись компиляции → `read_console`.
   Если MCP недоступен — сообщи это **одной строкой в начале отчёта** и работай «вслепую», но тогда
   пункт «Проверка» заполняй честно: `не проверено, редактор не запущен`.
1. Слайсы ниже — строго по номерам. Каждый слайс заканчивается компиляцией (`refresh_unity` + `read_console`, 0 ошибок).
2. Не переходи к следующему слайсу с красной консолью.

---

## СЛАЙС 0 — слушатель и бутстрап (P0)

### 0.1 `Assets/Scripts/Audio/AudioListenerGuard.cs`

Статический класс:
- `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]` + `SceneManager.sceneLoaded`;
- `FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None)`;
- приоритет выбора: слушатель на `Camera.allCameras` с `isActiveAndEnabled` → слушатель на активном GameObject → создать на первой активной камере;
- остальным `listener.enabled = false` (не удалять объекты);
- нет активной камеры → один `Debug.LogWarning` и выход;
- `AudioListener.pause = false` всегда;
- `AudioListener.volume = AudioSettingsStore.Muted ? 0f : AudioSettingsStore.Get(AudioChannel.Master)`;
- идемпотентность: повторный вызов в той же сцене не плодит компоненты.

Ожидаемый результат в `AutoMap`: слушатель появляется на `FlyCamera`. В `Game.unity`: на активной URP-камере, старый на `Main Camera` (inactive) — выключить. В `Menu.unity`: из двух остаётся один.

### 0.2 `Assets/Scripts/Audio/AudioBootstrap.cs`

```csharp
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
private static void Bootstrap()
{
    AudioSettingsStore.Load();
    AudioService.EnsureExists();
    MusicDirector.EnsureExists();
}
```
`AudioService` и `MusicDirector` — `DontDestroyOnLoad`, guard от дублей по `Instance`.

### 0.3 Конфликт курсора в AutoMap (одна правка, обязательна)

`Assets/Scripts/World/Debug/FlyCameraController.cs` перезахватывает курсор на любой клик
(`if (!_cursorLocked && Input.GetMouseButtonDown(0)) LockCursor(true);`, строка 46).
Из-за этого перетаскивание слайдера в рантайм-панели сломается.

Правка (минимальная, без новых зависимостей):
```csharp
if (!_cursorLocked && Input.GetMouseButtonDown(0) &&
    (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
    LockCursor(true);
```
`EventSystem` — из `UnityEngine.EventSystems` (входит в `UnityEngine.UI`, World её видит через auto-reference? — **проверь компиляцию**; если нет, используй `UnityEngine.InputSystem.UI`-независимую проверку через `Cursor.lockState`).

Гейт по клавише: F10 (см. 2.9) — Esc в AutoMap уже занят `FlyCameraController` (свобода курсора) и `GameMenuController`.

---

## СЛАЙС 1 — сервис, настройки, библиотека (P0)

### 1.1 `AudioChannel`
```csharp
public enum AudioChannel { Master, Music, Ui, Ambience, Combat, Footsteps }
```

### 1.2 `Assets/Scripts/Audio/AudioSettingsStore.cs`

```csharp
public static class AudioSettingsStore
{
    public const string KeyMaster = "audio.master";
    public const string KeyMusic = "audio.music";
    public const string KeyUi = "audio.ui";
    public const string KeyAmbience = "audio.ambience";
    public const string KeyCombat = "audio.combat";
    public const string KeyFootsteps = "audio.footsteps";
    public const string KeyMuted = "audio.muted";

    public static float Get(AudioChannel channel);
    public static void Set(AudioChannel channel, float value);   // clamp 0..1, SetFloat, Changed
    public static bool Muted { get; set; }
    public static event Action Changed;
    public static void Load();               // один раз, до AudioService
    public static void Save();               // PlayerPrefs.Save()
    public static void ResetToDefaults();
}
```

Дефолты: Master 0.8, Music 0.6, UI 0.8, Ambience 0.5, Combat 0.8, Footsteps 0.7, Muted `false`.

Правила:
- `Set` **не** вызывает `PlayerPrefs.Save()` (только `SetFloat` + `Changed`);
- `Save()` — из панели на `OnDisable`/`OnApplicationPause`/`OnApplicationQuit`;
- `Load()` идемпотентен, отсутствующий ключ → дефолт;
- `ResetToDefaults()` → дефолты, `Muted=false`, `Changed`, `Save`.

### 1.3 `SoundDefinition` + `SoundLibrary`

```csharp
[Serializable]
public class SoundDefinition
{
    public string id;
    public AudioClip[] clips;
    public AudioChannel channel;
    [Range(0f,1f)] public float volume = 1f;
    public Vector2 pitchRange = new Vector2(0.97f, 1.03f);
    public float cooldown = 0.02f;
    public bool loop;
    public bool spatial;
    public float minDistance = 1f;
    public float maxDistance = 25f;
}
```
`SoundLibrary : ScriptableObject` — `List<SoundDefinition> sounds`, ленивый `Dictionary<string, SoundDefinition>`, `Get/TryGet/Exists`.

Ассет: `Assets/Resources/Audio/SoundLibrary.asset`, загрузка `Resources.Load<SoundLibrary>("Audio/SoundLibrary")`.
Нет ассета → **один** warning при старте + работа с fallback-клипами (`CombatAudio`, `EnemyAttackTelegraph`).

### 1.4 `Assets/Scripts/Audio/AudioService.cs`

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
    public void PlayLoop(string id, float fadeIn = 0.8f, float volumeScale = 1f);  // ambience/meditation
    public void StopLoop(string id, float fadeOut = 0.8f);
    public void StopAll();
}
```

- пул: 12 источников 2D + 8 источников 3D, `playOnAwake=false`, `loop=false`;
- 3D: `spatialBlend=1`, `rolloffMode=Logarithmic`, `minDistance/maxDistance` из определения;
- 2D: `spatialBlend=0`;
- `Play`: выбрать определение → случайный клип → кулдаун по `id` на `Time.unscaledTime` → свободный источник (иначе самый тихий) → `volume = channelVolume * definition.volume * volumeScale`, `pitch = Random.Range(pitchRange) * pitch` → `PlayOneShot`;
- `PlayLoop/StopLoop`: отдельные постоянные источники (амбиент/медитация), фейд на `Time.unscaledDeltaTime`;
- `AudioListener.volume` — только здесь, подписка на `AudioSettingsStore.Changed`;
- `StopAll` — при смене сцены и `OnApplicationQuit`;
- ошибка «id не найден» — **один раз на id**, остальное при `verbose`.

### 1.5 `SoundManager` — фасад (кодировка CP1251!)

`Assets/Scripts/Inventary/Script/Sound/SoundManager.cs`:
- сохранить `Instance`, `DontDestroyOnLoad`, `Awake`, поле `soundList` (пустое в сцене — не удалять);
- `PlaySound(name)` → `AudioService.EnsureExists().Play(name)`;
- `PlaySound(name, volume)` → `...Play(name, volume)`;
- `SoundExists(name)` → `...Exists(name)`;
- `StopSound()` → `...StopAll()`;
- `AddSound`/`RemoveSound` — `[Obsolete]`, тело пустое (или прежнее), не используются;
- убрать `Debug.Log` на каждый звук.

### 1.6 `Assets/Editor/SoundLibraryBuilder.cs`

`[MenuItem("Tools/Audio/Build Sound Library")]`:
- создаёт/перезаписывает `Assets/Resources/Audio/SoundLibrary.asset`;
- для пути-папки — все `.wav/.mp3/.ogg` рекурсивно, сортировка по имени;
- для one-shot записей **исключать** файлы со словом `Loop` в имени; для `*.loop` указывать файл явно;
- отсутствующий клип → `Debug.LogWarning(id + path)`, не падать;
- **дополнительно (обязательно):** для каждого клипа выставить `AudioImporter`:
  музыку (`.ogg` из `Free JRPG Music Pack`) → `Load Type = Streaming`, `Vorbis`, `quality 0.7`, `preloadAudioData = false`, `forceToMono = false`;
  короткие SFX → `DecompressOnLoad`, `ADPCM`, `forceToMono = true`;
  длинные лупы магии/эмбиента → `CompressedInMemory`;
  **сохранить `AudioImporter` только для собственных папок** (`Assets/Sound/**`, `Assets/Scripts/Inventary/Sound/**`, `Assets/Ideals/Sounds/**`), не для сторонних паков;
- в конце `AssetDatabase.SaveAssets()` + `Refresh()`.

---

## СЛАЙС 2 — RPG-настройки звука (P0)

Требование: **одна и та же панель** в `Game.unity` (существующая) и в сценах без UI (`AutoMap` — строится в рантайме).
Выглядеть как в RPG: заголовок, 6 подписанных строк, проценты, тумблер, кнопки «Проверить», «Сброс».

### 2.1 `Assets/Scripts/Audio/AudioSettingsPanel.cs`

`[DisallowMultipleComponent]`:
- `OnEnable`: `GameMenuController.Instance?.OpenPanel(gameObject)`; `BuildIfNeeded()`; `RefreshFromSettings()`; `Cursor.lockState = CursorLockMode.None`;
- `OnDisable`: `GameMenuController.Instance?.NotifyClosed(gameObject)`; `AudioSettingsStore.Save()`; если закрыли вместе с родителем (`activeSelf && !activeInHierarchy`) → `gameObject.SetActive(false)`;
- `public void Close() => gameObject.SetActive(false);` (нужен для `CloseTopPanel` → `SendMessage("Close")`);
- `OnApplicationPause`/`OnApplicationQuit` → `Save()`;
- `Update`: при `IsOpen` держать `Cursor.lockState = None`.

### 2.2 Привязка к существующей панели `Game.unity`

Панель: `Canvas → PauseMenu → Настройки звука` (`m_IsActive: 0`).

Поиск **только внутри поддерева панели** (иначе поймаешь чужие `Кнопки`/`Окружение`):

| Объект | Компонент | Канал |
|---|---|---|
| `Кнопки` → `Slider` | `Slider` | `AudioChannel.Ui` |
| `Окружение` → `Slider` | `Slider` | `AudioChannel.Ambience` |
| `Удары` → `Slider` | `Slider` | `AudioChannel.Combat` |
| `Передвижение` → `Slider` | `Slider` | `AudioChannel.Footsteps` |
| `Звук (Кулючить/выключить)` → `Toggle` | `Toggle` | mute |
| `Музыка` → `Slider` | `Slider` | `AudioChannel.Music` (**создать**) |
| `Общая громкость` → `Slider` | `Slider` | `AudioChannel.Master` (создать, рекомендовано) |

Нет элемента → `Debug.LogWarning` с именем и списком детей, не падать.

### 2.3 Новые строки слайдеров (клон `Передвижение`)

- имя `Музыка`, `anchoredPosition = (0, -97)`, `sizeDelta = (300, 40)`;
- имя `Общая громкость`, `anchoredPosition = (0, -147)`, `sizeDelta = (300, 40)`;
- подпись внутри — по имени строки; `Slider.minValue = 0`, `maxValue = 1`;
- шаг строк 50 px: `103, 53, 3, -47, -97, -147`.

### 2.4 Подключение слайдеров

```csharp
slider.minValue = 0f;
slider.maxValue = 1f;
slider.SetValueWithoutNotify(AudioSettingsStore.Get(channel));
slider.onValueChanged.RemoveAllListeners();
slider.onValueChanged.AddListener(v =>
{
    AudioSettingsStore.Set(channel, v);
    UpdateValueLabel(slider, channel);   // "Кнопки: 80%"
});
```
- `Save()` не вызывать на каждый пиксель;
- `UpdateValueLabel`: дочерний `Text (TMP)` (или legacy `Text`), формат `"<Имя>: <0..100>%"`; нет подходящего — добавить `TMP_Text` справа.

### 2.5 Тумблер

```csharp
toggle.SetIsOnWithoutNotify(!AudioSettingsStore.Muted);
toggle.onValueChanged.RemoveAllListeners();
toggle.onValueChanged.AddListener(on => AudioSettingsStore.Muted = !on);
```
`isOn = true` — звук включён. `AudioListener.pause` **не использовать**.

### 2.6 Кнопка «Назад»

`Назад (1)` → `AudioSettingsPanel.Close()` (добавить `Button.onClick` в рантайме, если старый persistent-вызов битый).
Esc закрывает панель через `GameMenuController.CloseTopPanel()` → `SendMessage("Close")`, поэтому `Close()` обязателен.

### 2.7 `Assets/Scripts/Audio/AudioSettingsBootstrap.cs`

- `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` + `SceneManager.sceneLoaded`;
- найти `Настройки звука` по корням сцены (включая inactive) — как `ControlsSettingsBootstrap`;
- если нашли: уже есть `AudioSettingsPanel` → не добавлять; панель активна → выключить; иначе `AddComponent<AudioSettingsPanel>()`;
- **если панели нет (AutoMap/Menu)** → `AudioSettingsPanelFactory.CreateRuntime()` (2.8) и дальше по обычному пути.

### 2.8 `Assets/Scripts/Audio/AudioSettingsPanelFactory.cs` — RPG-меню в рантайме

Строит UI кодом, без префабов и без внешних ассетов:

- `Canvas` (`ScreenSpaceOverlay`, `CanvasScaler` `ScaleWithScreenSize`, reference `1920×1080`, `matchWidthOrHeight = 0.5`), `GraphicRaycaster`;
- `EventSystem` + `InputSystemUIInputModule` (если `EventSystem.current == null`) — проект на `activeInputHandler: 2`, но UI уже использует Input System;
- затемнение на весь экран (`Image` `#000` alpha `0.72`, raycast target) — блокирует клики по миру;
- панель по центру: `560×620`, тёмно-коричневый `#1B1410` с золотой рамкой `#C8A45C` 2 px (RPG-вид);
- заголовок `НАСТРОЙКИ ЗВУКА` (золото, 28 px, по центру);
- 6 строк `[подпись | Slider | процент]`: `Общая громкость`, `Музыка`, `Кнопки`, `Окружение`, `Удары`, `Передвижение`;
- тумблер `Звук вкл` (Toggle с чек-маркой-квадратом);
- кнопки: `Проверить` (играет `ui.confirm` на текущей громкости UI), `Сброс` (`ResetToDefaults()` + `RefreshFromSettings()`), `Закрыть` (`Close()`);
- шрифт: `Font LegacyRuntime.ttf` через `Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")`; если пусто — `Font.CreateDynamicFontFromOSFont("Segoe UI", 18)`; TMP не использовать, чтобы не зависеть от `TMP Essentials`;
- все тексты — русские, формат процентов `80%`;
- компонент `AudioSettingsPanel` **не** вешать на этот объект: фабрика возвращает готовый `GameObject`, бутстрап добавляет компонент сам (одна точка логики);
- клавиша `F10` — открыть/закрыть (через `Keyboard.current` или `Input.GetKeyDown`, как удобнее; в `AutoMap` Esc занят);
- при открытии `Cursor.lockState = None`, `Cursor.visible = true`; при закрытии — вернуть как было (в `AutoMap` курсор оставить свободным, `FlyCameraController` сам перехватит по клику мимо UI).

### 2.9 Синхронизация «подхватятся настройки»

- панель `Game.unity` и рантайм-панель читают **один** `AudioSettingsStore` → значения совпадают;
- `AudioService`/`MusicDirector` подписаны на `Changed` → громкость меняется мгновенно во всех каналах;
- при смене сцены `AudioBootstrap.Load()` уже отработал (`BeforeSceneLoad`), панель на `OnEnable` делает `RefreshFromSettings()`;
- после `ResetToDefaults()` — `Save()` и обновление слайдеров без рекурсии (`SetValueWithoutNotify`).

---

## СЛАЙС 3 — AutoMap: полное звучание (P0)

`AutoMap` — сцена проверки мира: нет Canvas, нет слушателя, камера летает. Нужно, чтобы она **звучала как играбельная локация**.

### 3.1 `Assets/Scripts/Audio/SceneAudioDirector.cs`

`[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` + `sceneLoaded`, `DontDestroyOnLoad` не нужен (живёт в сцене):
- по имени сцены выбрать профиль:

| Сцена | Музыка | Эмбиент |
|---|---|---|
| `AutoMap` | `MusicContext.Exploration` | `amb.wind` (процедурный, 3.2) |
| `Game` | `MusicContext.Exploration` | `amb.wind` тихо (0.25) |
| `Dungeon 2.0` | `MusicContext.Dungeon` | `amb.dungeon.drone` (процедурный, 3.2) |
| `Menu` | `MusicContext.Menu` | нет |
| прочие (в т.ч. демо-сцены) | нет | нет |

- на `sceneUnloaded` предыдущей сцены: `AudioService.StopAll()`, `MusicDirector.Stop(fade)`.

### 3.2 Процедурный эмбиент — `Assets/Scripts/Audio/ProceduralAmbience.cs`

Внешних CC0-файлов в проекте **нет** (проверено: только InfinityPBR, JRPG, Brackeys). Не качать — сгенерировать:

- `AudioClip.Create("amb.wind", sampleRate * duration, 1, sampleRate, false)`, `duration = 8f`, `sampleRate = 44100`;
- ветер: сумма 3 синусов LFO (0.07/0.11/0.19 Гц) + отфильтрованный белый шум (one-pole low-pass, `α ≈ 0.02`), нормализация до `-18 dBFS`, кроссфейд последних 0.25 с с началом (бесшовный луп);
- `amb.dungeon.drone`: два расстроенных синуса 55/55.7 Гц + низкий шум, тот же луп;
- кэш статический: генерировать один раз за сессию, не в `Update`;
- громкость через `AudioChannel.Ambience`.

`amb.fire` / `amb.water` — из существующих клипов, без процедурки:
`Magic (Mono)/Fire/Loop/Fire_Loop_Medium_M.wav`, `Magic (Mono)/Water/Warmup Long/Water_Warmup_Long_1_M.wav` (луп не идеален — использовать с `volume 0.3` только у воды, по желанию).

### 3.3 Звуки UI и карты в AutoMap

- `M` (`WorldMapOverlay._fullMapKey`, `DarkCrossroad.World`) — переключение карты. `World` не видит аудио → ловить `M` в `SceneAudioDirector` (Runtime) и играть `ui.open` на открытие, `ui.close` на закрытие (трекер `bool mapOpen`);
- `F10` — открытие/закрытие панели настроек → `ui.open`/`ui.close`;
- клик/наведение на элементах рантайм-панели — через `UiSoundEmitter` (слайс 4).

### 3.4 Звуки мира в AutoMap

- `CombatAudio` уже на `Player.prefab` в сцене → замах/попадание/блок/смерть/каст слышны сразу после 0.1;
- шаги — **нет** (камера летает, `PlayerController` не двигается). Не имитировать;
- `amb.fire`/`amb.water` — опционально, если найдутся костры/вода в сцене; для MVP достаточно ветра.

### 3.5 Музыка в AutoMap

`MusicDirector.PlayContext(MusicContext.Exploration)`: плейлист `3. Whispers Beyond (Loop).ogg`, `7. Eternal Mists`, `10. Moonlit Journey`, `8. Azure Memories`; кроссфейд 1.5 с по завершении трека, без повтора подряд.

---

## СЛАЙС 4 — UI-звуки (P1)

### 4.1 `Assets/Scripts/Audio/UiSoundEmitter.cs`

- `[DisallowMultipleComponent]`, `IPointerEnterHandler`, `IPointerClickHandler`;
- `OnPointerEnter`: `Selectable.interactable` → `Play("ui.hover", 0.6f)`, кулдаун 0.05 с;
- `OnPointerClick`: `Selectable.interactable` → `Play("ui.click")`;
- на объекте/родителе `UiSoundSuppressor` → молчать.

### 4.2 `Assets/Scripts/Audio/UiSoundBinder.cs`

- `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]` + `sceneLoaded`;
- все `Button` (включая inactive) без `UiSoundEmitter` и без suppressor — добавить;
- раз в 2 с (unscaled) досканировать новые кнопки (панели культивации строятся в рантайме); не каждый кадр.

### 4.3 `Assets/Scripts/Audio/UiSoundSuppressor.cs` — маркер, пустой `MonoBehaviour`.

### 4.4 Панели: `ui.open` в начале `Open`, `ui.close` в `Close`

`InventoryPanelUI`, `CultivationUI`, `SkillListUI`, `TechniqueListUI`, `AlchemyPanelUI`, `BreakthroughUI`, `DaoTreeUI`, `MeditationScreenUI`.
Двойной клик (кнопка + панель) допустим; если шумно — `UiSoundSuppressor` на кнопку.

### 4.5 Слайдеры/тумблеры

`UiSelectableSound` на `Slider` (`ui.slider`, кулдаун 0.08) и `Toggle` (`ui.toggle`) — по остатку времени.

---

## СЛАЙС 5 — бой, движение, мир (P1)

### 5.1 `Assets/Scripts/Combat/CombatAudio.cs`

- сохранить сериализованные `AudioClip` как fallback;
- добавить `string`-поля: `swingId = "combat.swing.light"`, `hitId = "combat.hit.flesh"`, `blockId = "combat.block"`, `deathId = "combat.death.humanoid"`, `castId = "combat.cast.generic"`;
- `PlaySwing()` → `AudioService.Play(swingId, volume, RandomPitch(0.95,1.05))`; нет id → fallback `PlayClip(swingClip, Combat, volume)`;
- `PlayCast()` — аналогично;
- `HandleImpact`:
  - `Blocked` → `combat.block` (2D);
  - `Killed`:
    - `Victim.GetComponent<PlayerHealth>()` → `combat.death.player` + `MusicDirector.Instance?.PlayStinger("music.death")`;
    - `HarvestableObject` `Tree → world.tree.fall`, `Stone → world.stone.break`, `Crate → world.crate.break`;
    - `EnemyHealth`/`AnimalAI` → `combat.death.humanoid`/`combat.death.animal`;
  - `Hit`: `PlayerHealth → combat.hurt.player` + тихий `combat.hit.flesh`; `Tree/Crate → combat.hit.wood`; `Stone → combat.hit.stone`; `EnemyHealth/AnimalAI → combat.hit.flesh`;
  - мир → `PlayAt(id, impact.Point)`, игрок → `Play(id)`;
- кулдаун `0.04` сохранить; `combat.hurt.player` — отдельный кулдаун `0.15`;
- `HandleImpact` уже вызывается из `CombatEvents.Impact` — не дублировать подписку.

### 5.2 `Assets/Scripts/Audio/PlayerAudioFeedback.cs` (на игрока)

- `PlayerHealth.OnDamaged` → `combat.hurt.player` (кулдаун 0.15);
- `OnDied` → `combat.death.player` + stinger (только если `CombatAudio` не сыграл в этом же кадре — сверять `Time.frameCount`);
- `OnRespawned` → `ui.respawn` (fallback `ui.countdown`).

### 5.3 `Assets/Scripts/Audio/PlayerFootsteps.cs`

- `[RequireComponent(typeof(PlayerController))]`, `CharacterController.isGrounded` + `velocity.magnitude`;
- интервал: `0.45 с` при скорости < 0.6, `0.32 с` при беге; стоя — тишина;
- поверхность: raycast вниз (`transform.position + Vector3.up * 0.2f`, длина `0.6`): материал/тег с `sand` → `footstep.sand`, иначе `footstep.stone`, ничего → `footstep.generic`;
- `PlayerController.TryJump()` → `movement.jump`;
- `isLanding` `false → true` (в `UpdateJump`) → `movement.land`;
- `TryDodge()` → `movement.dodge`;
- громкость шагов `0.5–0.7`.

### 5.4 `Assets/Scripts/CombatSystem/EnemyAttackTelegraph.cs`

`AudioSource.PlayClipAtPoint(warningClip, ...)` → `AudioService.PlayAt("combat.telegraph", transform.position + Vector3.up, volume)`; нет id → `AudioService.PlayClip(warningClip, Combat, volume, 1f, pos)`.

### 5.5 `AbilitySystem`

- успешный каст (`OnAbilityActivated` или текущая точка `PlayCast`): `ability.requiredDao` `Fire → combat.cast.fire`, `Thunder → combat.cast.thunder`, иначе `combat.cast.generic`;
- `OnAbilityActivationBlocked` → `combat.spell.fail`, кулдаун 0.25 (причина — только в `verbose`);
- `MagicProjectile`/`MagicZone` (если урон не через `CombatEvents.Impact`): `impactSoundId` (`combat.impact.fire/thunder/generic`) через `PlayAt` в точке попадания.

### 5.6 `CultivationCastController`

- `OnCast` → `cultivation.cast.fire/thunder/generic` по `technique.DaoType`;
- `OnMessage` начинается с `Перезарядка`/`Не хватает Ци`/`Недоступно`/`Слот` → `combat.spell.fail`, кулдаун 0.25.

### 5.7 Мир и инвентарь

- `Assets/Scripts/Audio/HarvestableAudio.cs`: только **смерть** (`world.tree.fall`/`world.stone.break`/`world.crate.break`/`combat.death.animal`), `PlayAt`; удар оставляет `CombatAudio` (не дублировать);
- `Assets/Scripts/Audio/InventoryAudio.cs`: `OnItemAdded → ui.item.add` (кулдаун 0.1; для контейнера — `world.loot.pickup`), `OnItemEquipped/Unequipped → ui.equip`, `LootPickupController.OnStatus` только ошибки (`нет места`/`недостаточно`/`нельзя`) → `ui.denied`, `WorldLootContainer.OnEmptied → world.chest.empty`.

### 5.8 Культивация — `Assets/Scripts/Audio/CultivationAudio.cs`

`BreakthroughSequence.OnBreakthroughStarted/OnBreakthroughResult`, `CultivationSystem.OnBreakthroughSucceeded`, `DaoSystem.OnDaoUnlocked/OnTechniqueLearned`, `MeditationController.OnMeditationStarted/Stopped/Interrupted` (луп через `PlayLoop/StopLoop`), `AlchemyService` (`public event Action<AlchemyResult> OnCrafted` — добавить, либо подписка в `AlchemyPanelUI`).

---

## СЛАЙС 6 — музыка и атмосфера (P1)

### 6.1 `Assets/Scripts/Audio/MusicDirector.cs`

- `DontDestroyOnLoad`, guard от дублей;
- два `AudioSource` (`loop = true`, `playOnAwake = false`, `spatialBlend = 0`) + отдельный stinger-источник;
- `MusicContext { Menu, Exploration, Dungeon, Combat }`;
- `PlayContext(MusicContext, float fade = 1.5f)`, `PlayStinger(string id, float duckSeconds = 2f)`, `SetDucked(bool)`, `Stop(float fade)`;
- смена трека — по завершении текущего (проверка `isPlaying == false` в `Update`), не повторять подряд;
- `volume = AudioSettingsStore.Get(Music) * duckMultiplier` на `Time.unscaledDeltaTime`;
- подписка на `Changed`; `Master/Muted` — только через `AudioListener.volume` в `AudioService`, не дублировать;
- пауза (`GameMenuController`/`UiManager`) → `SetDucked(true/false)`, музыка не останавливается;
- опционально бой: `CombatEvents.Impact` от игрока → `combatUntil = Time.unscaledTime + 8f`, переключение `Exploration ↔ Combat`.

### 6.2 `AudioService.PlayAmbience/StopAmbience`

Один loop-источник; `SetAmbienceVolume`. `AmbienceZone` (триггер-коллайдер) — опционально.

---

## КАРТА КЛИПОВ (все пути проверены в репозитории)

Пути от `Assets/`. Для папок — все файлы как варианты.
Сокращения: `IPBR` = `Sound/InfinityPBR/Sound Library`, `BRK` = `Ideals/Menu/MenuSaves/Brackeys/2D Mega Pack/Sounds`, `FAN` = `Unity Technologies/Fantacode Studios/Melee Combat System/Sfx`.

### UI

| id | Путь |
|---|---|
| `ui.hover` | `BRK/ButtonHover.wav` |
| `ui.click` | `BRK/ButtonPress.wav` |
| `ui.back` / `ui.cancel` | `BRK/Click.wav` (pitch 0.8) |
| `ui.open` | `Scripts/Inventary/Sound/OpenWindow.mp3` |
| `ui.close` | то же, pitch 0.9 |
| `ui.confirm` / `ui.reward` | `BRK/Bonus.wav` |
| `ui.error` | `IPBR/Magic (Stereo)/Generic/Spell Fail` |
| `ui.tab` | `Ideals/Sounds/Buttons/CURSOL_SELECT.wav.mp3` |
| `ui.slider` | `Ideals/Sounds/Buttons/c3490_move6.wav.mp3` |
| `ui.toggle` | `BRK/ButtonPress.wav` |
| `ui.countdown` | `BRK/RespawnCountdown.wav` |
| `ui.item.add` | `BRK/Bonus.wav` (pitch 1.1, vol 0.6) |
| `ui.equip` | `BRK/ButtonPress.wav` (pitch 0.9) |
| `ui.denied` | `BRK/Click.wav` (pitch 0.7) |
| `ui.respawn` | `BRK/RespawnCountdown.wav` |

### Бой

| id | Путь |
|---|---|
| `combat.swing.light` | `FAN/sword swoosh.wav` |
| `combat.swing.heavy` | то же, pitch 0.85 |
| `combat.hit.flesh` | `FAN/sword-hit-flesh.wav` |
| `combat.hit.wood` | `IPBR/Battle 1/Sword/Sword_On_Wood` (файлы с `Impact`) |
| `combat.hit.stone` | `IPBR/Battle 1/Sword/Sword_On_Metal` (с `Impact`) |
| `combat.block` | `FAN/hit blocked.wav` |
| `combat.clash` | `FAN/sword clash.wav` |
| `combat.death.humanoid` | `FAN/scream.wav` |
| `combat.death.animal` | `BRK/GruntVoice01.wav` |
| `combat.death.player` | `BRK/DeathVoice.wav` |
| `combat.hurt.player` | `Ideals/Sounds/Girl/TakeDamage/voice-fx-damage-m-1.wav.mp3` |
| `combat.telegraph` | `FAN/hand swoosh delayed.wav` |
| `combat.cast.fire` | `IPBR/Magic (Stereo)/Fire/Warmup Short` |
| `combat.cast.thunder` | `IPBR/Magic (Stereo)/Electric/Warmup Short` |
| `combat.cast.generic` | `IPBR/Magic (Stereo)/Generic/Buff` |
| `combat.impact.fire` | `IPBR/Magic (Stereo)/Fire/Hit` |
| `combat.impact.thunder` | `IPBR/Magic (Stereo)/Electric/Hit` |
| `combat.impact.generic` | `IPBR/Magic (Stereo)/Generic/Whoosh` |
| `combat.explosion.fire` | `IPBR/Magic (Stereo)/Fire/Explosion` |
| `combat.explosion.thunder` | `IPBR/Magic (Stereo)/Electric/Explosion` |
| `combat.spell.fail` | `IPBR/Magic (Stereo)/Generic/Spell Fail` |
| `combat.spell.fizzle` | `IPBR/Magic (Stereo)/Generic/Spell Fizzle` |
| `combat.arrow.shot` | `IPBR/Battle 1/Bow & Arrow/Arrow Shot` |
| `combat.arrow.hit` | `IPBR/Battle 1/Bow & Arrow/Arrow_On_Flesh` |
| `combat.miss` | `IPBR/Battle 1/Miss` |

### Движение

| id | Путь |
|---|---|
| `movement.jump` | `FAN/hand swoosh.wav` (pitch 1.15) |
| `movement.land` | `FAN/Slam.wav` (pitch 1.2, vol 0.5) |
| `movement.dodge` | `FAN/sword swoosh.wav` (pitch 1.25, vol 0.6) |
| `footstep.sand` | `IPBR/Battle 1/Fist/Fist On Flesh` (pitch 1.4, vol 0.5) — мягкий глухой шаг |
| `footstep.stone` | `IPBR/Battle 1/Club/Club On Wood` (pitch 1.5, vol 0.45) |
| `footstep.generic` | `IPBR/Battle/Fist/Fist On Flesh` (pitch 1.2, vol 0.4) |

### Мир

| id | Путь |
|---|---|
| `world.harvest.wood` | `IPBR/Battle 1/Sword/Sword_On_Wood` |
| `world.harvest.stone` | `IPBR/Battle 1/Sword/Sword_On_Metal` |
| `world.harvest.flesh` | `IPBR/Battle 1/Sword/Sword_On_Flesh` |
| `world.tree.fall` | `BRK/Explosion.wav` (pitch 0.7) |
| `world.stone.break` | `IPBR/Battle 1/Breaks/Metal Armour` |
| `world.crate.break` | `IPBR/Battle 1/Breaks/Wood Weapon` |
| `world.loot.pickup` | `BRK/Bonus.wav` |
| `world.chest.empty` / `world.chest.open` | `Scripts/Inventary/Sound/OpenWindow.mp3` (pitch 0.8) |
| `world.fire.loop` | `IPBR/Magic (Mono)/Fire/Loop/Fire_Loop_Medium_M.wav` |
| `world.water.splash` | `IPBR/Magic (Mono)/Water/Explosion` |
| `amb.fire` | `IPBR/Magic (Mono)/Fire/Loop/Fire_Loop_Medium_M.wav` |
| `amb.water` | `IPBR/Magic (Mono)/Water/Warmup Long/Water_Warmup_Long_1_M.wav` (vol 0.3) |
| `amb.wind` | **процедурный** (слайс 3.2) |
| `amb.dungeon.drone` | **процедурный** (слайс 3.2) |

### Культивация

| id | Путь |
|---|---|
| `cultivation.cast.fire/thunder/generic` | = `combat.cast.*` |
| `cultivation.qi.gain` | `Ideals/Sounds/Girl/spark.WAV.mp3` |
| `cultivation.qi.empty` | `combat.spell.fizzle` |
| `cultivation.meditate.start` / `.loop` | `IPBR/Magic (Stereo)/Generic/Humming & Pulsing/Generic_Pulsing_1_S.wav` |
| `cultivation.breakthrough.start` | `IPBR/Magic (Stereo)/HolyLight/Warmup Long/HolyLight_Warmup_Long_1_S.wav` |
| `cultivation.breakthrough.success` | `IPBR/Magic (Stereo)/HolyLight/Explosion/HolyLight_Explosion_1_S.wav` |
| `cultivation.breakthrough.fail` | `IPBR/Magic (Stereo)/EvilDark/Hit` |
| `cultivation.realm.up` | `cultivation.breakthrough.success` + `music.breakthrough` |
| `cultivation.alchemy.start` | `IPBR/Magic (Mono)/Fire/Loop/Fire_Loop_Small_M.wav` |
| `cultivation.alchemy.success` | `IPBR/_Combined Clips (Magic)/Buffs/BuffCombo_0.wav` |
| `cultivation.alchemy.fail` | `combat.spell.fizzle` |
| `cultivation.dao.unlock` | `IPBR/Magic (Stereo)/HolyLight/Warmup Short/HolyLight_Warmup_Short_1_S.wav` |
| `cultivation.technique.learn` | `ui.reward` |

### Музыка (`Sound/Free JRPG Music Pack/Loops/ogg/`)

| Контекст | Треки |
|---|---|
| Menu | `Tracks/1. Immortal Dream.ogg` |
| Exploration | `3. Whispers Beyond (Loop).ogg`, `7. Eternal Mists (Loop)`, `10. Moonlit Journey (Loop)`, `8. Azure Memories (Loop)` |
| Dungeon | `4. Echoed Blades (Loop)`, `12. Harmony Blades (Loop)`, `9. Frostfire Tales (Loop)` |
| Combat (опц.) | `12. Harmony Blades (Loop)` |

Стингеры: `music.breakthrough` = `Tracks/6. Divine Echo.ogg`, `music.death` = `BRK/GameOver.wav`, `music.victory` = `Tracks/11. Celestial Path.ogg`.

---

## КРИТЕРИИ ПРИЁМКИ

### AutoMap (главное)

1. Play Mode из `AutoMap`: в консоли **нет** `There are no audio listeners in the scene`; слушатель ровно один и висит на `FlyCamera`.
2. Слышен ветер (`amb.wind`, процедурный, лупится без щелчка на стыке), громкость регулируется каналом `Ambience`.
3. Играет музыка исследования, при переходе `AutoMap → Game` трек не начинается заново и не играет дважды; при загрузке сцены нет дублей `AudioService`/`MusicDirector`.
4. `F10` открывает RPG-панель: заголовок, 6 строк с процентами, тумблер, `Проверить`/`Сброс`/`Закрыть`; слайдеры двигаются мышью (курсор не перехватывается `FlyCameraController`).
5. Изменение слайдера мгновенно меняет громкость музыки/ветра/UI; `Сброс` возвращает дефолты; после выхода из Play Mode и повторного входа значения сохранены.
6. `M` открывает карту со звуком `ui.open`, второе нажатие — `ui.close`.
7. Клики/наведение в панели дают `ui.click`/`ui.hover`; бой `Player.prefab` в сцене озвучен (`CombatAudio` работает).

### Game

8. Нет предупреждения об отсутствии слушателя; ровно один активный; `Main Camera` (inactive) свой слушатель отдала.
9. Панель `PauseMenu → Настройки → Звук` открывается, слайдеры `Кнопки/Окружение/Удары/Передвижение/Музыка/Общая громкость` двигаются, проценты обновляются, тумблер глушит всё.
10. Значения, выставленные в `AutoMap`, видны в `Game` и наоборот (общий `PlayerPrefs`).
11. Esc на открытой панели закрывает панель, второй Esc — паузу.
12. Бой: замах, попадание по плоти/дереву/камню, блок, смерть, каст — разные звуки; повторные удары не трещат.
13. Шаги по песку/камню, прыжок, приземление, кувырок.
14. Рубка дерева, камень, смерть животного, лут, экипировка, алхимия, прорыв, Дао, медитация.
15. Музыка: кроссфейд, не режется паузой, приглушается (`SetDucked`), меняется на `Dungeon 2.0`.

### Общее

16. `Tools/Audio/Build Sound Library` создаёт `Assets/Resources/Audio/SoundLibrary.asset`; в консоли только ожидаемые warning'и про отсутствующие клипы (если есть).
17. Нет `Debug.Log` на каждый звук; сообщение «id не найден» — один раз на id.
18. Настройки работают при `Time.timeScale = 0`.
19. Компиляция без ошибок, `Assets/Tests/EditMode` — зелёные (22 существующих файла).

---

## ЧЕГО НЕ ДЕЛАТЬ

- Не оживлять `Assets/Ideals/Pause_menu.cs`; не добавлять его в сцены.
- Не использовать `AudioListener.pause` для mute/паузы.
- Не добавлять `AudioListener` на `Player.prefab`.
- Не вызывать `PlayClipAtPoint` для частых звуков.
- Не писать `Debug.Log` на каждый `Play`.
- Не создавать `AudioMixer` (в проекте их нет; кодовая громкость достаточна).
- Не добавлять ссылку `DarkCrossroad.World → DarkCrossroad.Runtime`; не править `World`-скрипты, кроме одной строки в `FlyCameraController` (слайс 0.3).
- Не перезаписывать CP1251-файлы как UTF-8.
- Не качать внешние CC0-звуки; эмбиент — процедурный.
- Не трогать сторонние паки (InfinityPBR, Fantacode, Brackeys, JRPG) — только ссылки на клипы, без изменения их импорта.
- Не менять урон/кулдауны/стоимость Ци/логику боя и культивации.
- Не добавлять стихии вне `DaoType` (Sword/Fist/Body/Fire/Thunder).
- Не править бинарную `Dungeon 2.0.unity` вручную; только через MCP или не править вовсе.

---

## ФОРМАТ ОТЧЁТА

1. **Unity**: запущен/не запущен; сколько раз компилировали; итог `read_console` (ошибки/warning'и).
2. **Что сделано** — по слайсам, списком новых/изменённых файлов.
3. **AutoMap** — отдельный блок: что слышно, что проверено в Play Mode, скриншот панели (если возможно).
4. **Карта звуков** — таблица `id → клип → канал → где играет` или ссылка на `SoundLibrary.asset`.
5. **Настройки** — где хранятся, какие ключи, как проверялась синхронизация `AutoMap ↔ Game`.
6. **Не трогал** — подтверждение по списку «Чего не делать».
7. **Осталось** — честно: что не проверено, какие клипы не нашлись, где fallback.
