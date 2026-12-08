# 3D-препятствия и опора на верх — план реализации

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Препятствия получают реальные низ/верх, их верх в пределах шага становится полом, подземные объекты игнорируются, а статические лестницы/пандусы с коллайдером работают как опора даже на крутом рельефе.

**Architecture:** `StaticObstacleMap` хранит вертикальный интервал `Bottom..Top`; `BaseMove` проверяет пересечение с телом по Y (`ступни + 0.6 .. ступни + 2`) и использует верх препятствий как опору. Уклон рельефа переопределяется, если под точкой есть проходимый коллайдер в пределах шага. Спавнеры передают реальные высоты. Полёт не трогаем.

**Tech Stack:** Unity 6000.2.10f1, C#, EditMode NUnit, без физики для перемещения (только raycast опоры).

**Spec:** `docs/superpowers/specs/2026-12-08-3d-obstacles-design.md`

## Global Constraints

- Не трогать полёт (`FlyCamera`, `MoveMode`, вертикальную скорость) — вне задачи.
- Не менять `Assets/Scenes/AutoMap.unity`, префабы, `.asset`-конфиги, `Library/`.
- Не менять детерминизм генерации мира, порядок `ChunkManager.Update`, формат `InstanceData`.
- В рабочем дереве уже есть незакоммиченные правки других задач. Никаких `git checkout -- .`, `git reset --hard`, `git stash`, `git clean`, `git add -A`. Перед коммитом проверять `git diff -- <файл>`; если в файле есть чужие правки, не попавшие в задачу, — не коммитить его, отметить в отчёте.
- Порог шага — **0.6 м**, допуск на погрешность float — **0.01 м** (эффективный порог 0.61).
- Старые вызовы `Overlaps(x, z, radius)` и `AddCircle(owner, x, z, radius[, height])` без явной базы остаются «бесконечными по высоте» — обратная совместимость.
- Комментарии и сообщения — по-русски, в стиле файла. Без `// TODO`.
- Unity MCP на момент написания плана недоступен: перед началом либо открыть проект в Unity 6000.2.10f1 и работать через MCP, либо запускать тесты batchmode (команда в конце).

## Review Focus

1. **Граница порога шага.** Верх препятствия ровно 0.6 м должен проходиться, а 0.65 — блокировать. Тест: `Move_StepsOntoLowObstacle_AndStandsOnIt` (Task 2).
2. **Перекрытие над головой.** Крыша/арка с низом выше макушки не должна блокировать проход под ней. Тест: `Box_AboveHead_DoesNotBlock` (Task 1).
3. **Подземная геометрия.** Объект с верхом ниже уровня земли не блокирует и не «поднимает» персонажа. Тесты: `Box_BelowFeet_DoesNotBlock` (Task 1), `Move_DoesNotSinkIntoBuriedObstacle` (Task 2), `RegisterBuilding_SkipsGeometryBelowPlatformGround` (Task 4).
4. **Крутой рельеф + коллайдер.** При уклоне рельефа >45° шаг по проходимому коллайдеру разрешён, а без коллайдера — запрещён. Тесты: `Move_OnSteepTerrainWithoutSupport_IsBlocked`, `Move_OnSteepTerrainWithWalkableCollider_IsAllowed` (Task 2).
5. **Обратная совместимость.** Трёхаргументный `Overlaps` обязан блокировать на любой высоте; существующие тесты `StaticObstacleMapTests`, `RoadCorridorIndexTests`, `PoiObstacleRegistrationTests` должны остаться зелёными. Тест-проверка: `Circle_WithoutHeight_StillBlocksAtAnyY` (Task 1).

---

## Перед началом

- [ ] `git status --short` — зафиксировать, какие файлы уже изменены. Не откатывать чужие правки.
- [ ] Прочитать спек: `docs/superpowers/specs/2026-12-08-3d-obstacles-design.md`.
- [ ] Проверить Unity: открыт ли редактор 6000.2.10f1. Если да — тесты через MCP; если нет — batchmode-команда в конце плана.

---

## Task 1: Вертикальный интервал в `StaticObstacleMap`

**Files:**
- Modify: `Assets/Scripts/World/Movement/StaticObstacleMap.cs`
- Test: `Assets/Tests/EditMode/StaticObstacleMapTests.cs`

**Interfaces:**
- Consumes: ничего.
- Produces:
  - `void AddCircle(int owner, float x, float z, float radius)` — бесконечная высота.
  - `void AddCircle(int owner, float x, float z, float radius, float height)` — бесконечная высота (совместимость).
  - `void AddCircle(int owner, float x, float z, float radius, float baseY, float height)` — `Top = baseY + height`, `Bottom = baseY`; при `height <= 0` верх `+inf`.
  - `void AddBox(int owner, Vector3 center, Vector2 halfSize, float rotationY = 0f, float height = 0f)` — при `height > 0`: `Bottom = center.y - height/2`, `Top = center.y + height/2`; иначе `-inf/+inf`.
  - `bool Overlaps(float x, float z, float radius, float minY, float maxY, List<int> ignoreIds)`.
  - `void CollectOverlaps(float x, float z, float radius, float minY, float maxY, List<int> into)`.
  - `bool TryGetSupportTop(float x, float z, float maxTopY, out float top)` — максимальный `Top <= maxTopY` среди препятствий, накрывающих точку; `false`, если нет.
- Сохранить существующие перегрузки `Overlaps(x,z,r)`, `Overlaps(x,z,r,ignoreIds)`, `CollectOverlaps(x,z,r,into)` — они означают бесконечный интервал.

- [ ] **Step 1: Написать падающие тесты**

Добавить в `StaticObstacleMapTests.cs`:

```csharp
[Test]
public void Box_BlocksOnlyAboveStepHeight()
{
    int owner = _map.CreateOwner();
    _map.AddBox(owner, new Vector3(0f, 0.3f, 0f), new Vector2(2f, 2f), 0f, 0.6f); // 0..0.6

    Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0.61f, 2f), Is.False,
        "Верх ровно в порог шага не блокирует.");
    Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0.3f, 2f), Is.True,
        "Если ступни ниже верха плиты, она блокирует.");
}

[Test]
public void Box_BelowFeet_DoesNotBlock()
{
    int owner = _map.CreateOwner();
    _map.AddBox(owner, new Vector3(0f, -3f, 0f), new Vector2(10f, 10f), 0f, 3f); // -4.5..-1.5

    Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0.61f, 2f), Is.False,
        "Подземное препятствие не должно блокировать поверхность.");
}

[Test]
public void Box_AboveHead_DoesNotBlock()
{
    int owner = _map.CreateOwner();
    _map.AddBox(owner, new Vector3(0f, 4.5f, 0f), new Vector2(5f, 5f), 0f, 1f); // 4..5

    Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0.61f, 2f), Is.False,
        "Перекрытие выше макушки не блокирует проход под ним.");
}

[Test]
public void Support_FindsTopWithinStepLimit()
{
    int owner = _map.CreateOwner();
    _map.AddBox(owner, new Vector3(0f, 0.3f, 0f), new Vector2(2f, 2f), 0f, 0.6f);

    Assert.That(_map.TryGetSupportTop(0f, 0f, 0.61f, out float top), Is.True);
    Assert.That(top, Is.EqualTo(0.6f).Within(1e-4f));
    Assert.That(_map.TryGetSupportTop(0f, 0f, 0.5f, out _), Is.False,
        "Верх выше лимита не должен становиться опорой.");
    Assert.That(_map.TryGetSupportTop(3f, 0f, 0.61f, out _), Is.False,
        "Вне следа препятствия опоры нет.");
}

[Test]
public void Circle_WithBaseAndHeight_BlocksOnlyWithinRange()
{
    int owner = _map.CreateOwner();
    _map.AddCircle(owner, 0f, 0f, 1f, 2f, 3f); // 2..5

    Assert.That(_map.Overlaps(0f, 0f, 0.4f, 2.5f, 3f), Is.True);
    Assert.That(_map.Overlaps(0f, 0f, 0.4f, 5.5f, 7f), Is.False, "Выше верха свободно.");
    Assert.That(_map.Overlaps(0f, 0f, 0.4f, 0f, 1.5f), Is.False, "Ниже низа свободно.");
}

[Test]
public void Circle_WithoutHeight_StillBlocksAtAnyY()
{
    int owner = _map.CreateOwner();
    _map.AddCircle(owner, 0f, 0f, 1f);

    Assert.That(_map.Overlaps(0f, 0f, 0.4f, 100f, 102f), Is.True,
        "Старый вызов без высоты обязан блокировать на любой высоте.");
}
```

- [ ] **Step 2: Убедиться, что тесты не компилируются/падают**

Run (MCP): `run_tests` с `testPlatform: "EditMode"`.
Expected: ошибка компиляции — нет перегрузок с `minY/maxY` и `TryGetSupportTop`.

- [ ] **Step 3: Реализовать интервал**

В `Obstacle` заменить `public float Height;` на `public float Bottom; public float Top;`.

`Overlaps`/`CollectOverlaps`/`Query` — добавить параметры `float minY, float maxY` и вертикальный фильтр перед 2D-проверкой:

```csharp
if (obstacle.Top <= minY || obstacle.Bottom >= maxY) continue; // не пересекается по высоте
```

Старые перегрузки делегируют с `float.NegativeInfinity, float.PositiveInfinity`.

`TryGetSupportTop`: обойти ячейку `CellIndex(x), CellIndex(z)` и `_large`; для каждого препятствия проверить 2D-накрытие точки (`Overlaps(in obstacle, x, z, 0f)`), `Top` конечен, `Top <= maxTopY`; вернуть максимальный.

`AddCircle`: сохранить существующую перегрузку `AddCircle(owner, x, z, radius, float height = 0f)` как «бесконечная по высоте» (совместимость с тестами и старыми вызовами); добавить `AddCircle(owner, x, z, radius, baseY, height)` → `Bottom = baseY`, `Top = height > 0 ? baseY + height : +inf`.
`AddBox`: при `height > 0` — `Bottom = center.y - height * 0.5f`, `Top = center.y + height * 0.5f`; иначе `-inf/+inf`.

- [ ] **Step 4: Прогнать тесты**

Run: `run_tests` (EditMode), затем `get_test_job`.
Expected: все тесты `StaticObstacleMapTests` зелёные, включая старые.

- [ ] **Step 5: Коммит (если дифф чистый)**

```bash
git add Assets/Scripts/World/Movement/StaticObstacleMap.cs Assets/Tests/EditMode/StaticObstacleMapTests.cs
git commit -m "feat(world): высота препятствий в StaticObstacleMap"
```

---

## Task 2: `BaseMove` — шаг, опора на верх и уклон по коллайдеру

**Files:**
- Modify: `Assets/Scripts/Movement/BaseMove.cs`
- Test: `Assets/Tests/EditMode/BaseMoveTests.cs`

**Interfaces:**
- Consumes: Task 1 (`Overlaps(...minY,maxY,ignore)`, `CollectOverlaps(...minY,maxY,into)`, `TryGetSupportTop`).
- Produces:
  - `[SerializeField] private float stepUpHeight = 0.6f;`
  - `private float FeetY => _groundY + _verticalOffset;`
  - `internal void ConfigureTerrainForTests(ITerrainSampler terrain, StaticObstacleMap obstacles)` — тестовый вход, ставит `_terrainSampler`, `_heightField = terrain as HeightField`, `_obstacles`, `_servicesConfigured = true`. Доступен тестам через `InternalsVisibleTo("DarkCrossroad.EditModeTests")` (`Assets/Scripts/AssemblyInfo.cs`).
  - `private const float StepEpsilon = 0.01f;`

- [ ] **Step 1: Написать падающие тесты**

Добавить в `BaseMoveTests.cs` (класс `SteepTerrain` — вложенный private):

```csharp
private sealed class SteepTerrain : ITerrainSampler
{
    public float SampleHeight(float worldX, float worldZ) => 0f;
    public float SampleBaseHeight(float worldX, float worldZ) => 0f;
    public float SampleSlopeDegrees(float worldX, float worldZ) => 80f;
    public int SampleDominantBiome(float worldX, float worldZ) => 0;
    public float WaterLevel => -100f;
}

[Test]
public void Move_StepsOntoLowObstacle_AndStandsOnIt()
{
    int owner = _map.CreateOwner();
    _map.AddBox(owner, new Vector3(0f, 0.3f, 0f), new Vector2(2f, 2f), 0f, 0.6f);

    _mover.Move(Vector3.right, 5.5f);

    Assert.That(_go.transform.position.x, Is.EqualTo(0.5f).Within(0.1f),
        "Плита в порог шага не должна останавливать.");
    Assert.That(_go.transform.position.y, Is.EqualTo(0.6f).Within(0.05f),
        "Верх плиты обязан стать опорой.");
}

[Test]
public void Move_StopsAtObstacleTallerThanStep()
{
    int owner = _map.CreateOwner();
    _map.AddBox(owner, new Vector3(0f, 0.65f, 0f), new Vector2(2f, 2f), 0f, 1.3f); // верх 1.3

    _mover.Move(Vector3.right, 5.5f);

    Assert.That(_go.transform.position.x, Is.LessThan(-2.3f),
        "Стена выше порога шага обязана остановить тело.");
    Assert.That(_go.transform.position.x, Is.GreaterThan(-3f), "Тело должно подойти к стене.");
}

[Test]
public void Move_Airborne_CrossesLowFence()
{
    int owner = _map.CreateOwner();
    _map.AddBox(owner, new Vector3(2f, 0.5f, 0f), new Vector2(0.25f, 2f), 0f, 1f); // верх 1.0

    _mover.VerticalOffset = 1.2f;
    _mover.ApplyVerticalNow();
    _mover.Move(Vector3.right, 7.5f);

    Assert.That(_go.transform.position.x, Is.GreaterThan(2.3f),
        "В прыжке забор ниже подъёма не должен блокировать.");
}

[Test]
public void Move_DoesNotSinkIntoBuriedObstacle()
{
    int owner = _map.CreateOwner();
    _map.AddBox(owner, new Vector3(0f, -3f, 0f), new Vector2(5f, 5f), 0f, 3f); // верх -1.5

    _mover.Move(Vector3.right, 2f);

    Assert.That(_go.transform.position.y, Is.EqualTo(0f).Within(0.001f),
        "Подземный верх не должен опускать персонажа.");
}

[Test]
public void Move_OnSteepTerrainWithoutSupport_IsBlocked()
{
    _mover.ConfigureTerrainForTests(new SteepTerrain(), _map);

    float moved = _mover.Move(Vector3.right, 2f);

    Assert.That(moved, Is.EqualTo(0f).Within(0.01f),
        "Крутой рельеф без проходимой опоры обязан останавливать.");
}

[Test]
public void Move_OnSteepTerrainWithWalkableCollider_IsAllowed()
{
    _mover.ConfigureTerrainForTests(new SteepTerrain(), _map);
    GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
    floor.transform.position = new Vector3(-5f, -0.5f, 0f);
    floor.transform.localScale = new Vector3(20f, 1f, 5f);
    Physics.SyncTransforms();

    float moved = _mover.Move(Vector3.right, 2f);
    Object.DestroyImmediate(floor);

    Assert.That(moved, Is.EqualTo(2f).Within(0.05f),
        "Проходимый коллайдер под точкой переопределяет уклон рельефа.");
}
```

- [ ] **Step 2: Убедиться, что тесты падают**

Run: `run_tests` (EditMode).
Expected: падение новых тестов (нет `ConfigureTerrainForTests`, плита блокирует, подземный верх не игнорируется).

- [ ] **Step 3: Реализовать**

1. Поле `stepUpHeight = 0.6f`, `StepEpsilon = 0.01f`, свойство `FeetY`.
2. Поле `private ITerrainSampler _terrainSampler;`
   - `Configure(HeightField heightField, ...)` → `_heightField = heightField; _terrainSampler = heightField;`
   - `ConfigureTerrainForTests(ITerrainSampler terrain, ...)` → как в Interfaces; `_terrain = null`.
   - `ResolveServices` при подхвате bootstrap → `_terrainSampler = _heightField`.
3. Вынести `private float SampleBaseGround(float x, float z, out bool hasBase)` (HeightField → `SampleHeightBilinear`; иначе `_terrainSampler.SampleHeight`; иначе Terrain; иначе `_groundY`).
4. `SampleGround`:
   ```csharp
   float baseGround = SampleBaseGround(x, z, out bool hasBase);
   if (_obstacles != null && _obstacles.TryGetSupportTop(x, z, FeetY + stepUpHeight + StepEpsilon, out float support))
       if (!hasBase || support > baseGround) { baseGround = support; hasBase = true; }
   float colliderGround = SampleColliderGround(x, z, baseGround, hasBase);
   ```
5. `Passable`:
   ```csharp
   float feet = FeetY;
   if (_obstacles != null && _obstacles.Overlaps(position.x, position.z, bodyRadius,
           feet + stepUpHeight + StepEpsilon, feet + bodyHeight, _startOverlaps)) return false;
   if ((_heightField != null || _terrainSampler != null) && maxSlopeDegrees < 89.9f &&
       !SlopePasses(position.x, position.z) && !ColliderSupportPasses(position.x, position.z)) return false;
   ```
6. `ColliderSupportPasses(x,z)` — `SampleBaseGround` + `!float.IsNaN(SampleColliderGround(...))`.
7. В `Move` при сборе стартовых пересечений передать `FeetY + stepUpHeight + StepEpsilon, FeetY + bodyHeight`.
8. В `SampleColliderGround`: `currentSupport = FeetY; maxStepUp = currentSupport + stepUpHeight + StepEpsilon;`
9. `SlopePasses` — через `_heightField != null ? _heightField.SampleSlopeDegrees : _terrainSampler.SampleSlopeDegrees`.
10. `HasGroundSource`, `Teleport`, `ApplyVertical` — учитывать `_terrainSampler`.

- [ ] **Step 4: Прогнать тесты**

Run: `run_tests` (EditMode).
Expected: все `BaseMoveTests` и `BaseMoveGroundColliderTests` зелёные.

- [ ] **Step 5: Коммит (если дифф чистый)**

```bash
git add Assets/Scripts/Movement/BaseMove.cs Assets/Tests/EditMode/BaseMoveTests.cs
git commit -m "feat(movement): высота препятствий, шаг на верх и уклон по опоре"
```

---

## Task 3: Реальные высоты в растительности и у алтаря

**Files:**
- Modify: `Assets/Scripts/World/Vegetation/VegetationSpawner.cs:110,396`
- Modify: `Assets/Scripts/Cultivation/Runtime/Altar.cs:64`

**Interfaces:**
- Consumes: Task 1 (`AddCircle(owner,x,z,radius,baseY,height)`).
- Produces: ничего нового.

- [ ] **Step 1: Прогнать `StaticObstacleMapTests` перед изменением**

Run: `run_tests` (EditMode). Expected: PASS (фиксируем базу).

- [ ] **Step 2: Реализовать**

`VegetationSpawner`:
- поле `private HeightField _heightField;`
- в `Initialize(...)` сохранить `_heightField = height;`
- в `RegisterChunkObstacles` заменить `AddCircle` на:
  ```csharp
  if (_heightField != null)
      _obstacles.AddCircle(owner, worldX, worldZ, worldRadius,
          _heightField.SampleHeight(worldX, worldZ), worldHeight);
  else
      _obstacles.AddCircle(owner, worldX, worldZ, worldRadius);
  ```

`Altar.Start`: `obstacleMap.AddCircle(obstacleOwner, transform.position.x, transform.position.z, obstacleRadius, transform.position.y, 2f);`

- [ ] **Step 3: Проверить компиляцию и тесты**

Run: `run_tests` (EditMode). Expected: PASS; в консоли нет ошибок про `AddCircle`.

- [ ] **Step 4: Коммит**

```bash
git add Assets/Scripts/World/Vegetation/VegetationSpawner.cs Assets/Scripts/Cultivation/Runtime/Altar.cs
git commit -m "feat(world): растительность и алтарь регистрируются с реальной высотой"
```

---

## Task 4: `AddObjectPoiMarker` — подземное, декор, порог высоты

**Files:**
- Modify: `Assets/Scripts/World/POI/AddObjectPoiMarker.cs`
- Test: `Assets/Tests/EditMode/PoiObstacleRegistrationTests.cs`

**Interfaces:**
- Consumes: Task 1 (`AddBox` с `height`).
- Produces: `RegisterNode(..., float groundY, ...)`; `RegisterBuildingObstacles` без изменения публичной сигнатуры.

- [ ] **Step 1: Написать падающие тесты**

Добавить в `PoiObstacleRegistrationTests.cs`:

```csharp
[Test]
public void RegisterBuilding_SkipsGeometryBelowPlatformGround()
{
    _root = new GameObject("Village");
    _root.transform.position = new Vector3(0f, 10f, 0f);
    AddBlock(_root.transform, new Vector3(0f, 8f, 0f), new Vector3(4f, 3f, 4f));   // верх 9.5
    AddBlock(_root.transform, new Vector3(20f, 11.5f, 0f), new Vector3(4f, 3f, 4f)); // верх 13

    var map = new StaticObstacleMap();
    int owner = AddObjectPoiMarker.RegisterBuildingObstacles(map, _root, 0.9f, 0.3f, 30f, 0.2f);

    Assert.That(owner, Is.GreaterThan(0));
    Assert.That(map.Overlaps(0f, 0f, 0.1f), Is.False, "Подземная часть не блокирует.");
    Assert.That(map.Overlaps(20f, 0f, 0.1f), Is.True, "Наземная часть блокирует.");
}

[Test]
public void RegisterBuilding_SkipsSkyObjects()
{
    _root = new GameObject("Village");
    GameObject moon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
    moon.name = "Moon";
    moon.transform.SetParent(_root.transform, false);
    moon.transform.position = new Vector3(0f, 50f, 0f);
    moon.transform.localScale = new Vector3(20f, 20f, 20f);

    var map = new StaticObstacleMap();
    AddObjectPoiMarker.RegisterBuildingObstacles(map, _root, 0.9f, 0.3f, 30f, 0.2f);

    Assert.That(map.Overlaps(0f, 0f, 0.1f), Is.False, "Луна не должна быть препятствием.");
}
```

- [ ] **Step 2: Убедиться, что тесты падают**

Run: `run_tests` (EditMode). Expected: `RegisterBuilding_SkipsGeometryBelowPlatformGround` падает (подземный блок блокирует), `..._SkipsSkyObjects` падает.

- [ ] **Step 3: Реализовать**

- `minObstacleHeight` по умолчанию `0.2f`.
- В `IsNonBlockingDecor` добавить `moon`, `sun`, `stars`, `skybox`.
- `RegisterBuildingObstacles`: `float groundY = building.transform.position.y;` и передать в `RegisterNode`.
- `RegisterNode` (новый параметр `float groundY`):
  ```csharp
  if (ownRenderer != null && ownRenderer.bounds.size.sqrMagnitude > 1e-6f)
  {
      Bounds bounds = ownRenderer.bounds;
      bool tooLarge = bounds.size.x > maxExtent || bounds.size.z > maxExtent;
      bool buried = bounds.max.y <= groundY + 0.05f;
      if (!buried && !tooLarge && bounds.size.y >= minHeight) { ... map.AddBox(...) ... }
  }
  ```
  Детей обходить всегда (не `return`), как сейчас.

- [ ] **Step 4: Прогнать тесты**

Run: `run_tests` (EditMode).
Expected: `PoiObstacleRegistrationTests` зелёные, старые тесты тоже.

- [ ] **Step 5: Коммит (если дифф чистый)**

```bash
git add Assets/Scripts/World/POI/AddObjectPoiMarker.cs Assets/Tests/EditMode/PoiObstacleRegistrationTests.cs
git commit -m "feat(world): подземная и небесная геометрия POI не блокирует движение"
```

---

## Task 5: Синхронизация документации

**Files:**
- Modify: `Assets/PROJECT_CONTEXT.md`

- [ ] **Step 1: Исправить устаревшее в §4.20**

Заменить абзац «Известные ограничения M9» (`:2270-2277`) на актуальное:

- движение ведёт `BaseMove` (не `GroundWalker`), `NavMeshAgent` выключен;
- прыжок и уворот работают без NavMesh; прыжок — анимационное `VerticalOffset`;
- статика — `StaticObstacleMap`, растительность и постройки блокируют (не «проходит сквозь всё»);
- полёт не реализован.

Отметить, что `GroundWalker` — легаси и на игроке не висит (не удалять без отдельного решения).

- [ ] **Step 2: Добавить §4.21 «3D-препятствия и опора»**

Коротко: `Bottom/Top`; блокировка `Top > ступни + 0.6` и `Bottom < макушки`; верх в пределах шага — опора; подземное пропускается; коллайдер-опора переопределяет уклон рельефа; `StairCollider` — пример; известные ограничения (AABB-пандус без коллайдера не описывается; утечка POI-построек и сценовое содержимое префабов — отдельная задача).

- [ ] **Step 3: Проверить отсутствие противоречий**

Run: `rg -n "AgentReady|проходит сквозь всё|GroundWalker \(M9\)" Assets/PROJECT_CONTEXT.md`
Expected: нет строк, утверждающих, что прыжок/уворот требуют NavMesh или что игрок проходит сквозь всё; упоминание `GroundWalker` — только как легаси.

- [ ] **Step 4: Коммит**

```bash
git add Assets/PROJECT_CONTEXT.md
git commit -m "docs(world): синхронизация описания движения и 3D-препятствий"
```

---

## Финальная проверка

- [ ] `git status --short` — только ожидаемые файлы; чужие правки не откатывались.
- [ ] `run_tests` (EditMode) — все тесты зелёные (включая `BaseMoveGroundColliderTests`, `RoadCorridorIndexTests`, `StaticObstacleMapTests`, `PoiObstacleRegistrationTests`).
- [ ] `read_console` — без новых ошибок и предупреждений.
- [ ] Play mode, `AutoMap`: подойти к POI, зайти на низкую плиту/надгробие, подняться по `StairCollider` <45°, перепрыгнуть забор 1 м, упереться в стену >0.6 м, пройти под аркой. Записать, что не сработало.

### Если Unity открыт — тесты через MCP

1. Открыть проект `DarkCrossoardOfDesteny` (Unity 6000.2.10f1).
2. `read_console` — дождаться окончания компиляции.
3. `run_tests` с `testPlatform: "EditMode"`, затем `get_test_job` до завершения.

### Если Unity закрыт — batchmode

```powershell
& "D:\.Programm\Unity Hub\6000.2.10f1\Editor\Unity.exe" -batchmode -nographics `
  -projectPath "D:\.Programm\UnitySave\DarkCrossoardOfDesteny" `
  -runTests -testPlatform EditMode `
  -testResults "C:\Users\Overlord\AppData\Local\Temp\opencode\editmode-results.xml" `
  -logFile "C:\Users\Overlord\AppData\Local\Temp\opencode\editmode.log" -quit
```

Запускать в фоне (5–15 минут). Успех: в `editmode-results.xml` у `test-run` `result="Passed"` и `failed="0"`.
