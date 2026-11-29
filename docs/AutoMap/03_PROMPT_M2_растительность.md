# M2 — растительность: Burst-расстановка + GPU instancing

> Скопировать целиком в новый чат DeepSeek с доступом к проекту. M1 работает и проверен.

---

Прочитай `Assets/PROJECT_CONTEXT.md`. M1 работает: чанки генерируются, стримятся, швов нет.
Задача M2: **растительность** — расстановка и рендер без GameObject на каждое дерево.

## Реализовать

| Файл | Что именно |
|---|---|
| `Config/VegetationConfig.cs` | Все поля, `PrefabWithWeight`, валидация дублей префабов |
| `Config/BiomeConfig.cs` | Дописать: `vegetation[]`, `densityPerChunk`, `minSlopeForTrees`, `maxSlopeForRocks`, `minScale`/`maxScale`, `poiAvoidanceRadius`, `roadAvoidanceRadius`, `waterAvoidanceBand` |
| `Vegetation/VegetationRegistry.cs` | Полностью: префаб → (Mesh, Material, submeshIndex), проверка `enableInstancing`, `ValidateInstancing()` с warning |
| `Vegetation/VegetationSpawner.cs` | Полностью: Burst-джоб расстановки + `Graphics.RenderMeshInstanced` |
| `Vegetation/VegetationTypes.cs` | Новый файл: `struct InstanceData { float3 Position; quaternion Rotation; float3 Scale; int PrefabIndex; }`, `struct VegetationParams` для джоба |
| `World/ChunkManager.cs` | Дописать вызов `VegetationSpawner.BuildInstances(data)` после применения чанка и `ReleaseInstances(coord)` при выгрузке |
| `Debug/WorldDebugHUD.cs` | Дописать: количество инстансов, потраченное время на расстановку |

## Требования к расстановке

- **Детерминизм обязателен.** Дважды сгенерированный чанк → те же позиции, повороты, масштабы.
  PRNG в Burst-джобе: свой xorshift/PCG прямо в джобе (`Rng` из `Core/Rng.cs`, `[BurstCompile]`-совместимый,
  никаких `System.Random` — он не Burst-совместим и не детерминирован по версии рантайма).
- Кандидаты: сетка плотности внутри чанка. Например, плотность 0.35 на м² при 4096 м² → слишком много;
  бери шаг сетки кандидатов так, чтобы количество кандидатов = `densityPerChunk × biomeWeight × K`,
  где `K` — настраиваемый множитель (по умолчанию 3): кандидатов больше, чем финальных объектов,
  отсев на правилах. Число финальных объектов на чанк — 40…120 суммарно по всем биомам (не 10 000).
- Для каждого кандидата:
  1. высота `h = heights[z * (size+1) + x]` из `ChunkData` (не raycast, не `HeightField` — быстрее);
  2. если `h < waterLevel + waterAvoidanceBand` → отсев (вода);
  3. склон: `slopeDeg` из соседних высот (`atan2(dy, 1.0)` по 4 соседям, берём максимум).
     Дерево → `slopeDeg <= minSlopeForTrees` (обычно 25°); камень → `slopeDeg >= maxSlopeForRocks` (обычно 15°)
     либо без ограничения, если это поле в конфиге = 0;
  4. расстояние до POI ≥ `poiAvoidanceRadius` и до дороги ≥ `roadAvoidanceRadius`
     (на M2 дорог ещё нет — используй пустой список и оставь хук `IVegetationExclusion` / `Func<float,float,bool>`,
     который в M4 подключится к `RoadNetwork`. Не выдумывай сложную абстракцию: один делегат-предикат);
  5. вес биома в точке > 0 → вероятность выбора префаба пропорциональна `PrefabWithWeight.weight × biomeWeight`;
  6. масштаб — равномерно из `[minScale, maxScale]`, поворот — только вокруг Y (0..360°).
- Позиция Y: **высота террейна ровно** (`h`), без смещения. Смещение (если нужно) — поле в `VegetationConfig`.

## Burst-джоб — здесь он оправдан

- `[BurstCompile] struct VegetationPlacementJob : IJobParallelFor`.
- Вход (все `[ReadOnly]` `NativeArray`): высоты чанка, веса биомов, параметры биомов (плоский массив),
  таблица префабов (плоский массив `weight, minScale, maxScale, biomeMask`).
- Выход: `NativeArray<InstanceData>` (по одной на префаб — либо один массив с фиксированной ёмкостью
  на префаб, либо `NativeList<InstanceData>.ParallelWriter`; **выбери и обоснуй**, важна детерминированность
  порядка: если используешь `ParallelWriter`, порядок нестабилен — тогда сортируй по индексу кандидата
  либо пиши в массив по индексу кандидата с подсчётом).
- Помни: `FastNoiseLite` в джобе **не использовать** (он не потокобезопасен и не Burst-совместим).
  Всё, что нужно, уже в `ChunkData`.
- `Allocator.TempJob` для временных, `Allocator.Persistent` для долгоживущих; `Dispose()` обязателен
  в `finally`, иначе утечка нативная и чек-лист провалится.
- `JobHandle.Complete()` — только перед использованием данных (в конце `BuildInstances`), не в `Update` каждый кадр.

## Рендер

- `Graphics.RenderMeshInstanced(in RenderParams rparams, Mesh mesh, int submeshIndex, NativeArray<Matrix4x4> matrices)`
  — Unity 6 API. `Graphics.DrawMeshInstanced` (лимит 1023) **не использовать**.
- `RenderParams` кэшируется: `new RenderParams(material) { worldBounds = ..., shadowCastingMode, receiveShadows, layer }`.
- `worldBounds` — **bounds всего набора инстансов чанка**, иначе Unity отсечёт всё по неправильному объёму.
- Матрицы собираются в `NativeArray<Matrix4x4>` (`Allocator.Persistent`) один раз при построении чанка,
  не каждый кадр. `RenderMeshInstanced` вызывается в `LateUpdate` для видимых чанков.
- Один префаб = один Mesh + один Material + один массив матриц. Префабы с несколькими материалами
  (несколько submesh) — либо поддержать (`submeshIndex`), либо явно предупредить в логе и взять submesh 0.
- `material.enableInstancing == false` → `Debug.LogWarning($"Материал {mat.name} не поддерживает instancing (префаб {prefab.name})")`
  один раз на материал, не каждый кадр.
- Коллайдеры: `WorldConfig.vegetationColliders` (по умолчанию `false`). Если `true` — `MeshCollider`
  или `BoxCollider` только для деревьев, и только в радиусе `colliderRadius` от игрока. Это дорого.

## Производительность

- `ProfilerMarker` на `VegetationSpawner.BuildInstances` и `VegetationSpawner.RenderAll`.
- Цель: < 1.5 мс на расстановку чанка (джоб, в фоне) и < 0.3 мс в main thread на подготовку к рендеру.
- Память: при выгрузке чанка освобождать `NativeArray<Matrix4x4>` (`Dispose`) и убирать чанк из списка рендера.
  Утечка нативных аллокаций видна в Profiler → должна быть нулевой.
- Никаких `GameObject` на дерево/камень. Никаких `MaterialPropertyBlock` в цикле по объектам.

## Что НЕ делать

- AI, здоровье, дроп с деревьев.
- LOD-систему (для low-poly не нужна).
- Собственный frustum culling (Unity делает его по `worldBounds`).
- Траву отдельной системой (это часть растительности, просто мелкий префаб с большей плотностью).

## Бюджет

500–800 строк. Если не влезаешь — СТОП, скажи «разбить на M2a (расстановка) и M2b (рендер и пул)».

## Чек-лист самопроверки

```
[ ] EditMode-тест: дважды BuildInstances для чанка (5,7) seed=42 → идентичные InstanceData (все поля)
[ ] ни одного GameObject на дерево/камень (проверить в Hierarchy после запуска)
[ ] enableInstancing проверяется, warning печатается один раз на материал
[ ] нет деревьев на воде и на склонах > minSlopeForTrees
[ ] нет деревьев в радиусе poiAvoidanceRadius от POI
[ ] плотность: 40…120 объектов на чанк (укажи фактические цифры по каждому биому)
[ ] Profiler: VegetationSpawner < 1.5 мс в фоне, main thread < 0.3 мс
[ ] нативные аллокации освобождаются: после выгрузки 20 чанков память возвращается к базовой
[ ] ни одного // TODO, отложенное — NotImplementedException("M[4a]") и т.п.
[ ] консоль чистая
```

## Формат ответа

1. Файлы + строки + итог.
2. Код джоба целиком (это ядро milestone).
3. Фактические цифры плотности по биомам (таблица).
4. Как проверял детерминизм.
5. Чек-лист с отметками.
6. Что не влезло.
