# План реализации: кинематика движения на коллайдерах

> **Для агентных воркеров:** ОБЯЗАТЕЛЬНЫЙ ПОД-СКИЛЛ: используйте superpowers:subagent-driven-development (рекомендуется) или superpowers:executing-plans для выполнения этого плана задача за задачей. Шаги используют чекбоксы (`- [ ]`) для отслеживания.

**Цель:** Сделать движение игрока/врагов надёжной кинематикой, используя реальные примитивные коллайдеры как источник истины для блокировки/опоры, исправить залипание в углах и рассинхрон разрушаемости без перехода на Rigidbody-локомоцию.

**Архитектура:** Переработать `BaseMove` так, чтобы горизонтальное движение и grounding решались через Unity Physics-запросы (примитивные коллайдеры, non-alloc) с проскальзыванием по нормали контакта и явными правилами step/slope. Сохранить публичный API `BaseMove` стабильным, чтобы `PlayerController` и `EnemyCombatAI` продолжили работать. Убрать `StaticObstacleMap` из пути движения; спавнеры мира должны гарантировать наличие примитивных коллайдеров, чтобы разрушение естественно освобождало путь.

**Технологический стек:** Unity C#, Unity Physics (`Physics` cast/overlap-запросы), NUnit/Unity TestTools EditMode тесты.

**Спек:** `docs/superpowers/specs/2026-12-08-movement-collider-kinematics-design.md`

## Глобальные ограничения

- Только кинематическое движение; **не** использовать Rigidbody-локомоцию/силы для перемещения персонажей.
- Только примитивные коллайдеры для препятствий движения (`BoxCollider`/`SphereCollider`/`CapsuleCollider`); без `MeshCollider` для этой системы.
- Коллайдеры всегда включены; без переключения по близости игрока.
- Сохранить стабильным публичный API `BaseMove`: `Radius`, `Height`, `IsGrounded`, `HasGroundSource`, `Velocity`, `MovementEnabled`, `VerticalOffset`, `Move(Vector3,float)`, `Teleport(Vector3,Quaternion)`, `ApplyVerticalNow()`.
- Никаких аллокаций в горячем пути движения на кадр (использовать `NonAlloc` Physics-запросы / заранее выделенные буферы).
- Игнорировать триггеры и собственные коллайдеры; никогда не блокироваться о тела движения `Player`/`Enemy`/`CameraOccluder`, кроме явно intended случаев.
- Разрушаемость основана на жизненном цикле коллайдера/объекта (уничтоженный коллайдер/объект = проходимо).

## Фокус ревью

- Диагональное движение в стену/угол: ожидается скольжение вдоль контакта и продолжение движения, а не залипание (регрессия на axis-only fallback).
- Уничтоженный/удалённый препятствие с коллайдером: ожидается немедленная проходимость без «залипшего» состояния блокировки.
- Ступенька/уступ чуть выше `stepUpHeight`: ожидается блокировка; чуть ниже: ожидается подъём (регрессия off-by-one / feet-Y).
- Крутой склон коллайдера/террейна: ожидается блокировка движения, но не застревание внутри валидной опоры (конфликт slope/support).
- Триггер или собственный коллайдер в результатах запроса: ожидается игнор, без самоблокировки/джиттера.

---

## Task 1: Зафиксировать поведение блокировки коллайдерами тестами

**Файлы:**
- Изменить: `Assets/Tests/EditMode/BaseMoveTests.cs`
- Изменить: `Assets/Tests/EditMode/BaseMoveGroundColliderTests.cs`
- Тест: `Assets/Tests/EditMode/BaseMoveTests.cs`
- Тест: `Assets/Tests/EditMode/BaseMoveGroundColliderTests.cs`

**Интерфейсы:**
- Потребляет: существующий `BaseMove.Configure(HeightField, StaticObstacleMap)` (compat на время миграции) или новый overload из Задачи 2; `BaseMove.Move(Vector3,float)`; `BaseMove.ApplyVerticalNow()`.
- Производит: тесты, которые определяют контракт блокировки/скольжения на коллайдерах (без настройки препятствий через `StaticObstacleMap`).

- [ ] **Шаг 1: Написать падающие/обновлённые тесты**

Обновить setup `BaseMoveTests`, чтобы конфигурировать движение без блокировки через obstacle-map (`_mover.Configure(null, null);` или новый `Configure(null)`). Заменить кейсы с препятствиями из map на примитивные коллайдеры (использовать `GameObject.CreatePrimitive(PrimitiveType.Cube/Sphere)`, выставить transform/scale, вызвать `Physics.SyncTransforms()`; очистить в `TearDown`). Сохранить intent/assertions для:
- `Move_OnClearPath_TravelsFullDistance` (без изменений).
- `Move_StopsBeforeStaticObstacle` -> переименовать в `Move_StopsBeforeColliderObstacle` (примитив на пути блокирует).
- `Move_LongStep_DoesNotTunnelThroughThinObstacle` (тонкий коллайдер).
- `Move_StartInsideLargeBox_StillBlockedByTree` -> `Move_StartInsideBlockingCollider_StillResolvesBySlidingOut` только если политика overlap сохранена; иначе заменить на `Move_SlidesAlongWallNormal_NotAxisOnly` (диагональ в стену должна давать прогресс по X и Z по normal-slide, без залипания в углу).
- `Move_WhenDisabled_DoesNothing`, `VerticalOffset_IsAppliedToTransform` без изменений.
- `Move_StepsOntoLowObstacle_AndStandsOnIt` / `Move_StopsAtObstacleTallerThanStep` / `Move_Airborne_CrossesLowFence` / `Move_DoesNotSinkIntoBuriedObstacle` использовать коллайдеры (и map = null) где нужно.
- Тесты steep-terrain оставить с `ConfigureTerrainForTests(new SteepTerrain(), null)`.
Добавить:
```csharp
[Test]
public void Move_DiagonalIntoWall_SlidesAlongWall()
{
    GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
    wall.transform.position = new Vector3(-3f, 0f, 2f);
    wall.transform.localScale = new Vector3(1f, 2f, 6f);
    Physics.SyncTransforms();

    _mover.Move(new Vector3(1f, 0f, 1f), 3f);

    Object.DestroyImmediate(wall);
    Assert.That(_go.transform.position.x, Is.GreaterThan(-4.2f));
    Assert.That(_go.transform.position.z, Is.GreaterThan(0.5f), "Should slide along wall, not stick on corner.");
}
```

- [ ] **Шаг 2: Запустить тесты и убедиться, что они падают до рефактора**

Запуск: Unity EditMode тесты с фильтром `BaseMoveTests`.
Ожидание: FAIL (текущий `BaseMove` блокирует через `StaticObstacleMap`, а не через коллайдеры-препятствия).

- [ ] **Шаг 3: Подправить GroundCollider тесты только там, где изменился контракт**

Сохранить intent `BaseMoveGroundColliderTests`. Убедиться, что setup использует `Configure(null, null)`/новый overload. Ослаблять ожидания только если это действительно требует unified ground pass; не смягчать без причины.

- [ ] **Шаг 4: Запустить ground-тесты**

Запуск: Unity EditMode тесты с фильтром `BaseMoveGroundColliderTests`.
Ожидание: PASS до горизонтального рефактора (ground уже использует коллайдеры), если только не поменялась сигнатура setup.

- [ ] **Шаг 5: Коммит**

```bash
git add Assets/Tests/EditMode/BaseMoveTests.cs Assets/Tests/EditMode/BaseMoveGroundColliderTests.cs
git commit -m "test: define collider-based BaseMove movement behavior"
```

## Task 2: Переработать горизонтальную блокировку BaseMove на collider queries + normal slide

**Файлы:**
- Изменить: `Assets/Scripts/Movement/BaseMove.cs`
- Тест: `Assets/Tests/EditMode/BaseMoveTests.cs`

**Интерфейсы:**
- Потребляет: существующие сериализованные поля (`bodyRadius`, `bodyHeight`, `fitBodyToCollider`, `snapToGround`, `maxSlopeDegrees`, `sampleColliderGround`, `groundProbeHeight`, `groundMask`, `sweepStep`, `stepUpHeight`); Unity Physics.
- Производит: `BaseMove.Move` блокирует/скользит через collider queries; `Configure(HeightField)` (новый) и `Configure(HeightField, StaticObstacleMap)` (compat, игнорирует map); `ConfigureTerrainForTests(ITerrainSampler)` продолжает работать (игнорировать map param или добавить overload).

- [ ] **Шаг 1: Написать падающие тесты на игнор триггера/себя и разблокировку после уничтожения коллайдера**

Добавить в `BaseMoveTests`:
```csharp
[Test]
public void Move_IgnoresTriggerCollider()
{
    GameObject trigger = GameObject.CreatePrimitive(PrimitiveType.Cube);
    trigger.GetComponent<Collider>().isTrigger = true;
    trigger.transform.position = new Vector3(-3f, 0f, 0f);
    trigger.transform.localScale = new Vector3(1f, 2f, 2f);
    Physics.SyncTransforms();

    float moved = _mover.Move(Vector3.right, 2f);

    Object.DestroyImmediate(trigger);
    Assert.That(moved, Is.EqualTo(2f).Within(0.05f));
}

[Test]
public void Move_AfterObstacleDestroyed_PathBecomesPassable()
{
    GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
    wall.transform.position = new Vector3(-3f, 0f, 0f);
    wall.transform.localScale = new Vector3(1f, 2f, 2f);
    Physics.SyncTransforms();

    float blocked = _mover.Move(Vector3.right, 2f);
    Object.DestroyImmediate(wall);
    Physics.SyncTransforms();
    float movedAfter = _mover.Move(Vector3.right, 2f);

    Assert.That(blocked, Is.LessThan(1.0f));
    Assert.That(movedAfter, Is.GreaterThan(1.5f), "Destroyed collider must not leave stale blocking.");
}
```
Запуск: Unity EditMode тесты с фильтром `Move_IgnoresTriggerCollider|Move_AfterObstacleDestroyed_PathBecomesPassable`. Ожидание: FAIL/pending до тех пор, пока Task 2 не перейдёт на живые коллайдеры.

- [ ] **Шаг 2: Реализовать минимальный рефактор блокировки/скольжения**

В `BaseMove.cs`:
- Добавить сериализованный `LayerMask obstacleMask = ~0` (или переиспользовать `groundMask` только если семантика остаётся ясной; предпочтительно отдельный `obstacleMask` с дефолтом `~0`).
- Добавить заранее выделенные буферы (`Collider[]`, `RaycastHit[]`) и использовать non-allocation запросы.
- Заменить проверки overlap через `StaticObstacleMap` в движении на capsule/cast запросы. Методы уровня сигнатуры, которые нужно ввести:
  - `private bool HasBlocking(Vector3 position)` (overlap/penetration проверка капсулы на уровне feet/top).
  - `private bool TrySlide(Vector3 position, Vector3 direction, float step, out Vector3 nextPosition, out Vector3 nextDirection)` (cast, вычисление направления slide из hit.normal, спроецированной на XZ).
- Сохранить структуру sweep-цикла `Move`, но использовать `HasBlocking`/результат slide вместо `Passable` + axis-only slide.
- Оставить поле/Configure overload для `StaticObstacleMap` только как compatibility shim при необходимости; не использовать его для блокировки.

- [ ] **Шаг 3: Запустить фокусные тесты**

Запуск: Unity EditMode тесты с фильтром `BaseMoveTests`.
Ожидание: PASS для обновлённых movement-тестов.

- [ ] **Шаг 4: Запустить ground collider тесты**

Запуск: Unity EditMode тесты с фильтром `BaseMoveGroundColliderTests`.
Ожидание: PASS.

- [ ] **Шаг 5: Коммит**

```bash
git add Assets/Scripts/Movement/BaseMove.cs Assets/Tests/EditMode/BaseMoveTests.cs
git commit -m "refactor: use collider queries for BaseMove blocking"
```

## Task 3: Унифицировать проход ground/step/slope

**Файлы:**
- Изменить: `Assets/Scripts/Movement/BaseMove.cs`
- Тест: `Assets/Tests/EditMode/BaseMoveGroundColliderTests.cs`
- Тест: `Assets/Tests/EditMode/BaseMoveTests.cs`

**Интерфейсы:**
- Потребляет: `maxSlopeDegrees`, `stepUpHeight`, `groundMask`, collider queries.
- Производит: стабильное решение `SampleGround`/support, используемое и движением, и вертикальным snap.

- [ ] **Шаг 1: Добавить/уточнить edge-тест для slope/step**

Добавить тест, подтверждающий, что крутой terrain по-прежнему проходим, когда walkable primitive collider даёт опору (сохранить существующий intent), и тест, что trigger-ground игнорируется:
```csharp
[Test]
public void Move_IgnoresTriggerGround()
{
    _go.transform.position = new Vector3(-2f, 0f, 0f);
    GameObject triggerFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
    triggerFloor.GetComponent<Collider>().isTrigger = true;
    triggerFloor.transform.position = new Vector3(-2f, -0.5f, 0f);
    triggerFloor.transform.localScale = new Vector3(10f, 1f, 10f);
    Physics.SyncTransforms();

    _mover.ApplyVerticalNow();

    Object.DestroyImmediate(triggerFloor);
    Assert.That(_go.transform.position.y, Is.EqualTo(0f).Within(0.05f));
}
```

- [ ] **Шаг 2: Запустить тест и проверить поведение**

Запуск: Unity EditMode тесты с фильтром `Move_IgnoresTriggerGround` (или весь GroundCollider suite).
Ожидание: FAIL, если триггеры сейчас считаются ground.

- [ ] **Шаг 3: Реализовать единый ground pass**

В `BaseMove.cs`: сделать выбор ground одним путём collider query с `QueryTriggerInteraction.Ignore`, лимитом slope и лимитом step; оставить HeightField/Terrain sampling как источник base ground; оставить `SlopePasses` только там, где он ещё нужен для terrain-only slope, но не позволять obstacle-map контролировать support. Сохранить отсутствие аллокаций.

- [ ] **Шаг 4: Запустить тесты**

Запуск: Unity EditMode тесты с фильтром `BaseMoveGroundColliderTests` и `BaseMoveTests`.
Ожидание: PASS.

- [ ] **Шаг 5: Коммит**

```bash
git add Assets/Scripts/Movement/BaseMove.cs Assets/Tests/EditMode/BaseMoveGroundColliderTests.cs Assets/Tests/EditMode/BaseMoveTests.cs
git commit -m "refactor: unify BaseMove ground and step handling"
```

## Task 4: Сделать препятствия мира реальными примитивными коллайдерами (разрушаемость через lifecycle)

**Файлы:**
- Изменить: `Assets/Scripts/World/Vegetation/VegetationSpawner.cs`
- Изменить: `Assets/Scripts/World/POI/AddObjectPoiMarker.cs`
- Изменить: `Assets/Scripts/World/Movement/StaticObstacleLifetime.cs` (только если всё ещё нужен; иначе оставить с deprecation note)
- Тест/проверка: Play Mode/ручная проверка сцены

**Интерфейсы:**
- Потребляет: заспавненные prefab instances; существующие данные POI/vegetation.
- Производит: заспавненные препятствия, которые блокируют движение через коллайдеры; без зависимости от `StaticObstacleMap` для корректности блокировки.

- [ ] **Шаг 1: Обеспечить наличие коллайдера в vegetation spawner**

В `VegetationSpawner.cs`, при регистрации/создании заспавненного instance: убедиться, что примитивный коллайдер существует (предпочесть существующий). Если отсутствует — добавить `CapsuleCollider` или `BoxCollider`, размеренный по renderer bounds/local scale (без `MeshCollider`). Оставить коллайдер включённым (always on). Оставить существующую регистрацию в StaticObstacleMap только за временным compatibility flag, если нужно; путь по умолчанию должен работать без неё.

- [ ] **Шаг 2: Обеспечить наличие коллайдера в POI marker**

В `AddObjectPoiMarker.cs` убедиться, что размещённое здание/prop имеет примитивный коллайдер(ы) (существующие примитивные коллайдеры допустимы; MeshCollider не добавлять). Убрать/bypass регистрацию в obstacle-map как authority для движения.

- [ ] **Шаг 3: Проверить путь разрушаемости**

Ручная проверка в Play Mode:
- Разместить/заспавнить разрушаемое препятствие с примитивным коллайдером.
- Убедиться, что mover блокируется.
- Уничтожить объект.
- Убедиться, что тот же путь сразу стал проходимым.

- [ ] **Шаг 4: Запустить EditMode регрессионные тесты**

Запуск: Unity EditMode тесты с фильтром `BaseMove`.
Ожидание: PASS.

- [ ] **Шаг 5: Коммит**

```bash
git add Assets/Scripts/World/Vegetation/VegetationSpawner.cs Assets/Scripts/World/POI/AddObjectPoiMarker.cs Assets/Scripts/World/Movement/StaticObstacleLifetime.cs
git commit -m "feat: ensure world obstacles use primitive colliders"
```

## Task 5: Убрать зависимость пути движения от StaticObstacleMap

**Файлы:**
- Изменить: `Assets/Scripts/Movement/BaseMove.cs`
- Изменить: `Assets/Scripts/World/Core/WorldBootstrap.cs` (только если нужно)
- Изменить: `Assets/Scripts/World/Movement/StaticObstacleMap.cs` (deprecate или оставить неиспользуемым; не ломать существующие тесты)
- Тест: `Assets/Tests/EditMode/StaticObstacleMapTests.cs`

**Интерфейсы:**
- Потребляет: существующий API map.
- Производит: ни один путь кода движения не зависит от `StaticObstacleMap`; тесты map по-прежнему проходят, если класс сохранён.

- [ ] **Шаг 1: Удалить мёртвое использование в движении**

Удалить/вывести из использования `_obstacles`, `_startOverlaps`, map-based Passable/Support код из `BaseMove` после зелёных Task 2/3. Оставить compat constructor/config overloads только если на них есть ссылки; пометить `[Obsolete]` с сообщением о collider-based movement.

- [ ] **Шаг 2: Запустить тесты StaticObstacleMap**

Запуск: Unity EditMode тесты с фильтром `StaticObstacleMapTests`.
Ожидание: PASS (класс сохранён, даже если больше не используется движением).

- [ ] **Шаг 3: Запустить все movement-related EditMode тесты**

Запуск: Unity EditMode тесты с фильтром `BaseMove|StaticObstacleMap`.
Ожидание: PASS.

- [ ] **Шаг 4: Ручной gameplay smoke**

В Play Mode проверить:
- игрок двигается, скользит вдоль стен/углов, нет невидимых блокировок из-за отсутствующих записей в map;
- враг преследует/возвращается без постоянного залипания;
- прыжок/vertical offset всё ещё работают;
- уничтоженное препятствие сразу становится проходимым.

- [ ] **Шаг 5: Коммит**

```bash
git add Assets/Scripts/Movement/BaseMove.cs Assets/Scripts/World/Core/WorldBootstrap.cs Assets/Scripts/World/Movement/StaticObstacleMap.cs
git commit -m "chore: remove StaticObstacleMap from movement path"
```

## Примечания для выполнения

- Unity EditMode тесты можно запускать в Unity Test Runner (EditMode) по фильтру; batchmode-команда зависит от локальной установки Unity Editor. Если используется batchmode, запускать из корня проекта с `-runTests -testPlatform EditMode -testFilter <Name>`.
- При редактировании тестов, создающих примитивы, всегда вызывать `Physics.SyncTransforms()` перед movement/assertions и `Object.DestroyImmediate` в cleanup.
- Не добавлять MeshCollider. Предпочитать Box/Sphere/Capsule коллайдеры, размеренные под визуальные bounds.
