# M12 — животные: по земле и в радиусе своего спавна

> Скопировать целиком в новый чат DeepSeek с доступом к проекту.
>
> Правка подсистемы животных M5. Пул, точки чанка, деспавн по дистанции и конфиг остаются
> как есть; меняется только поведение отдельного животного.

---

Прочитай `Assets/PROJECT_CONTEXT.md`: §2 (сборки — здесь ключевое ограничение), §4.5 (высоты:
единственный источник истины), §4.10 (животные), §4.16 (M5), §4.20 (M9, `GroundWalker`), §5.

## 0. Правила

1. Проверить состояние перед правкой: `file:line` — снимок на 30.11.2026.
2. Не читать файлы целиком, читай окна по 40 строк.
3. **Главное архитектурное ограничение:** `AnimalAI` лежит в `Assets/Scripts/Enemy/` — это
   сборка `DarkCrossroad.Runtime`. Она **не ссылается** на `DarkCrossroad.World`
   (`Assets/Scripts/DarkCrossroad.Runtime.asmdef:4-13`), а `DarkCrossroad.World` не
   ссылается на Runtime (`Assets/Scripts/World/DarkCrossroad.World.asmdef:4-9`).
   **Добавлять ссылку между ними запрещено** — `PROJECT_CONTEXT` §2. Связь только в одну
   сторону: `World` может знать про чужой объект, но не наоборот.
4. Базовая линия: **247/247 EditMode**.

## 1. Диагноз: почему животные «летают» и уходят с точки

| Факт | Где |
|---|---|
| Высота животному ставится **один раз** при спавне, билинейно по `HeightField` | `Assets/Scripts/World/Animals/AnimalSpawner.cs:276` |
| Позиция/поворот берутся из пула при выдаче | `Assets/Scripts/World/Animals/AnimalPool.cs:44` |
| Дальше Y **никто не пересчитывает** | — |
| Движение: если есть `NavMeshAgent` и `isOnNavMesh` — `SetDestination`, иначе `transform.position +=` | `Assets/Scripts/Enemy/AnimalAI.cs:179-195` |
| В fallback-ветке `direction.y = 0f` → Y навсегда остаётся спавновым | `AnimalAI.cs:190` |
| В префабах животных **нет** `NavMeshAgent` (`agent: {fileID: 0}`) и нет `Animator` | `Assets/Prefabs/Animals/Pig Variant.prefab:134` |
| В `AutoMap` NavMesh **не запечён** (`m_NavMeshData: {fileID: 0}`) | `Assets/Scenes/AutoMap.unity:121` |
| `GroundWalker` есть и работает, но висит **только на игроке** | `AutoMap.unity:196-210`, `Assets/Scripts/World/World/GroundWalker.cs:7` |
| Leash: `homePosition` фиксируется в `Awake`, блуждание — `home ± wanderRadius` (8 м) | `AnimalAI.cs:20, 44, 142-143` |
| `homePosition = transform.position` в `Awake` — но пул ставит позицию **после** создания объекта | `AnimalAI.cs:44` против `AnimalPool.cs:44` |
| Значит у всех взятых из пула животных «дом» = точка, где объект был создан, а не точка спавна | следствие |
| Побег **не ограничен домом**: `transform.position + away * (wanderRadius * 2f)` от **текущей** позиции | `AnimalAI.cs:161` |
| Цепочка побегов уводит животное на сотни метров: каждый побег считается от нового места | следствие |
| Спавнер считает только дистанцию до игрока (`_despawnDistance: 80`), возврата в радиус нет | `AnimalSpawner.cs:205-225` |
| `_spawnRadius: 32` м — это радиус точек в чанке, а не leash | `Assets/Settings/World/AnimalConfig.asset:15-18` |

**Итог: два независимых дефекта.** (а) Животное не пересчитывает высоту — на склоне висит
в воздухе или тонет. (б) У животного нет жёсткого радиуса вокруг своей точки спавна; «дом»
есть только в блуждании, а побег его игнорирует.

## 2. Что сделать: высота

### 2.1 Компонент в сборке `World`, который держит объект на земле

Новый файл: `Assets/Scripts/World/Animals/AnimalGroundPin.cs` (namespace `DarkCrossroad.World`,
asmdef `DarkCrossroad.World`).

```csharp
/// <summary>
/// Держит животное на высоте рельефа: HeightField — единственный источник высоты (§4.5).
/// Живёт в сборке World, потому что Runtime не имеет права знать про HeightField.
/// </summary>
public class AnimalGroundPin : MonoBehaviour
```

Требования:

- поля: `WorldBootstrap _bootstrap`, `float _groundOffset = 0f`, `float _heightLerp = 12f`,
  `float _maxStepMeters = 1.5f` (защита от «прыжка» на обрыв при смене чанка);
- высота: `HeightField.SampleHeight(x, z)` — **не** `World.GetHeight`, не `Physics.Raycast`,
  не `terrain.SampleHeight` (§4.5);
- пишет **только** `y`, `x`/`z` не трогает никогда: движение делает `AnimalAI`;
- `LateUpdate` (после `AnimalAI.Update`), чтобы не было дрожания на кадр;
- если `Mathf.Abs(targetY - transform.position.y) > _maxStepMeters` — не телепорт, а
  ограничить шаг: `y = MoveTowards(y, targetY, _maxStepMeters)` за кадр. На резком обрыве
  животное съедет вниз за 2–3 кадра, а не прыгнет;
- `ProfilerMarker` по образцу `GroundWalker` (`GroundWalker.cs:9`).

### 2.2 Кто его вешает

`AnimalSpawner` (тоже `DarkCrossroad.World`) при выдаче экземпляра из пула:

```csharp
if (!animal.TryGetComponent(out AnimalGroundPin pin))
    pin = animal.AddComponent<AnimalGroundPin>();
pin.Bind(_bootstrap, pivotOffset);
```

- `AddComponent` — **один раз** на экземпляр (при первом спавне), не каждый кадр и не
  каждый респавн;
- `pivotOffset` — высота пивота префаба над землёй. Взять из `Bounds` рендерера
  (`renderer.bounds.min.y` относительно `transform.position`) один раз при спавне и
  передать как смещение. Иначе свинья со пивотом в центре будет наполовину в земле.
  Если `Bounds` недоступны — `0` и записать это в отчёт;
- **не** вешать на префаб в редакторе: префабы животных общие с другими сценами, а
  `WorldBootstrap` в них нет.

### 2.3 Дымовая проверка «не по воздуху»

Тест на это писать сложно (нужен реальный `HeightField`). Вместо теста — **диагностика в
`WorldDebugHUD`** (одна строка, под `#if UNITY_EDITOR || DEVELOPMENT_BUILD`):

```
animals: n=<живых> maxGap=<макс. |y - SampleHeight| по живым>
```

Если `maxGap > 0.5` — животное висит. Это даёт проверяемое число вместо «на глаз».

## 3. Что сделать: радиус спавна

### 3.1 Жёсткий leash

В `AnimalAI` (сборка Runtime, менять можно):

```csharp
[Header("Leash")]
[Tooltip("Радиус, за который животное не выходит от точки спавна")]
[SerializeField, Min(1f)] private float leashRadius = 18f;
[Tooltip("Доля радиуса, после которой животное начинает возвращаться")]
[SerializeField, Range(0.5f, 1f)] private float leashReturnFraction = 0.75f;
[Tooltip("Скорость возврата, м/с")]
[SerializeField, Min(0.1f)] private float leashReturnSpeed = 2.5f;
private Vector3 spawnHome;
```

Правила:

1. `spawnHome` фиксируется **в `Awake`** и больше не меняется (существующий `homePosition`
   переиспользовать; если он уже есть — не заводить второй, переименовать осмысленно).
2. `wanderRadius` (8 м) должен быть **меньше** `leashRadius` — иначе блуждание само нарушает
   leash. Проверить в `Awake` и ужать при необходимости, записав предупреждение.
3. `PickWanderTarget` уже считает от `homePosition` — оставить, но добавить clamp по XZ.
4. `ComputeFleeTarget`: убрать `transform.position + away * (wanderRadius * 2f)`; считать
   **от `spawnHome`**:
   `candidate = spawnHome + (transform.position - spawnHome + away * fleeDistance)` →
   затем **обрезать до `leashRadius`** вокруг `spawnHome`.
5. Жёсткий предохранитель каждый кадр (после любого движения):
   если `sqrMagnitude(pos - spawnHome) > leashRadius²` — цель движения = `spawnHome`,
   состояние = `Return`; по достижении `< 1 м` — `Idle`.
6. Не менять `_despawnDistance` и логику пула: спавнер по-прежнему деспавнит по дистанции
   до игрока. Но добавить в `AnimalSpawner` страховку: если живое животное дальше
   `_despawnDistance * 1.5f` **от своей точки спавна**, вернуть его в пул, а не гоняться за
   ним по миру. Точка спавна животного известна спавнеру — передавай её в `AnimalAI`
   при выдаче (`BindHome(Vector3)`), не через `Awake` (в пуле `Awake` случается один раз).

## 4. Тесты

`Assets/Tests/EditMode/AnimalLeashTests.cs` (новый), минимум 5. Тесты **не** требуют сцены:
создай `GameObject` с `AnimalAI`, вызови `BindHome`, гоняй `TickForTests(dt)` (добавь
внутренний метод, как уже сделано в `PlayerController` для тестов):

1. После 100 шагов блуждания расстояние от `spawnHome` ≤ `leashRadius`.
2. 20 последовательных побегов не выводят за `leashRadius`.
3. `leashRadius` ужимает `wanderRadius` при неверной настройке.
4. Цель побега лежит внутри `leashRadius` вокруг `spawnHome`.
5. При выходе за радиус состояние становится `Return` и цель = `spawnHome`.

`AnimalGroundPin` — тест на ограничение шага:
`Assets/Tests/EditMode/AnimalGroundPinTests.cs`, минимум 2:
1. За один `LateUpdate` с `_maxStepMeters = 1.5` при перепаде 10 м высота изменилась не более
   чем на 1.5 м.
2. `x`/`z` после `LateUpdate` не изменились (с точностью 1e-5).

## 5. Чек-лист приёмки

- [ ] В `AutoMap` животное идёт по склону, а не парит: `HUD animals maxGap` < 0.5 м в течение
      минуты ходьбы по рельефу.
- [ ] После 5 минут игры ни одно животное не ушло дальше `leashRadius` от своей точки спавна
      (проверить логом или HUD-ом).
- [ ] Животное не наполовину в земле: пивот учтён.
- [ ] Пул работает: число созданных объектов не растёт при ходьбе туда-обратно.
- [ ] Ассембли не получили новых ссылок (`DarkCrossroad.Runtime` ↔ `DarkCrossroad.World`).
- [ ] 247 прежних + ≥7 новых тестов зелёные.

## 6. Формат ответа

1. Таблица «файл → строк → что изменено».
2. `AnimalGroundPin.cs` целиком (он новый и короткий), изменённые методы `AnimalAI` и
   `AnimalSpawner`.
3. Каким получилось `leashRadius` по умолчанию и почему именно таким (число + обоснование
   от `_spawnRadius: 32`).
4. Замер `maxGap` до и после.
5. Что не влезло; отдельно — почему у животных нет анимации и нужно ли это (без реализации).
