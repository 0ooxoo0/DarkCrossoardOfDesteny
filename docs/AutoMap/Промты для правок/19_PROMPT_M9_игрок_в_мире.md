# M9 — игрок в `AutoMap`: ходьба по рельефу, цель стриминга, камера

> Скопировать целиком в новый чат DeepSeek с доступом к проекту.
>
> Это **новый milestone**, а не правка. Он впервые вводит игрока в процедурную сцену:
> до сих пор мир облетали камерой (`FlyCamera`), и все системы мира завязаны на неё.

---

Прочитай `Assets/PROJECT_CONTEXT.md`. Особое внимание: §4.1 (потоки), §4.5 (высоты —
**единственный источник истины о высоте**), §4.13 (стриминг и его бюджет), §5 (правила кода),
§8 (состав сцены `AutoMap`), §10 (подводные камни).

## 0. Как работать с этим промтом, пока проект живой

**Проект активно правится параллельно** (несколько сессий и milestone идут одновременно:
M8 — карта мира, FIX-1 — долги M4b-2/M6/M7a/M7b). Поэтому:

1. **Каждый пункт — гипотеза с указанием `файл:строка`, а не приказ.** Прочитай это место
   в текущем коде перед правкой. Номера строк — на 30.11.2026, после чужих правок они
   сдвинулись: ищи по имени символа через `grep`.
2. **Изменения в API, сцене и архитектуре — согласовывай, а не решай молча.** Если выполнение
   пункта требует:
   - изменить §4 `PROJECT_CONTEXT.md` (потоки, высоты, стриминг, детерминизм),
   - поменять публичный API мира (`HeightField`, `ITerrainSampler`, `WorldBootstrap`),
   - добавить ссылку между сборками `DarkCrossroad.World` и `DarkCrossroad.Runtime`,
   - тронуть сцену `AutoMap` сверх перечисленного в §3.3,

   — **СТОП**. Опиши: что мешает, варианты, рекомендация. Решает заказчик.
3. **Если что-то в промте противоречит текущему коду** — напиши это в отчёте и следуй коду,
   а не промту. Промт устаревает; код — источник истины.
4. **Не удаляй чужие правки** и не откатывай работу параллельных сессий. Если видишь
   незнакомый код — считай его текущим состоянием.
5. **Перед замером убедись, что никто не пишет файлы.** Правка скрипта в play mode
   перезагружает домен и обнуляет несериализуемые поля (§10 п.36): мир молча перестаёт
   строиться, а замеры становятся мусором. Это уже случалось в этом проекте.
6. **Про сцену.** Если правишь сцену `AutoMap` — работай через Unity MCP
   (`manage_gameobject`, `execute_code`), а не правкой YAML руками: YAML сцены большой
   и его легко испортить.

## 1. Что сломано сейчас — это диагноз, а не гипотеза

Проверено в живом редакторе 30.11.2026, сцена `AutoMap`, play mode. **Не перепроверять, верно.**

### 1.1 Игрок в сцене есть, но выключен

В `AutoMap.unity` лежит инстанс префаба `Assets/Player.prefab` с именем `Player`:

```
Player   activeSelf=False   activeInHierarchy=False   layer=7   tag=Player
  pos = (0, 100, 0)
  компоненты: NavMeshAgent, Animator, PlayerController, PlayerInteraction,
              WeaponManager, AbilitySystem, AnimationEventRelay, PlayerHealth,
              PlayerBlockController, PlayerDeathPresentation, CombatFeedback,
              LootViewArea, LootKeyboardController, CombatAudio,
              PlayerDamageFeedback, PlayerDeathScreen, CapsuleCollider
```

Все компоненты `enabled=True`, но объект выключен — `Awake`/`Update` не идут.
Позиция `y = 100` при рельефе 9…209 м тоже не приговор, а следствие того, что ставить было не на что.

### 1.2 Террейн без коллайдеров — это решение M1, не баг

```csharp
// Assets/Scripts/World/World/ChunkPool.cs:106
// Коллайдер не добавляется: по решению M1 террейн без коллайдеров.
var chunk = go.AddComponent<Chunk>();
chunk.Bind(meshFilter, meshRenderer, null, _cfg.ChunkSize);   // meshCollider = null
```

`Chunk` умеет коллайдер (`Chunk.SetColliderEnabled`, `:120-124`), но пул передаёт `null`.
Поэтому **любое тело под игроком провалится**: под ним нет ни одного коллайдера.

### 1.3 NavMesh в сцене не испечён

```
AutoMap.unity:121   m_NavMeshData: {fileID: 0}
```

А `PlayerController` построен на `NavMeshAgent`: `[RequireComponent(typeof(NavMeshAgent), typeof(Animator))]`.

### 1.4 Что в коде УЖЕ есть и работает в пользу задачи

- `PlayerController.HandleMovement` (`:353-364`) имеет запасной путь:
  ```csharp
  if (AgentReady) { agent.isStopped = false; agent.Move(...); }
  else { transform.position += moveDirection * (moveSpeed * Time.deltaTime); }  // не на NavMesh
  ```
  То есть ходьба **частично** уже умеет работать без NavMesh. Не хватает земли под ногами.
- `HeightField.SampleHeight(worldX, worldZ)` — чистая функция, уже используется террейном,
  растительностью, животными, дорогами (§4.5). Отдаёт высоту **вместе с flattening площадок POI**.
  Рядом есть `SampleBaseHeight` (без flattening), `SampleNormalY`, `SampleSlopeDegrees`,
  `SampleHeightBilinear`.
- `CameraContainer` — **готовый префаб** `Assets/Scripts/Player/Camera/CameraContainer.prefab`
  с компонентами `FollowObjectView`, `CharacterControllerRotation`, `CameraOrbitMode`.
  В сцене `AutoMap` есть его инстанс, но тоже выключен (`activeSelf=False`).
- `FlyCamera` (`Assets/Scripts/World/Debug/FlyCameraController.cs`) — цель стриминга сейчас:
  `AutoMap.unity:405` `_target: {fileID: 560540634}`, а `560540634` — Transform у `FlyCamera`.

## 2. Решения заказчика — приняты в чате, не обсуждать заново

| Вопрос | Ответ заказчика |
|---|---|
| Как ходит игрок | **По высоте рельефа** через `HeightField.SampleHeight`. Без Rigidbody, без гравитации, без коллайдеров террейна |
| Кто цель стриминга | **Игрок**. `FlyCamera` перестаёт быть целью |
| Камера | **`CameraContainer` из префаба**, включается и следит за игроком |
| Коллайдеры террейна | **Не добавлять в этом milestone.** Отдельный этап, когда понадобятся препятствия и вода |

## 3. Что делать

### 3.1 Ходьба по рельефу — новый компонент

Файл: `Assets/Scripts/World/World/GroundWalker.cs` (namespace `DarkCrossroad.World`,
asmdef `DarkCrossroad.World`).

Почему новый компонент, а не правка `PlayerController`: `PlayerController` лежит в
`DarkCrossroad.Runtime` и тянет за собой бой, комбо, увороты, `WeaponManager`.
Сборка `DarkCrossroad.Runtime` **не ссылается** на `DarkCrossroad.World`
(см. `Assets/Scripts/DarkCrossroad.Runtime.asmdef` — в references только `Unity.InputSystem`,
`Unity.AI.Navigation`, TextMeshPro, UI, Addressables, VisualStudio-графы).
Тянуть мир в Runtime нельзя: `PROJECT_CONTEXT.md` §2 запрещает класть World-код в Runtime.
Поэтому связь делается **в одну сторону**: мир ничего не знает про Runtime.

Требования к `GroundWalker`:

```csharp
/// <summary>Держит объект на высоте рельефа: единственный источник высоты — HeightField (§4.5).</summary>
public class GroundWalker : MonoBehaviour
```

- Поле `WorldBootstrap _bootstrap` — источник `HeightField`. Брать высоту **только** из него.
- `HeightField.SampleHeight(worldX, worldZ)` даёт высоту **с flattening площадок POI** — это
  правильно: игрок должен стоять на площадке ровно, а не проваливаться в исходный рельеф.
- Смещение над землёй — `[SerializeField] private float _groundOffset = 0f` (ноль по умолчанию:
  у игрока своя точка опоры, подбирается в сцене).
- Сглаживание подъёма: подъём по лестнице высот `1 м` даёт ступеньки. Добавить
  `[SerializeField] private float _heightLerp = 18f` — доля сглаживания в секунду,
  `Mathf.Lerp`/`Mathf.MoveTowards` по Y. **Не** сглаживать по XZ: это сломает коллизии с будущими
  препятствиями и «поведёт» персонажа.
- Порядок вызовов: `LateUpdate`, а не `Update`. Причина: `PlayerController` двигает объект в своём
  `Update`, и высоту надо ставить **после** него, иначе появится дрожание на кадр.
- Стоимость: один вызов `SampleHeight` за кадр. Бюджет стриминга (`2 мс`) не трогается,
  кэш `HeightField` уже есть. **Профилировать не нужно**, но `ProfilerMarker` поставить.

**Чего в `GroundWalker` быть НЕ должно:** гравитации, прыжка, `Rigidbody`, `CharacterController`,
коллайдеров, проверки воды, склонов, `UnityEngine.Random`, `FindObjectOfType` в кадре.

**Обязательно:** флаг готовности вывести **из поля**, не авто-свойством (§5):
```csharp
public bool IsInitialized => _bootstrap != null && _bootstrap.HeightField != null;
```

### 3.2 `PlayerController` — не ломать, но развязать с NavMesh

`PlayerController` остаётся в `DarkCrossroad.Runtime` и **не переписывается**.
Единственное, что надо сделать: убедиться, что при `agent.isOnNavMesh == false` ходьба
идёт через `transform.position` (это уже так, `:362-364`) и что **`NavMeshAgent` не мешает**.

Проверить и записать в отчёт:
- не пытается ли `NavMeshAgent` применить своё движение поверх трансформа, когда он не на NavMesh
  (при `isOnNavMesh == false` Unity обычно сам гасит агента, но это надо увидеть глазами);
- не срабатывает ли `agent.isStopped = true` в `StopVelocity()` (`:376`) так, что после
  `ResumeMovement()` (`:868-873`) персонаж остаётся стоять. `ResumeMovement` проверяет
  `AgentReady`, и при `isOnNavMesh == false` ничего не делает — **это может стать дефектом**:
  после атаки или блока движение не вернётся. Если воспроизведётся — починить, а не «оставить как есть».

**Не добавлять** в `PlayerController` ссылок на `DarkCrossroad.World` и наоборот.
Связь — только через сцену (инспектор) и через `Transform`.

### 3.3 Игрок становится целью стриминга

Правки в сцене `AutoMap` (руками или через `execute_code`/`manage_gameobject`, **не** правкой YAML):

1. `Player` — `SetActive(true)`.
2. Позиция: поставить на рельеф. Точку взять так: `x = 0`, `z = 0`, `y = HeightField.SampleHeight(0, 0)`.
   Если в этой точке вода (`y <= waterLevel = 25`) — сдвинуть в ближайшую сушу и **записать
   координаты в отчёт**. Проверять `SampleHeight`, а не глазами.
3. `WorldBootstrap._target` → Transform игрока (сейчас там `FlyCamera`).
4. `FlyCamera`: **не удалять** и не выключать объект — он нужен для отладки стриминга.
   Выключить только `FlyCameraController` (компонент), камеру на нём отключить,
   чтобы не было двух активных камер и двух `AudioListener`.
5. `CameraContainer` — `SetActive(true)`, подвязать `FollowObjectView` к игроку.
6. `Sound`/`AudioListener`: в сцене должен остаться **ровно один** `AudioListener`.
   Сейчас он на `FlyCamera` (`AutoMap` иерархия). Если включить камеру в `CameraContainer` —
   `AudioListener` перевесить на неё, с `FlyCamera` снять.

**Критерий:** после старта сцены чанки грузятся вокруг игрока, а не вокруг `FlyCamera`;
позиция цели в HUD совпадает с позицией игрока.

### 3.4 `ChunkManager` и высота игрока — проверить, не сломается ли стриминг

`_target` используется как позиция для планирования чанков **и** для `WaterFollower`.
Смена цели с быстрой камеры на медленного игрока меняет профиль нагрузки:
камера летала на `40 м/с` (boost `×4` = `160 м/с`), игрок ходит `5–20 м/с`.

Это **улучшение** (меньше телепортов), но проверить и записать:
- бюджет `streamingBudgetMs = 2 мс` соблюдается при ходьбе;
- `PlanPathsIfNeeded` и `RebuildRoadsIfNeeded` не пересчитываются каждый кадр
  (`RebuildRoadsIfNeeded` уже под флагом `_roadsDirty`);
- `WaterFollower` следует за игроком без рывков.

**Ничего в `ChunkManager` не менять**, если замеры в норме. Если нет — вынести в отчёт, не править молча.

### 3.5 Тесты

`Assets/Tests/EditMode/` — новый файл `GroundWalkerTests.cs`, **не ломать существующие 232**.

1. `SampleHeight_IsTheOnlySourceOfHeight` — `GroundWalker` берёт высоту из `HeightField`,
   а не из `Physics.Raycast`/`Collider` (проверяется отсутствием этих вызовов в коде —
   тест на `SampleHeight` через подставной `WorldBootstrap`/`HeightField`).
2. `GroundWalker_KeepsObjectOnTerrainHeight` — после прогона шага `y == SampleHeight(x, z) + offset`
   с точностью `1e-4`.
3. `GroundWalker_DoesNotChangeXZ` — X и Z после шага не изменились (сглаживание только по Y).
4. `GroundWalker_HeightLerpIsMonotonic` — при скачке высоты Y растёт монотонно и не перелетает цель.
5. `GroundWalker_NotInitialized_DoesNothing` — без `_bootstrap` компонент не бросает и не двигает объект
   (проверка «`Awake`/`Update` не бросают» из §5).

### 3.6 Документация

Дописать в `Assets/PROJECT_CONTEXT.md`:
1. Секцию **§4.20 M9 — игрок в мире**: ходьба по высоте, почему без коллайдеров, что заказчик
   отложил коллайдеры на отдельный этап.
2. Строку **M9** в таблицу §7.
3. Обновить **§8** (состав сцены `AutoMap`): игрок = цель стриминга, `FlyCamera` — отладочный.
4. Раздел **«Что дальше»**: коллайдеры террейна и вода как отдельный milestone, с явным
   перечислением того, что для них потребуется (`MeshCollider` на чанк дорог — см. §4.2/§4.13,
   либо своя узкая логика).

## 4. Что НЕ делать

- **Не добавлять `MeshCollider` на чанки** — это отдельный milestone. Причина: 24 576 вершин
  на чанк × 441 чанк и перестройка коллайдера при каждой подгрузке = фризы, которые M6 уже лечил.
- **Не добавлять физику игроку**: `Rigidbody`, гравитацию, прыжок через физику.
- **Не менять `HeightField`** — он источник истины, и его API уже достаточен.
- **Не менять `ChunkManager`**, порядок шагов `Update` (§4.13) и бюджет.
- **Не менять `PlayerController` сверх п.3.2** (развязка с NavMesh).
- **Не тянуть `DarkCrossroad.World` в `DarkCrossroad.Runtime`** и наоборот (§2 контекста).
- **Не печь NavMesh** — не нужен при ходьбе по высоте.
- **Не использовать `UnityEngine.Random`, `Task.Run`, `lock`, `volatile`, `// TODO`.**
- **Не удалять `FlyCamera`** из сцены — только выключить его компонент.

## 5. Бюджет

250–400 строк изменений, включая тесты. `GroundWalker` — не больше 120 строк по `wc -l`.
Если не влезаешь — **СТОП**, сказать, что разбить на M9a/M9b, и не начинать.

## 6. Чек-лист приёмки

Заполнить фактическими числами из play mode, а не «должно работать»:

- [ ] `Player` активен, `y` совпадает с `HeightField.SampleHeight(x, z)` в точке старта (число)
- [ ] `WorldBootstrap.Target` == Transform игрока (проверить по `instanceID`)
- [ ] Игрок идёт по WASD, не проваливается, не летает: пройдено N метров, Y меняется вместе с рельефом
- [ ] Подъём на холм и спуск: Y следует за рельефом, ступенек не видно (скриншот или видео)
- [ ] Игрок **не** проходит сквозь растительность и здания (ожидаемо: коллайдеров нет — записать как известное ограничение)
- [ ] Стриминг при ходьбе: p50/p99 времени кадра, бюджет `2 мс` соблюдён (числа)
- [ ] Чанки грузятся вокруг игрока; в HUD позиция цели = позиция игрока
- [ ] Ровно один `AudioListener` в сцене
- [ ] `Assets/Tests/EditMode/GroundWalkerTests.cs` — 5 тестов зелёные
- [ ] Все прежние тесты зелёные (было 232/232 на 30.11.2026 11:30)
- [ ] Консоль чистая после 2 минут ходьбы (без `NullReferenceException` и предупреждений от `PlayerController`)

## 7. Формат ответа

1. Таблица «файл → строк → что изменено».
2. `GroundWalker.cs` целиком; в остальных файлах — только изменённые методы.
3. **Замеры** по чек-листу, с числами и способом снятия.
4. Что не влезло и что вызвало сомнения.
5. Отдельно: как поведёт себя `PlayerController`, если заказчик позже захочет NavMesh-пути
   для NPC (одна короткая оценка, без реализации).
6. Отдельно: подтвердить, что `DarkCrossroad.World` и `DarkCrossroad.Runtime` не получили
   ссылок друг на друга.
