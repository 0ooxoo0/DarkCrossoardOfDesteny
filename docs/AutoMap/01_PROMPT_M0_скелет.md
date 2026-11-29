# M0 — скелет архитектуры (без реализации)

> Скопировать целиком в новый чат DeepSeek с доступом к проекту.

---

Прочитай `Assets/PROJECT_CONTEXT.md` — это единственный источник правды по архитектуре.
Дополнительно изучи существующую структуру проекта: `Assets/Scripts/World/DarkCrossroad.World.asmdef`,
`Assets/Scripts/ThirdParty/` (там вендорены FastNoiseLite и DelaunatorSharp — их НЕ трогать и НЕ переписывать).

## Задача M0

Создать **скелет всей системы — без реализации**. Цель: проверить архитектуру до того,
как будет написана логика. В конце я сам проверю зависимости и только потом дам M1.

Для каждого файла ниже создать `.cs`:
- правильные `using` (только те, что реально нужны);
- `namespace DarkCrossroad.World`;
- `public` сигнатуры полей/свойств/методов, тела — пустые или `throw new NotImplementedException("M[номер]")`;
- атрибуты `[Header]`, `[Tooltip]`, `[Range]`, `[SerializeField] private` где применимо;
- XML-док одной строкой над каждым `public`/`protected` членом (по-русски);
- кодировка **UTF-8 без BOM**;
- никаких `// TODO`.

## Файлы

### Core/
- `ChunkCoord.cs` — `struct ChunkCoord : IEquatable<ChunkCoord>`: `int x, z`; `Equals`, `GetHashCode` (свой,
  детерминированный, без `System.HashCode`), `operator ==`, `!=`, `ToString`, `ToWorldOrigin(int chunkSize)`,
  статические `FromWorld(float x, float z, int chunkSize)` (через `FloorDiv`, не через целочисленное деление),
  `Neighbors4`/`Neighbors8` в переданный `List<ChunkCoord>` (без аллокаций).
- `Rng.cs` — `struct Rng`: `Rng(uint state)`, `NextUInt()`, `NextFloat()` [0..1), `Range(int minInclusive, int maxExclusive)`,
  `Range(float, float)`, `NextBool(float probability)`. Плюс статические
  `Hash(int seed, int x, int y, int salt) -> uint`, `FloorDiv(int a, int b) -> int`.
- `ChunkState.cs` — `enum ChunkState { Unloaded, Queued, Generating, Ready, Failed }`.
- `ChunkData.cs` — `class ChunkData` (не struct: массив высот + ссылка на биомы): `ChunkCoord Coord`,
  `float[] Heights` (65×65, row-major, индекс `z * (size+1) + x`), `float[] BiomeWeights` (flattened, `[biomeCount * size+1 * size+1]`
  либо `float[][]` — выбери и обоснуй), `int DominantBiome` в центре, `float MinHeight`, `float MaxHeight`,
  `Bounds Bounds`, `int Version`. **Ни одной ссылки на `UnityEngine.Object`.**
- `NativeMeshData.cs` — обёртка для фоновой генерации меша: `NativeArray<Vertex> Vertices`,
  `NativeArray<ushort> Indices`, `NativeArray<Color32> Colors`, метод `Dispose()`.
  Вершинный формат `Vertex` (`float3 position`, `float3 normal`, `float2 uv`, `Color32 color`)
  с `[StructLayout(LayoutKind.Sequential)]`. `Vertex` живёт в этом же файле (вспомогательный тип).
  **Индекс-буфер обязателен:** `Mesh.SetIndexBufferParams` + `Mesh.SetSubMesh` требуются для подмеша.
  При faceted-генерации индексы последовательные `0..N-1`, формат `IndexFormat.UInt16`
  (24 576 вершин < 65 536 ⇒ 49 КБ вместо 98 КБ). Паттерн строится один раз статически и копируется.
- `MeshBuilder.cs` — `static class`: `BuildTerrainMeshData(ChunkData data, WorldConfig cfg, Mesh.MeshData meshData)`,
  `BuildRoadMeshData(...)`. Faceted: 3 вершины на треугольник, нормаль по грани, UV — мировые координаты.
- `WorldBootstrap.cs` — `MonoBehaviour`: единственная точка входа; поля-ссылки на ChunkManager/
  VegetationSpawner/AnimalSpawner/BuildingSpawner и **конфиги** (`[SerializeField]`);
  plain-классы (`POIManager`, `RoadNetwork`, `HeightField`, `NoiseWrapper`, `ChunkPool`,
  `ChunkStreamingPlanner`, `RoadPathfinder`, `VegetationRegistry`) — обычные `private`-поля,
  создаются в `Awake` через `new`, **не** `[SerializeReference]` (Unity их не сериализует);
  `Awake` — порядок инициализации; `IsReady` свойство.

### Config/ (все — `ScriptableObject`, `[CreateAssetMenu(menuName = "DarkCrossroad/World/...")]`)
- `WorldConfig.cs` — `seed`, `chunkSize` (=64), `viewDistanceChunks` (=5), `unloadHysteresis` (=2),
  `heightScale` (=260, потолок клампа), `waterLevel` (=28),
  **основа:** `noiseFrequency`, `baseHeightAmplitude`, `baseHeightOffset`, `noiseOctaves`, `noiseLacunarity`, `noiseGain`,
  **горы:** `mountainMaskFrequency`, `mountainMaskThreshold`, `mountainMaskRamp`, `mountainFrequency`, `mountainAmplitude`,
  **биомы:** `biomeNoiseFrequency`, `mountainHeightThreshold`, `swampBand`, `mountainHeightDelta`, `swampHeightDelta`,
  `biomeConfigs[]`, `vegetationColliders`, `maxChunksAppliedPerFrame`, `terrainMaterial`, `terrainUvScale`.
- `BiomeConfig.cs` — `id`, `displayName`, `vertexColorGround`, `vertexColorRock`, `mountainScale`, `swampScale`,
  `vegetation[]` (`PrefabWithWeight`), `densityPerChunk`, `minSlopeForTrees`, `maxSlopeForRocks`,
  `roadAvoidanceRadius`, `poiAvoidanceRadius`, `animalPrefabs[]`.
- `POIConfig.cs` — `densityPerChunk`, `minDistance` (=25), `platformSizes[]` (`Vector2Int`), `maxSlopeDegrees`,
  `markerPrefab`, `buildingConfigs[]`, `types[]`; `OnValidate()` с проверкой `max(platformSize) <= chunkSize / 2`.
  **`OnValidate` не бросает исключение.** Реальная валидация: `max(platformSize) <= 32`, иначе `Debug.LogError`
  и `return`. В M0 допустимо пустое тело `private void OnValidate() { }` — тогда валидация появится в M3.
  Бросать `NotImplementedException` из `OnValidate`/`Awake`/`Start` **запрещено**: Unity вызывает
  `OnValidate` сам, исключение = спам в консоли и сломанный инспектор. То же для `WorldConfig.OnValidate`.
- `RoadConfig.cs` — `width` (=4), `material`, `maxSlopeDegrees` (=30), `waterCost` (=50), `slopeCostMultiplier`,
  `forestCostMultiplier`, `maxEdgeLength` (=80), `extraEdgePercent` (=0.2), `uvScale`, `smoothingIterations` (=2).
- `AnimalConfig.cs` — `maxPerChunk`, `despawnDistance`, `spawnRadius`, `biomeAnimalPrefabs[]`.
- `VegetationConfig.cs` — `PrefabWithWeight[] prefabs`, `globalDensityMultiplier`, `castsShadows`, `receiveShadows`;
  структура `PrefabWithWeight { GameObject prefab; float weight; float minScale; float maxScale; }`.

### World/
- `NoiseWrapper.cs` — `class`, НЕ `MonoBehaviour`; `Initialize(WorldConfig cfg)`, `float SampleBaseHeight(float worldX, float worldZ)`,
  `float[] SampleBiomeWeights(float worldX, float worldZ, BiomeConfig[] biomes, float[] into)` (без аллокаций).
- `HeightField.cs` — `class`, НЕ `MonoBehaviour`; `Initialize(WorldConfig, BiomeConfig[])`,
  `BindPOISource(POIManager)` — вызывается ПОСЛЕ `POIManager.Initialize`, до этого flattening выключен
  (см. `PROJECT_CONTEXT.md` §4.5, порядок разрывает цикл `HeightField` ↔ `POIManager`),
  `float SampleHeight(float worldX, float worldZ)` — единственный источник истины о высоте (шум + масштаб биома + flattening),
  `float SampleBaseHeight(float worldX, float worldZ)` — без flattening,
  `float SampleNormalY(float worldX, float worldZ)` (для проверок склона), `float SampleSlopeDegrees(float worldX, float worldZ)`,
  `void BuildChunkCache(ChunkCoord coord, float[] heights)`, `float SampleHeightBilinear(float worldX, float worldZ)` по кэшу.
- `TerrainGenerator.cs` — `class`, НЕ `MonoBehaviour` (иначе его нельзя звать из фона):
  `ChunkData GenerateChunk(ChunkCoord coord, WorldConfig cfg, BiomeConfig[] biomes, POIConfig poiCfg, POIManager poi)`.
- `Chunk.cs` — `MonoBehaviour`: `ChunkCoord Coord`, `ChunkState State`, `ChunkData Data`,
  `void ApplyChunkData(ChunkData data)` (main thread), `void ReleaseTo(ChunkPool pool)`, `MeshCollider` опционально.
- `ChunkPool.cs` — `class` (не MonoBehaviour): `Chunk Get(Transform parent)`, `void Return(Chunk chunk)`,
  `int CountInPool`, `void Prewarm(int count, ...)`; **пул держит и `Mesh`** (не только GameObject).
- `ChunkManager.cs` — `MonoBehaviour`: `Initialize(WorldConfig, BiomeConfig[], POIConfig, POIManager, Transform target)`,
  `Update()` — планирование и применение в пределах бюджета кадра.
- `ChunkStreamingPlanner.cs` — `class`, чистая логика без Unity-зависимостей:
  `void Plan(ChunkCoord player, int loadRadius, int unloadRadius, HashSet<ChunkCoord> loaded,
  List<ChunkCoord> toLoad, List<ChunkCoord> toUnload)`; сортировка по квадрату дистанции; без LINQ.

### POI/
- `POIManager.cs` — `class`, не MonoBehaviour: `Initialize(int seed, POIConfig cfg, HeightField height,
  BiomeConfig[] biomes)`, `void CollectPOIs(ChunkCoord center, int radiusChunks, List<POI> into)`,
  `bool TryGetPOI(long id, out POI poi)`, `bool TryGetPlatformAt(float worldX, float worldZ, out POI poi)`;
  позиции — детерминированный **глобальный** Poisson-disk (не по чанкам).
- `POI.cs` — `struct POI`: `long Id`, `Vector3 Position`, `Vector2Int PlatformSize`, `int BiomeId`, `int TypeId`,
  `float RotationY` (=0, площадки по осям).
- `BuildingSpawner.cs` — `abstract class BuildingSpawner : MonoBehaviour`,
  `public abstract void Spawn(POI poi, BuildingConfig config, Transform parent)`, `public virtual void Despawn(POI poi)`.
- `NullBuildingSpawner.cs` — наследник: ставит маркер-куб из `POIConfig.markerPrefab`, масштаб под `PlatformSize`.
- `BuildingConfig.cs` — `ScriptableObject`: `displayName`, `size` (`Vector2Int`), `prefabToPlaceLater` (nullable), `typeId`.

### Vegetation/
- `VegetationSpawner.cs` — `MonoBehaviour`: `Initialize(WorldConfig, VegetationConfig, BiomeConfig[], HeightField)`,
  `void BuildInstances(ChunkData data)` (Burst-джоб внутри), `void RenderAll(Camera cam)`;
  `event Action<ChunkCoord> OnInstancesBuilt`.
- `VegetationRegistry.cs` — `class`: соответствие префаб → (Mesh, Material, списки матриц);
  `bool ValidateInstancing()` — проверка `material.enableInstancing`, warning при `false`.

### Roads/
- `RoadNetwork.cs` — `class`: `void Rebuild(List<POI> pois)`, `IReadOnlyList<RoadEdge> Edges`,
  `struct RoadEdge { long AId, BId; float Length; bool InMST; }`, `event Action OnNetworkChanged`.
- `RoadPathfinder.cs` — `class`: `Awaitable<List<Vector3>> FindPathAsync(POI a, POI b, CancellationToken ct)`,
  `void InvalidateCache(long poiId)`, `BinaryHeap<T>` — отдельный вложенный/соседний тип (напишешь в M4b).
- `RoadMeshBuilder.cs` — `static class`: `Mesh BuildRoadMesh(List<Vector3> path, RoadConfig cfg, HeightField height)`,
  `RoadSegment` — `MonoBehaviour` с `MeshFilter`/`MeshRenderer`.

### Animals/
- `AnimalSpawner.cs` — `MonoBehaviour`: `Initialize(...)`, `void Tick(Vector3 playerPosition)`,
  `event Action<GameObject> OnAnimalSpawned`, `event Action<GameObject> OnAnimalDespawned`.

### Debug/
- `WorldDebugHUD.cs` — `MonoBehaviour`: FPS, счётчики чанков (загружено/в очереди/в пуле), POI, draw calls,
  кнопки `Regenerate` и `ToggleColliders`. Без аллокаций в `OnGUI` (кэшировать строки раз в 0.5 с).
- `FlyCameraController.cs` — `MonoBehaviour`: WASD + QE, мышь, Shift-ускорение, `Cursor.lockState`.

### Shaders/
- `LowPolyVertexColor.shader` — только объявление свойств и `SubShader`-заглушка с `NotImplementedException`
  невозможен, поэтому: полный шейдер пишется в M1, здесь — файл с `Shader "DarkCrossroad/LowPolyVertexColor"`,
  свойствами `_BaseMap`, `_BaseColor`, `_Smoothness` и одним `Pass` с `CGPROGRAM`-заглушкой, который
  компилируется и рисует magenta. В M1 он будет заменён на рабочий.

## Ограничения M0

- Бюджет: **до 1000 строк** суммарного `wc -l` по всем созданным `.cs`, включая `using`, XML-доки,
  атрибуты, скобки и пустые строки. Не считать «только сигнатуры» — это способ обмануть бюджет.
  Ориентир: 30–35 файлов × ~30 строк = 900–1000 строк. Это нормально и не считается перерасходом.
- **Многоточие `...` в сигнатуре — не разрешение додумать параметры.** Если сигнатура неполная
  (например `Prewarm(int count, ...)`), спросить и зафиксировать точный вид до реализации.
  Для M0 `ChunkPool.Prewarm(int count, Transform parent)` — базовая перегрузка; вторая
  (`+ int meshVertexCapacity`) добавляется в M1, если понадобится предрезерв буферов.
- Точки, нужные `WorldBootstrap.Regenerate()` и EditMode-тестам (`ChunkManager.GenerateAsync`,
  `ChunkPool.Get`/`Return`, `TerrainGenerator.GenerateChunk`), делаются `public`, не `private`.
- Никаких циклических зависимостей. Разрешённое направление:
  `WorldBootstrap → ChunkManager → Chunk → TerrainGenerator → {NoiseWrapper, HeightField, MeshBuilder}`,
  `HeightField → POIManager → POIConfig`, `ChunkManager → ChunkPool`.
  `TerrainGenerator`, `HeightField`, `NoiseWrapper`, `ChunkPool`, `POIManager`, `RoadNetwork`, `RoadPathfinder`,
  `MeshBuilder`, `ChunkStreamingPlanner` — **plain C# классы, не MonoBehaviour** (их зовут из фона).
  MonoBehaviour только: `WorldBootstrap`, `Chunk`, `ChunkManager`, `BuildingSpawner`, `NullBuildingSpawner`,
  `VegetationSpawner`, `RoadSegment`, `AnimalSpawner`, `WorldDebugHUD`, `FlyCameraController`.
- Не проектировать ничего сверх списка. Никаких интерфейсов с одной реализацией, фабрик, провайдеров,
  «на будущее». Если чего-то не хватает для компиляции — скажи, а не изобретай.

## Чек-лист самопроверки в конце (обязателен)

```
[ ] нет циклических зависимостей, направление из раздела «Ограничения» соблюдено
[ ] каждой отложенной фиче соответствует throw new NotImplementedException("M[n]"), ни одного // TODO
[ ] НИ ОДНОГО throw в OnValidate/Awake/Start/OnEnable (Unity зовёт их сам — это спам и сломанный инспектор)
[ ] все using на месте, код компилируется (проверь через Unity MCP: refresh_unity + read_console)
[ ] все поля [SerializeField] private, доступ снаружи — через свойства
[ ] ChunkData не содержит ссылок на UnityEngine.Object
[ ] описан механизм передачи ChunkData из фона в main thread (какой именно await, где запись завершается)
[ ] описан порядок инициализации HeightField → POIManager → BindPOISource и почему это разрывает цикл
[ ] описан инвариант «max(platformSize) <= chunkSize/2» и где он проверяется
[ ] перечислено, какие методы получат ProfilerMarker в M1..M4
[ ] сборка не ломает существующий код: DarkCrossroad.World ссылается только на ThirdParty/Burst/Collections/Mathematics
[ ] итог по строкам — суммарный wc -l по всем созданным файлам, с указанием бюджета
```

## Формат ответа

1. Кратко: что создано, сколько строк в каждом файле, итого.
2. Таблица зависимостей «класс → от кого зависит» (подтверждение отсутствия циклов).
3. Ответ на вопрос: как `ChunkData` попадает из фонового потока в main thread.
4. Чек-лист выше с отметками.
5. Что вызвало сомнения и что ты предлагаешь уточнить в `PROJECT_CONTEXT.md`.

Если что-то не влезает в бюджет или вызывает сомнения — скажи прямо, не срезай углы.
