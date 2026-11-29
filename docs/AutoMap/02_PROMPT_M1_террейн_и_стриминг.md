# M1 — террейн, высоты, меш, стриминг чанков

> Скопировать целиком в новый чат DeepSeek с доступом к проекту. Скелет M0 уже в проекте.

---

Прочитай `Assets/PROJECT_CONTEXT.md`. Скелет M0 и вендоренные библиотеки уже в проекте.
Реализуй первый работающий milestone: **генерация террейна и стриминг чанков**.

## Реализовать

| Файл | Что именно |
|---|---|
| `Core/Rng.cs` | Полностью: PCG32/xorshift + `Hash(seed,x,y,salt)` + `FloorDiv` |
| `Core/ChunkData.cs` | Полностью, включая фабрику массивов под размер чанка |
| `Core/NativeMeshData.cs` | Полностью: `Mesh.AllocateWritableMeshData`, `SetVertexBufferParams`, `GetVertexData<T>`, `Dispose` |
| `Core/MeshBuilder.cs` | Полностью: faceted-террейн (3 вершины на грань), нормали по грани, vertex colors из весов биомов |
| `World/NoiseWrapper.cs` | Полностью |
| `World/HeightField.cs` | Полностью, **но `ApplyPOIFlattening` — заглушка** (`return height;`) с пометкой `M3`. `Initialize(cfg, biomes)` без POI; `BindPOISource` бросает `NotImplementedException("M3")` |
| `World/TerrainGenerator.cs` | Полностью: высоты + доминирующий биом + веса + bounds |
| `World/Chunk.cs` | Полностью: приём `ChunkData` в main thread, применение меша, состояние |
| `World/ChunkPool.cs` | Полностью: пул GameObject **И** `Mesh`, статистика |
| `World/ChunkManager.cs` | Полностью: стриминг, приоритет, гистерезис, бюджет кадра |
| `World/ChunkStreamingPlanner.cs` | Полностью: чистая логика план/выгрузка |
| `World/WorldBootstrap.cs` | Полностью: инициализация в правильном порядке |
| `Config/WorldConfig.cs`, `Config/BiomeConfig.cs` | Все поля с `[Header]`/`[Range]`/`[Tooltip]` |
| `Shaders/LowPolyVertexColor.shader` | Полностью рабочий (см. ниже) |
| `Debug/FlyCameraController.cs`, `Debug/WorldDebugHUD.cs` | Полностью (для проверки сцены) |

## Что НЕ делать (это следующие milestone)

- Растительность → `VegetationSpawner` остаётся `NotImplementedException("M2")`, `VegetationRegistry` тоже.
- POI → `POIManager` остаётся `NotImplementedException("M3")`; `HeightField.ApplyPOIFlattening` возвращает высоту без изменений.
- Дороги → все файлы `Roads/*` остаются `NotImplementedException("M4a"/"M4b"/"M4c")`.
- Животные → `AnimalSpawner` остаётся `NotImplementedException("M5")`.
- **Jobs+Burst на M1 не использовать.** Только `Awaitable.BackgroundThreadAsync()` + обычный C# в фоне.
  Burst появится в M2 для растительности.
- Коллайдеры на террейне — **не создавать** (это отдельное решение после проверки FPS).

## Критично — потоки

```
foreach (chunk в очереди, не больше maxChunksInFlight):
    await Awaitable.BackgroundThreadAsync();
    // 1. высоты + биомы (NoiseWrapper/HeightField) — чистая математика
    // 2. Mesh.AllocateWritableMeshData → MeshBuilder заполняет MeshData
    await Awaitable.MainThreadAsync();
    // 3. chunk.ApplyChunkData(data) — создать/применить Mesh, поставить Transform, включить Renderer
```

- В фоне **нельзя**: `new Mesh()`, `Transform`, `GameObject`, `Material`, `Camera`, `Physics`,
  любой `UnityEngine.Object` кроме `ScriptableObject`-конфигов, `Debug.Log` в цикле.
- `Awaitable` — единственный механизм передачи. `Task.Run` — не использовать (после него продолжение
  идёт на пуле потоков, и обращение к `Transform` оттуда = краш).
- Число одновременных фоновых генераций: `Mathf.Max(1, SystemInfo.processorCount - 1)`.
  Больше — не запускать, иначе фоновые задачи душат main thread.
- `Mesh` создаётся **один раз** при создании объекта пула (`new Mesh()` в main thread), дальше переиспользуется
  через `ApplyAndDisposeWritableMeshData`. `Mesh.RecalculateNormals`/`RecalculateBounds` — **не вызывать**:
  нормали руками, bounds руками (`DontRecalculateBounds` не ставить — пусть считает Unity, это дешевле, чем ошибка).

## Критично — геометрия (faceted low-poly)

- Сетка 65 × 65 вершин (1 м), 64 × 64 квада, 8192 треугольника.
- Каждый треугольник — **3 собственные вершины** (не шарятся), итого 24 576 вершин.
- Порядок обхода: `for (int z = 0; z < size; z++) for (int x = 0; x < size; x++)` — **зафиксировать в комментарии**:
  это влияет на порядок вершин и, значит, на детерминизм.
- Нормаль грани: `normalize(cross(b - a, c - a))`, одинаковая для 3 вершин грани.
- Порядок обхода треугольника против часовой стрелки, если смотреть сверху (Unity — левосторонняя, Y вверх).
  Проверь на одном кваде: нормаль должна смотреть вверх (`normal.y > 0`), иначе террейн будет чёрным.
- UV: мировые координаты/`uvScale`, чтобы текстура не растягивалась между чанками.
- Цвет: веса биомов в вершине → суммарный цвет (`BiomeConfig.vertexColorGround × weight`), нормализовать веса
  (сумма = 1), иначе всё выцветает к серому. Для вершин на кромке — та же формула, соседей не сэмплируем.
- Высоты: `HeightField.SampleHeight(worldX, worldZ)` — **всегда**, включая кромку 65-й вершины
  (то есть чанк сэмплирует x от `origin.x` до `origin.x + 64` включительно). Именно поэтому стыки совпадают:
  высота зависит только от мировых координат, а не от данных соседнего чанка.

## Критично — шум и биомы

> **ВНИМАНИЕ: формула высоты в проекте уже исправлена и утверждена (см. `PROJECT_CONTEXT.md` §4.5).**
> Старая формула `(noise*0.5+0.5) * heightScale` давала средний уклон 54.6° и 90.6% непроходимого мира.
> Не возвращать её. Реализовывать ровно три слоя, как описано ниже и в контексте.

- **Высоты — три слоя шума:**
  1. **Основа:** `OpenSimplex2` + fBm, 3 октавы, частота **0.0013**, gain 0.42, амплитуда **32 м**, смещение **44 м**.
     Формула: `height = 44 + base(x,z) * 32`.
  2. **Маска гор:** свой сид (`seed ^ 0x85EBCA6B`), 2 октавы, частота **0.0005**,
     `mask = smoothstep(0.36, 0.36 + 0.22, maskNoise)`. Вне маски — ровно ноль.
  3. **Купола гор:** свой сид (`seed ^ 0xC2B2AE35`), частота **0.00095**, амплитуда **200 м**,
     `dome = noise*0.5+0.5`, `sharpened = dome + (dome*dome - dome) * mask`,
     `height += mask * sharpened * 200`.
- **Почему так:** уклон купола равен `atan(2π·амплитуда / длина_волны)`. При частоте 0.01 (волна 100 м)
  и амплитуде 60 м уклон ≈ 75° — это отвесная стена. При частоте 0.0013 (волна 770 м) и амплитуде 32 м
  уклон ≈ 15°. **Повышать `noiseFrequency` выше 0.0015 нельзя** — мир снова станет кручами.
- **Домены:** шум сэмплируется по **мировым координатам в метрах**, не по локальным индексам
  (иначе на границе чанков разрыв высот — главный источник швов).
- **Биомы:** второй шум, частота ~0.005, отдельный сид (`seed ^ 0x9E3779B9`). Пять биомов:
  0 Elven, 1 Plains, 2 Mountains, 3 Swamp, 4 DarkFantasy.
- Правила поверх шума: `height > mountainHeightThreshold` (85 м) → вес Mountains растёт;
  `height < waterLevel + swampBand` (28 + 6 м) → растёт вес Swamp.
- Веса непрерывные (smoothstep на порогах), сумма нормализуется к 1. Обязательно: веса в одной точке
  не зависят от порядка обхода биомов (порядок фиксирован — индекс массива).
- **Модификатор высоты по биому — прибавка в метрах, не множитель:** `mountainHeightDelta = 0`,
  `swampHeightDelta = -8`. Множитель при постоянном смещении 44 м искажает рельеф и уводит низины под воду.
  Поля `mountainHeightScale` / `swampHeightScale` в конфиге не использовать.
- `heightScale = 260` — потолок клампа. Если поставить его ниже фактического максимума
  (`44 + 32 + 200 = 276`), горы срежутся в плоские плато.
- **Обязательный замер после реализации** (иначе milestone не принимается): прогнать окно 4×4 км
  и показать средний уклон, долю склона >30° и долю проходимой поверхности. Ориентир:
  уклон ~11°, >30° не больше 8%, проходимо >88%.

## Детерминизм (проверяется тестом, не глазами)

- `UnityEngine.Random` — запрещён полностью.
- Сид чанка: `Rng.Hash(WorldConfig.seed, coord.x, coord.z, 0)`.
- Дважды сгенерированный чанк `(5,7)` при `seed = 42` обязан дать **побитово одинаковые** высоты и цвета.
  Напиши это как EditMode-тест `Assets/Tests/EditMode/WorldDeterminismTests.cs`
  (не забудь добавить `DarkCrossroad.World` в references `DarkCrossroad.EditModeTests.asmdef`):
  - `GenerateChunk(5,7)` дважды → `CollectionAssert.AreEqual` по `Heights`;
  - чанк `(0,0)` и `(1,0)`: высота на `x=64` первого равна высоте на `x=0` второго (тот же worldX);
  - отрицательные координаты: `ChunkCoord.FromWorld(-0.5f, -0.5f, 64) == new ChunkCoord(-1, -1)`.
- Тест обязан **проходить до** того, как ты покажешь результат.

## Производительность

- Цель: < 6 мс на чанк в фоне, < 1 мс в main thread на применение.
- `ProfilerMarker` (`Unity.Profiling`) на: `TerrainGenerator.GenerateChunk`, `MeshBuilder.BuildTerrainMeshData`,
  `Chunk.ApplyChunkData`, `ChunkManager.Update`.
- Бюджет main thread на кадр: не больше `WorldConfig.maxChunksAppliedPerFrame` (по умолчанию 2) применённых чанков.
- Пул: `ChunkPool` возвращает и `GameObject`, и `Mesh`. При выгрузке **все** объекты возвращаются в пул;
  `Instantiate`/`Destroy` в рантайме — только при расширении пула, не в цикле стриминга.
- `WorldDebugHUD`: строки кэшировать (обновлять 2 раза в секунду), не аллоцировать в `OnGUI`.
- Запрещено: LINQ в горячем пути, `Camera.main` в `Update` (кэшировать `Camera` в `Awake`), `GetComponent` в `Update`,
  `foreach` по `IEnumerable` от LINQ, boxing в джобах, строковая интерполяция в цикле по чанкам.

## Шейдер `DarkCrossroad/LowPolyVertexColor`

- URP-совместимый, `Shader "DarkCrossroad/LowPolyVertexColor"`, SRP Batcher-совместимый
  (`UnityPerMaterial` в одном CBUFFER, все свойства внутри).
- Свойства: `_BaseMap` (2D), `_BaseColor`, `_Smoothness`, `_Cutoff`.
- Вершинный: `vertex color` → интерполятор (можно `half3`).
- Фрагментный: `albedo = _BaseColor * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * color.rgb`,
  освещение — `LightingPhysicallyBased`/`UniversalFragmentPBR` или упрощённый `GetMainLight` + `GetAdditionalLight`
  (выбери и обоснуй; главное — корректные тени и получение GI).
- Fog (`ApplyFog` / `MixFog`), `ShadowCaster` pass, `DepthOnly` pass.
- `#pragma multi_compile_instancing` — на будущее (M2), плюс `UNITY_VERTEX_INPUT_INSTANCE_ID` в структурах.
- Никаких `#include` из Shader Graph. Только `Packages/com.unity.render-pipelines.universal/ShaderLibrary/*`.
- Проверить, что шейдер компилируется без ошибок: после написания сделай `refresh_unity` и `read_console`.

## Сцена

Сцена `Assets/Scenes/AutoMap.unity` уже существует. Не пересоздавай её.
Нужно только **дописать в конце ответа** точную инструкцию: какие объекты есть, что на что повесить,
какие значения выставить в `WorldConfig` (seed 42, chunkSize 64, viewDistance 5, heightScale 260, waterLevel 28)
и как создать материал террейна на новом шейдере. Если чего-то в сцене не хватает — скажи явно,
не создавай сцену заново.

## Бюджет

1500–1800 строк суммарного `wc -l` по всем файлам M1, включая `using`, XML-доки, атрибуты,
скобки и пустые строки. Если не влезаешь — **СТОП**, скажи
«нужно разбить на M1a (шум + генерация + меш) и M1b (стриминг + пул + bootstrap)».

## Чек-лист самопроверки (обязателен, с конкретными числами)

```
[ ] EditMode-тесты написаны и проходят (укажи, как запускал: Unity MCP run_tests)
[ ] дважды сгенерированный чанк (5,7) seed=42 даёт идентичные Heights (побитово)
[ ] высоты на границе: worldX=64 из чанка (0,0) == worldX=64 из чанка (1,0)
[ ] чанк (0,0) на кромках x=0/z=0 не «дышит» (SampleHeight только от мировых координат)
[ ] нормали смотрят вверх (normal.y > 0) на ровной площадке
[ ] веса биомов нормализованы, сумма = 1 ± 1e-4 в 100 случайных точках
[ ] рельеф замерен: средний уклон ~11°, круче 30° ≤ 8%, проходимо <25° ≥ 88% (приведи цифры)
[ ] все фоновые поля Chunk не читаются до await Awaitable.MainThreadAsync()
[ ] при выгрузке все объекты и Mesh вернулись в пул (счётчики до/после совпадают)
[ ] нет запрещённых API: ни одного UnityEngine.Random, Find*, Camera.main в Update, LINQ в цикле
[ ] все упомянутые NotImplementedException помечены M2/M3/M4a/M4b/M4c/M5
[ ] консоль Unity чистая после refresh_unity (нет ошибок компиляции и warning от шейдера)
[ ] указан фактический размер каждого файла и общий итог в строках
```

## Формат ответа

1. Список созданных/изменённых файлов с числом строк и итогом.
2. Ключевые куски кода: порядок обхода в `MeshBuilder`, формула нормали, `SampleHeight`, `ApplyBiomeScale`,
   цикл стриминга в `ChunkManager`.
3. Инструкция по сцене (что повесить, какие значения).
4. Чек-лист выше с отметками и конкретными цифрами.
5. Что не влезло / что вызвало сомнения.
