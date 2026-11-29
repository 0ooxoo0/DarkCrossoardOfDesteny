# Сцена AutoMap и конфиги — справочник

Сцена `Assets/Scenes/AutoMap.unity` создана за тебя. Ниже — что в ней есть, что нужно доделать руками
после M1 и какие значения выставлять. Сцена **не** добавляется активной: она лежит в Build Settings
после `Game.unity`, чтобы случайно не заменить игру.

## Состав сцены

```
AutoMap
├── WorldBootstrap            — ChunkManager + WorldBootstrap (все ссылки на конфиги)
├── Sun (Directional Light)   — угол X=50, Y=-30, Z=0; Intensity 1.2; Shadows Soft; Shadow Distance 150
├── Water                     — Quad 4000×4000, Y = 28 (waterLevel), поворот X=90, материал "Water IS"
│                               коллайдера НЕТ, слой Water, тени выключены
├── FlyCamera                 — Camera (MainCamera tag, HDR, MSAA 4x) + FlyCameraController
│                               Far Clip 600, позиция (0, 60, 0)
├── DebugHUD                  — Canvas (Screen Space Overlay) + WorldDebugHUD
└── Global Volume             — Volume (Global), профиль с туманом Linear 60..400, цвет тумана #9FB3C8
```

## Что доделать в M1 (руками или через MCP)

1. **Конфиги.** `Assets/Settings/World/`:
   - `WorldConfig.asset` — `seed = 42`, `chunkSize = 64`, `viewDistanceChunks = 5`, `unloadHysteresis = 2`,
     `heightScale = 260`, `waterLevel = 28`,
     **основа:** `noiseFrequency = 0.0013`, `baseHeightAmplitude = 32`, `baseHeightOffset = 44`,
     `noiseOctaves = 3`, `noiseGain = 0.42`,
     **горы:** `mountainMaskFrequency = 0.0005`, `mountainMaskThreshold = 0.36`, `mountainMaskRamp = 0.22`,
     `mountainFrequency = 0.00095`, `mountainAmplitude = 200`,
     `biomeNoiseFrequency = 0.005`, `mountainHeightThreshold = 85`, `swampBand = 6`,
     `mountainHeightDelta = 0`, `swampHeightDelta = -8`, `maxChunksAppliedPerFrame = 2`,
     `biomeConfigs[0..4]` — см. ниже.

   > **Важно про рельеф.** Высота считается тремя слоями (см. `PROJECT_CONTEXT.md` §4.5):
   > пологая основа + маска гор + купола гор. Горы занимают меньшую часть мира, склон в среднем ~11°,
   > 92% поверхности проходимо пешком. Менять `noiseFrequency` вверх нельзя — рельеф снова станет кручами:
   > уклон купола равен `atan(2π·амплитуда/длина_волны)`, поэтому при амплитуде 30 м частота не выше 0.0015.
   - `BiomeConfig_Elven.asset` (id 0), `_Plains` (1), `_Mountains` (2), `_Swamp` (3), `_DarkFantasy` (4).
   - `POIConfig.asset`, `RoadConfig.asset`, `AnimalConfig.asset`, `VegetationConfig.asset`.

2. **Материал террейна.** `Assets/Materials/World/TerrainVertexColor.mat`, шейдер
   `DarkCrossroad/LowPolyVertexColor`, `_BaseMap` — бесшовная трава/земля из
   `Assets/Assets/SimpleLowPolyNature` или `Assets/TerrainMaterials/`, `_BaseColor` — белый
   (иначе цвета биомов умножатся на него и потемнеют). Повесить в `WorldConfig.terrainMaterial`.

3. **Префаб чанка.** Если `ChunkPool` создаёт чанки из префаба — `Assets/Prefabs/World/Chunk.prefab`:
   пустой GameObject + `Chunk` + `MeshFilter` + `MeshRenderer` (материал — `TerrainVertexColor`).
   **`MeshCollider` не добавлять** — коллайдеры террейна вне scope, проверка идёт полётом камеры.
   Если пул создаёт объекты кодом — префаб не нужен, так и должно быть в `PROJECT_CONTEXT.md`.

4. **Маркер POI (для M3).** `Assets/Prefabs/World/POIMarker.prefab` — примитив Cube, материал
   `Assets/Materials/World/POIMarker.mat` (любой непрозрачный, например URP/Unlit яркого цвета),
   без коллайдера. Положить в `POIConfig.markerPrefab`.

## Значения биомов

| id | Имя | vertexColorGround | vertexColorRock | Плотность/чанк | minSlopeForTrees | maxSlopeForRocks |
|---|---|---|---|---|---|---|
| 0 | Elven | `#7FB069` (светлая зелень) | `#9AA0A6` | 90 | 25° | 15° |
| 1 | Plains | `#A8C256` (жёлто-зелёный) | `#B0A18A` | 60 | 20° | 20° |
| 2 | Mountains | `#6E7B8B` (серо-синий) | `#8C8C8C` | 25 | 5° (почти нет деревьев) | 0° (камни везде) |
| 3 | Swamp | `#5A6B3B` (тёмно-болотный) | `#6B6355` | 70 | 15° | 25° |
| 4 | DarkFantasy | `#3F5B45` (тёмно-зелёный) | `#5A5A66` | 80 | 30° | 15° |

Общий множитель `VegetationConfig.globalDensityMultiplier = 0.7` (утверждено: экономный старт).
Поднимать по факту FPS: 1.0 — если держит 60+, 1.3 — если запас есть.

## Растительность по биомам (префабы проекта)

Полные пути префабов (не угадывать, использовать как есть):

```
Assets/Prefabs/Tree and plants/          Tree1..3, Tree_01..05, TreeDead1/2, TreePink1/3,
                                         TreeYellow1/3, TreeStump, Stump_01, Bush_01..03,
                                         Grass1..4, Grass_01/02, Flower1..4, Flowers_01/02,
                                         PlantEx1..4, Ivy1/2, FallenBranch, LightingPlant1/2,
                                         SM_Env_Moss_01..05, SM_Env_Plant_Fern_01/02
Assets/Assets/PolygonElvenRealm/Prefabs/Environment/   SM_Env_Rock_01..03
Assets/Assets/DarkFantasy/PolygonDarkFantasy/Prefabs/Environment/   SM_Env_Rock_Cliff_01..06
Assets/Prefabs/Stown/                    Rock_01..05, Rock1..Rock12
```

| Биом | Деревья (вес) | Кусты/трава (вес) | Камни (вес) |
|---|---|---|---|
| Elven | `TreePink1` 3, `TreeYellow1` 3, `Tree_01` 2, `Tree_03` 2 | `Bush_01` 3, `Bush_02` 2, `Flower1..4` по 1 | `SM_Env_Rock_01` 2, `SM_Env_Rock_02` 1 |
| Plains | `Tree_05` 1 | `Grass1..4` по 2, `PlantEx1..4` по 1 | `SM_Env_Rock_03` 1, `Rock_01` 1 |
| Mountains | — | `SM_Env_Moss_01..05` по 1 | `SM_Env_Rock_Cliff_01..04` по 2 (детальный набор) |
| Swamp | `TreeDead1` 2, `TreeDead2` 2, `TreeStump` 1 | `SM_Env_Plant_Fern_01/02` по 2 | `SM_Env_Rock_01` 1, `SM_Env_Moss_03` 1 |
| DarkFantasy | `Tree1` 3, `Tree2` 2, `Tree3` 2 | `Ivy1/2` по 1, `LightingPlant1/2` по 1 | `SM_Env_Rock_Cliff_01` 2, `FallenBranch` 1 |

Камни — **детальный набор** (утверждено), пути относительно
`Assets/Assets/PolygonElvenRealm/Prefabs/Environment/` и
`Assets/Assets/DarkFantasy/PolygonDarkFantasy/Prefabs/Environment/`.
Масштабы: деревья `minScale = 0.8`, `maxScale = 1.4`; кусты/трава `0.7 … 1.3`; камни `0.6 … 1.5`.
Тени: деревья — `On`, кусты/трава/цветы — `Off` (утверждено, дефолт).

## Животные по биомам (`Assets/Prefabs/Animals/`)

| Биом | Префабы |
|---|---|
| Elven | `Horse Variant` 1, `Sheep Variant` 2 |
| Plains | `Sheep Variant` 3, `Horse Variant` 2, `Pig Variant` 1 |
| Mountains | — |
| Swamp | `Pig Variant` 2 |
| DarkFantasy | `Pig Variant` 1 |

`AnimalConfig`: `maxPerChunk = 4`, `despawnDistance = 80`, `spawnRadius = 60`, `minDistanceToPlayer = 20`.

## Вода

- Материал: `Assets/Assets/Stylized Medieval Kingdom URP/Materials/Water IS.mat` (Shader Graph `Stylized Water`).
- Настройки «экономно»:
  - одна плоскость на всю сцену, **не** меш на чанк;
  - `Mesh Renderer → Cast Shadows: Off`, `Receive Shadows: On`;
  - в URP Asset (`Assets/Settings/PC_RPAsset.asset`) `Depth Texture`: **включена** (утверждено) —
    нужна для depth fade. Отключать только если FPS ниже цели.
  - `Render Queue` материала — `Transparent` (3000); на большой плоскости это overdraw, поэтому
    плоскость должна быть **под** террейном почти везде: чем меньше её видно сквозь рельеф, тем дешевле.
- Если FPS всё равно просел — заменить на простой непрозрачный материал с vertex color и лёгкой
  прокруткой UV. Решение фиксируется в `PROJECT_CONTEXT.md`.

## Проверка после M1 (что смотреть)

1. Запустить `AutoMap`, полетать WASD 1–2 минуты в разные стороны, включая отрицательные координаты.
2. **Швы по высоте:** остановиться на границе чанков, посмотреть на стык вдоль него. Дыр и ступенек быть не должно.
3. **Швы по свету:** их быть не должно вообще (faceted). Если видны — где-то включился `RecalculateNormals`.
4. **FPS:** `WorldDebugHUD` + Profiler. Цель 60+ при view distance 5.
5. **Утечки:** Profiler → Memory, полетать 2 минуты, вернуться назад — память должна вернуться к базовой.
6. **Консоль:** после полёта должна быть чистой (кроме ожидаемых warning'ов, если они обоснованы).

## Что делать, если сцена повреждена

Сцена `AutoMap.unity` — вспомогательная, её потеря не критична. Если она сломалась:
удалить, создать новую через `File → New Scene`, повторить состав из раздела «Состав сцены»
(5 объектов), сохранить как `Assets/Scenes/AutoMap.unity`. Игровые сцены (`Game`, `Dungeon 2.0`, `Menu`)
не трогать никогда.
