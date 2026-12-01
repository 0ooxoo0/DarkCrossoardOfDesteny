# WorldREADME.md — процедурный мир: как собрать с нуля

> Этот файл — инструкция по воспроизведению сцены `Assets/Scenes/AutoMap.unity` с нуля
> и памятка по типичным проблемам. Архитектура и решения — в `Assets/PROJECT_CONTEXT.md`,
> здесь только практика: что создать, какие значения выставить, что проверять при сбое.

---

## 1. Что это

Процедурный бесконечный мир низкополигонального стиля (faceted low-poly) для игры
Dark Crossroad of Destiny. Мир живёт **отдельной сценой** `Assets/Scenes/AutoMap.unity`
и не трогает `Game.unity`, `Dungeon 2.0.unity`, `Menu.unity`.

Что генерируется в рантайме:

| Система | Что делает | Где код |
|---|---|---|
| Террейн | чанки 64×64 м, faceted-меш, vertex color по биомам | `Assets/Scripts/World/World/` |
| Вода | одна плоскость 768×768, следует за игроком по сетке | `World/WaterFollower.cs` |
| Растительность | деревья и камни инстансами, Burst-расстановка | `Assets/Scripts/World/Vegetation/` |
| POI | детерминированный Poisson, площадки, flattening рельефа | `Assets/Scripts/World/POI/` |
| Дороги | Delaunay + MST, A\* по рельефу, полотно сегментами | `Assets/Scripts/World/Roads/` |
| Животные | спавн по биомам, пул, деспавн по дистанции | `Assets/Scripts/World/Animals/` |

Сборки (asmdef), менять нельзя:

| Сборка | Путь | Назначение |
|---|---|---|
| `DarkCrossroad.ThirdParty` | `Assets/Scripts/ThirdParty/` | FastNoiseLite + DelaunatorSharp, вендорены |
| `DarkCrossroad.World` | `Assets/Scripts/World/` | вся процедурная генерация |
| `DarkCrossroad.Runtime` | `Assets/Scripts/` | игра: бой, инвентарь, магия, данжи |
| `DarkCrossroad.EditModeTests` | `Assets/Tests/EditMode/` | тесты, ссылаются на `DarkCrossroad.World` |

Корневой namespace всего нового кода — `DarkCrossroad.World`, подпапки namespace не дробят.
Код без asmdef попадает в `Assembly-CSharp-firstpass`, которую asmdef-сборки **не видят**, —
поэтому библиотеки лежат внутри `DarkCrossroad.ThirdParty`, а не в `Assets/Plugins`.

---

## 2. Как воспроизвести сцену с нуля

### 2.1 Сцена и объекты

Создать сцену `Assets/Scenes/AutoMap.unity`, в ней шесть корневых объектов:

```
AutoMap
├── Sun                  — Directional Light, режим теней Soft
├── FlyCamera            — Camera + AudioListener + FlyCameraController, тег MainCamera
├── Water                — Quad 768×768, Y = 25, материал WaterVertexColor, WaterFollower, БЕЗ коллайдера
├── WorldBootstrap       — ChunkManager, VegetationSpawner, AnimalSpawner (дочерний объект),
│                          NullBuildingSpawner, RoadRenderer, RoadGraphGizmos, WorldBootstrap
├── DebugHUD             — WorldDebugHUD
└── AnimalSpawner        — дочерний объект WorldBootstrap: компонент AnimalSpawner
```

Обязательные связи в инспекторе `WorldBootstrap`:

| Поле | Значение |
|---|---|
| `_worldConfig` | `Assets/Settings/World/WorldConfig.asset` |
| `_poiConfig` | `Assets/Settings/World/POIConfig.asset` |
| `_roadConfig` | `Assets/Settings/World/RoadConfig.asset` |
| `_animalConfig` | `Assets/Settings/World/AnimalConfig.asset` |
| `_vegetationConfig` | `Assets/Settings/World/VegetationConfig.asset` |
| `_chunkManager` | компонент `ChunkManager` на этом же объекте |
| `_vegetationSpawner` | компонент `VegetationSpawner` на этом же объекте |
| `_animalSpawner` | компонент `AnimalSpawner` на дочернем объекте |
| `_buildingSpawner` | компонент `NullBuildingSpawner` на этом же объекте |
| `_roadRenderer` | компонент `RoadRenderer` на этом же объекте |
| `_waterFollower` | компонент `WaterFollower` на объекте `Water` |
| `_debugHud` | компонент `WorldDebugHUD` на объекте `DebugHUD` |
| `_target` | `Transform` объекта `FlyCamera` |

В `WorldDebugHUD` задать `_chunkManager`, `_bootstrap`, `_vegetation`, `_animalSpawner`,
`_buildingSpawner`, `_worldConfig`.

Туман: **Linear 230 … 320** — террейн виден до 320 м при `renderRadiusChunks = 5`.
`AutoMap.unity` добавить в Build Settings **после** `Game.unity`, активной сценой не делать.

### 2.2 Конфиги (ScriptableObject)

Создаются через `Create → DarkCrossroad → World → …`. Значения ниже — рабочие,
проверенные на этом проекте; сид 42 даёт именно тот мир, что на скриншотах milestone.

**`WorldConfig.asset`** (`Assets/Settings/World/`):

| Поле | Значение |
|---|---|
| `_seed` | 42 |
| `_chunkSize` | 64 |
| `_renderRadiusChunks` | 5 |
| `_targetRadiusChunks` | 12 |
| `_unloadHysteresis` | 2 |
| `_heightScale` | 260 |
| `_waterLevel` | 25 |
| `_streamingBudgetMs` | 2 |
| `_maxChunksAppliedPerFrame` | 8 |
| `_maxVisibilityChangesPerFrame` | 64 |
| `_terrainMaterial` | `Assets/Materials/World/TerrainVertexColor.mat` |
| `_terrainUvScale` | 8 |
| `_biomeConfigs` | 5 ассетов биомов, порядок фиксирован индексом (см. ниже) |

Порядок биомов в массиве **обязателен**: `0 Elven`, `1 Plains`, `2 Mountains`, `3 Swamp`,
`4 DarkFantasy`. Веса биомов считаются по индексу, а не по имени ассета.

**Пять `BiomeConfig`** — `_id` равен индексу в массиве `WorldConfig`:

| Ассет | id | `_densityPerChunk` | `_vertexColorGround` | растительность | животные |
|---|---|---|---|---|---|
| `BiomeConfig_Elven` | 0 | 90 | `#7FB069` | 9 префабов `Tree and plants` | лошадь ×3, свинья ×1 |
| `BiomeConfig_Plains` | 1 | 60 | `#A8C256` | 0 (берёт общий список камней) | овца ×3, лошадь ×1 |
| `BiomeConfig_Mountains` | 2 | 70 | `#6E7B8B` | 0 | овца ×1 |
| `BiomeConfig_Swamp` | 3 | 90 | `#5A6B3B` | `TreeDead1`, `TreeDead2`, `TreeStump` | свинья ×1 |
| `BiomeConfig_DarkFantasy` | 4 | 80 | `#3F5B45` | `Tree1`, `Tree2`, `Tree3`, `FallenBranch` | свинья ×1, овца ×1 |

Пустой список растительности биома — это нормально: берётся общий `VegetationConfig._prefabs`.
Пустой список животных биома тоже нормальный: берётся `AnimalConfig._biomeAnimalPrefabs` по `_id`.

**`POIConfig.asset`**: `_densityPerChunk = 0.12`, `_minDistance = 25`, `_maxSlopeDegrees = 12`,
`_waterMargin = 2`, `_platformSizes` — не больше половины чанка (32 м по стороне),
`_markerPrefab = Assets/Prefabs/World/POIMarker.prefab`, `_types` — по вкусу (есть безопасные дефолты).

**`RoadConfig.asset`**: `_width = 4`, `_material = Assets/Materials/World/Road.mat`,
`_maxEdgeLength = 120`, `_extraEdgePercent = 0.2`, `_uvScale = 4`.

**`AnimalConfig.asset`**: `_maxPerChunk = 4`, `_spawnRadius = 32`, `_minDistanceToPlayer = 20`,
`_maxSlopeDegrees = 30`, `_despawnDistance = 80`, `_poolCapacity = 64`,
`_biomeAnimalPrefabs` — лошадь ×1, свинья ×2, овца ×2 (фолбэк для биомов с пустым списком).

**`VegetationConfig.asset`**: `_prefabs` — 5 камней из `Assets/Prefabs/Stown`
(`SM_Env_Rock_01..03`, `SM_Env_Rocks_Small_01`, `Rock_01`, веса 2 / 1.6 / 1.4 / 1.6 / 1.2),
`_globalDensityMultiplier = 0.7`, `_candidateMultiplier = 3`, `_castsShadows = true`,
`_smallCastsShadows = false`, `_receiveShadows = true`.

### 2.3 Материалы и шейдеры

| Ассет | Шейдер | Кто использует |
|---|---|---|
| `Assets/Materials/World/TerrainVertexColor.mat` | `DarkCrossroad/LowPolyVertexColor` | меш террейна (`WorldConfig._terrainMaterial`) |
| `Assets/Materials/World/WaterVertexColor.mat` | `DarkCrossroad/Water` | плоскость `Water` |
| `Assets/Materials/World/Road.mat` | `DarkCrossroad/LowPolyVertexColor` | полотно дороги (`RoadConfig._material`) |
| `Assets/Materials/World/POIMarker.mat` | URP/Lit | маркер площадки POI |

Шейдеры лежат в `Assets/Scripts/World/Shaders/` (`LowPolyVertexColor.shader`, `Water.shader`).
Шейдер террейна обязан читать **vertex color** — URP/Lit его игнорирует, террейн будет однотонным.
Материалы растительности берутся из ассетов; у них должен быть включён `Enable GPU Instancing`
(свойство `m_EnableInstancingVariants`), иначе `RenderMeshInstanced` не соберёт батч.

Окружение сцены (проверено в `AutoMap.unity`): туман **Linear 230 … 320**, цвет `#9EB5CC`;
`Sun` — Directional Light, тени **Soft**, интенсивность 1.2, поворот (50, 330, 0).

### 2.4 Плоскость воды

`Quad` с масштабом 768×768 (`2 × chunkSize × renderRadius × 1.2`), `Y = waterLevel = 25`,
материал `WaterVertexColor`, компонент `WaterFollower` с целью `FlyCamera`.
Коллайдер не нужен: вода — визуальная плоскость, а не физическое препятствие.

Проверка размера: `WaterFollower.ComputeSize(chunkSize, renderRadius, margin)` — если менять
`renderRadiusChunks`, размер плоскости надо пересчитать тем же методом, иначе озеро упрётся в край.

---

## 3. Порядок milestone M0 → M5 и что каждый добавил

| # | Что добавлено | Ключевой результат |
|---|---|---|
| **M0** | скелет: все файлы, сигнатуры, asmdef, `PROJECT_CONTEXT.md` | архитектура зафиксирована до логики |
| **M1** | шум + `HeightField` + `TerrainGenerator` + `MeshBuilder` + `Chunk`/`ChunkPool`/`ChunkManager` + сцена | чанки стримятся без швов, пул не растёт |
| **M2** | растительность: Burst-расстановка + `RenderMeshInstanced`, кэш `RenderParams` | ни одного GameObject на дерево, плотность по биомам |
| **M3** | POI: детерминированный Poisson, площадки, flattening внутри `HeightField`, маркеры | центр площадки = `poi.Height`, шов на границе 2 мм |
| **M4a** | граф дорог: Delaunay + Kruskal MST + 20 % доп. рёбер, Gizmos в Scene | 25–32 POI → 13–20 рёбер, пересчёт 0.045 мс |
| **M4b-1** | A\* по сетке 1 м: `BinaryHeap`, `RoadPath`, стоимость по рельефу, кэш, отмена | 0 аллокаций в цикле поиска, побитовый детерминизм |
| **M4c** | меш дороги: UV вдоль пути, сглаживание Чайкина, стык на площадках | стык 0.000000 м, фон 1.25 мс/ребро |
| **M6** | двухуровневый стриминг: `renderRadius` / `targetRadius` / бюджет мс | нет кадров дольше 100 мс, бюджет соблюдён |
| **M5** | животные: `AnimalPool`, `AnimalSpawner`, хуки для внешнего AI | спавн по биомам, деспавн по дистанции, пул не растёт |
| **M5b** | профилировка: `ProfilerMarker` на горячих методах, чистка запрещённых API и утечек | ни одного `UnityEngine.Random` / `Find*` / LINQ в кадре |
| **M5c** | EditMode-тесты: детерминизм, биомы, POI, дороги, стриминг, животные | +34 теста, прогон `run_tests` зелёный целиком |
| **M5d** | этот README | сцена воспроизводится с нуля по документу |

Отложено и **не** входит в M5: `M4b-2` (отдельный фоновый планировщик путей) и `M7` (трава у героя).

---

## 4. Типичные проблемы: что проверять

1. **Швы по высоте между чанками** → высота берётся от локальных индексов, а не от мировых координат.
   Единственный источник истины — `HeightField.SampleHeight(worldX, worldZ)`; `ChunkData` соседнего
   чанка читать нельзя.
2. **Швы по освещению** → их быть не должно вообще: меш faceted, нормали не шарятся между гранями.
   Если появились — где-то включили `Mesh.RecalculateNormals` или начали делить вершины.
3. **Площадка POI «плывёт» или на ней ступенька** → окно сбора POI не 3×3 либо `poi.Height`
   считается после flattening. Высота площадки обязана быть `SampleBaseHeight` в её центре.
4. **Деревья висят в воздухе** → растительность берёт высоту не из `ChunkData.Heights`/`SampleHeight`.
   После flattening высота под площадкой другая, и позиция без пересчёта остаётся старой.
5. **Чёрный террейн** → порядок обхода треугольников: для квада `a = (x, z)`, `b = (x, z+1)`,
   `c = (x+1, z)` нормаль вверх даёт порядок `(a, b, c)`. Обратный даёт нормаль в −Y.
6. **Невидимая дорога** → у полосы дороги правило **другое**: вершины идут `a, c, b` и `b, c, d`,
   где `a`/`b` — левая кромка, `c`/`d` — правая. Порядок террейна здесь даёт `normal.y < 0`.
7. **Утечка нативной памяти** → не вызван `Dispose()` у `NativeArray`/`MeshData` или меш не вернулся
   в пул. Смотреть `ChunkDataPool.CreatedCount`, `ChunkPool.CreatedChunks`, `CreatedMeshes`: в цикле
   полёта они **не должны расти**. Живые животные: `AnimalSpawner.PoolCreatedCount` тоже не растёт.
8. **Пропали инстансы растительности** → неверный `worldBounds` в `RenderParams`: Unity отсекает
   весь батч. Границы обязаны покрывать все чанки батча, а не только первый.
9. **Всё розовое (magenta)** → шейдер не скомпилировался или материал потерял шейдер после
   обновления URP. Проверить `DarkCrossroad/LowPolyVertexColor` и `DarkCrossroad/Water`.
10. **FPS просел** → сначала вода (depth texture, overdraw), затем тени, затем плотность
    растительности (`_globalDensityMultiplier`), и только потом радиус отрисовки.
11. **Животные появляются в лицо или в воде** → `_minDistanceToPlayer` равен нулю либо
    `_maxSlopeDegrees` = 90: отсев по склону фактически выключен.
12. **Животные копятся и не исчезают** → `AnimalSpawner.Tick` не вызывается из `ChunkManager.Update`
    (своего `Update` у спавнера нет) либо `_despawnDistance` завышен до размера всего задела.
13. **Чанк пустой, хотя игрок стоит рядом** → `AnimalConfig._spawnRadius` меньше половины чанка:
    все клетки отсеяны по радиусу. Норма — 32 м при чанке 64 м.
14. **Животное пропало и больше не появляется** → чанк выгрузился и загрузился заново, а спавнер
    не получил `SpawnInChunk`. Точки чанка живут только пока чанк загружен: загрузка обязана идти
    через `ChunkManager.ApplyReadyChunksWithinBudget`, минуя её спавн не сработает.
15. **Животное стоит в воздухе или под мешем** → высота взята через `SampleHeight` вместо
    `SampleHeightBilinear`: билинейный сэмпл читает кэш того же чанка, что и меш.

---

## 5. Чек-лист «перед тем как считать milestone готовым»

```
[ ] компилируется без ошибок; в консоли нет warning из Assets/Scripts/World
[ ] нет // TODO во всех файлах мира; отложенная фича — throw new NotImplementedException("M[n]")
[ ] нет UnityEngine.Random, GameObject.Find*, FindObjectsOfType*, Camera.main в Update,
    GetComponent в Update, LINQ и строковой интерполяции в цикле по чанкам, Resources.Load в рантайме
[ ] ProfilerMarker есть на TerrainGenerator.GenerateChunk, MeshBuilder.BuildTerrainMeshData,
    Chunk.ApplyChunkData, ChunkManager.Update, VegetationSpawner.BuildInstances,
    VegetationSpawner.RenderAll, POIManager.CollectPOIs, RoadNetwork.Rebuild,
    RoadPathfinder.FindPath, RoadMeshBuilder.BuildRoadMesh
[ ] дважды сгенерированный чанк (x, z) при одном seed даёт побитово одинаковый результат
[ ] высоты на границе чанков A и B совпадают (SampleHeight, а не ChunkData соседа)
[ ] ни одного Mesh.RecalculateNormals / RecalculateBounds в рантайме
[ ] все NativeArray / MeshData / JobHandle освобождены: Dispose() в finally, Complete() до чтения
[ ] пулы не растут в цикле полёта: ChunkPool.CreatedChunks, CreatedMeshes, ChunkDataPool.CreatedCount,
    AnimalSpawner.PoolCreatedCount
[ ] EditMode-тесты зелёные (run_tests, режим EditMode); M5 добавил 34 теста
[ ] прогон сцены 2–3 минуты полёта: консоль чистая, FPS не падает
```
