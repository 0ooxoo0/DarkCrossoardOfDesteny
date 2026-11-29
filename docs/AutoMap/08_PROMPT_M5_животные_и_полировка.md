# M5 — животные, профилировка, README, тесты

> Скопировать целиком в новый чат DeepSeek с доступом к проекту. M1–M4c работают.

---

Прочитай `Assets/PROJECT_CONTEXT.md`. Мир работает полностью, кроме животных и финальной полировки.

## M5a — AnimalSpawner

| Файл | Что именно |
|---|---|
| `Animals/AnimalSpawner.cs` | Полностью: спавн/деспавн, пул, событийные хуки |
| `Animals/AnimalPool.cs` | Пул `GameObject` животных (по образцу `ChunkPool`) |
| `Config/AnimalConfig.cs` | Дописать: `maxPerChunk`, `despawnDistance`, `spawnRadius`, `biomeAnimalPrefabs[]` |
| `Config/BiomeConfig.cs` | Дописать: `animalPrefabs[]` с весами |

Требования:
- Спавн только в загруженных чанках, `maxPerChunk` из `AnimalConfig` (по умолчанию 4).
- Тип животного — по весам биома в точке спавна. Префабы проекта:
  `Assets/Prefabs/Animals/Horse Variant.prefab`, `Pig Variant.prefab`, `Sheep Variant.prefab`.
- Позиция: детерминированная клетка чанка (`Rng.Hash(seed, cx, cz, salt)`), `Y = HeightField.SampleHeightBilinear(x, z)`.
- Отсев: вода (`h < waterLevel + 0.5`), площадка POI (`dist < poiAvoidanceRadius`), склон > `maxSlopeDegrees`
  (животные не стоят на скалах), ближе `minDistanceToPlayer` (по умолчанию 20 м — чтобы не спавнились в лицо).
- Деспавн: при выгрузке чанка **и** при удалении от игрока дальше `despawnDistance` (по умолчанию 80 м).
  Пул + деспавн по дистанции — это прямое требование, животные не должны копиться.
- **AI не входит в задачу.** Хуки:
  ```csharp
  public event Action<GameObject> OnAnimalSpawned;
  public event Action<GameObject> OnAnimalDespawned;
  ```
  Пользователь подписывается и вешает свой AI (в проекте есть GameCreator — он подойдёт).
- `AnimalSpawner.Tick(playerPosition)` вызывается из `ChunkManager.Update`, не имеет собственного `Update`.
- Компоненты животных (`Animator`, `NavMeshAgent`, скрипты) **не трогать**: `SetActive(false)` при
  возврате в пул, `SetActive(true)` + `transform.SetPositionAndRotation` при выдаче. Полный `Destroy` —
  только при переполнении пула (обоснуй лимит).

## M5b — профилировка и очистка

Пройди по всем файлам мира и приведи к единому виду:

1. `ProfilerMarker` (`Unity.Profiling`) обязателен в:
   `TerrainGenerator.GenerateChunk`, `MeshBuilder.BuildTerrainMeshData`, `Chunk.ApplyChunkData`,
   `ChunkManager.Update`, `VegetationSpawner.BuildInstances`, `VegetationSpawner.RenderAll`,
   `POIManager.CollectPOIs`, `RoadNetwork.Rebuild`, `RoadPathfinder.FindPath`, `RoadMeshBuilder.BuildRoadMesh`.
   Маркеры — `static readonly`, не создавать каждый вызов.
2. Проверить отсутствие: `UnityEngine.Random`, `GameObject.Find*`, `FindObjectsOfType*`, `Camera.main`
   в `Update`, `GetComponent*` в `Update`, LINQ в горячем пути, `string`-интерполяции в цикле по чанкам,
   `Resources.Load` в рантайме.
3. Проверить отсутствие `// TODO` во всех файлах `Assets/Scripts/World` и `Assets/Scripts/ThirdParty`
   (в вендоренных — не считать).
4. Проверить отсутствие `Mesh.RecalculateNormals` и `Mesh.RecalculateBounds` в рантайме.
5. Проверить, что все `NativeArray`/`NativeList`/`Mesh.MeshData`/`JobHandle` освобождаются:
   `Dispose()` в `finally`, `Complete()` перед использованием. Ни одной утечки.
6. Свести отчёт: таблица «файл → строк → ProfilerMarker → найденные нарушения».

## M5c — тесты

Собрать всё, что проверялось вручную, в EditMode-тесты в `Assets/Tests/EditMode/`:
- `WorldDeterminismTests.cs` — чанк дважды, границы чанков, отрицательные координаты;
- `BiomeWeightsTests.cs` — нормализация весов, отсутствие резких границ;
- `POITests.cs` — детерминизм Poisson, стабильность id, плоская площадка, инвариант размера;
- `RoadGraphTests.cs` — MST, отсутствие дублей, степени вершин, < 3 POI;
- `RoadPathfinderTests.cs` — прямая, обход горы, обход воды, отмена, детерминизм;
- `ChunkStreamingTests.cs` — план загрузки/выгрузки, гистерезис, сортировка по дистанции.

Требования: каждый тест работает **без сцены и без MonoBehaviour** (чистые классы + конфиги, создаваемые
через `ScriptableObject.CreateInstance`). Никаких `yield`, никаких `WaitForSeconds`, никаких `Debug.Log`
в тестах. Названия — на английском, комментарии — на русском.

Добавить `DarkCrossroad.World` в `references` файла `Assets/Tests/EditMode/DarkCrossroad.EditModeTests.asmdef`
(если ещё не добавлено) и убедиться, что `run_tests` проходит полностью.

## M5d — README

Файл `Assets/WorldREADME.md` (не путать с корневым `README.md` проекта):

1. Что это: процедурный мир, где живёт код, какие asmdef.
2. Как воспроизвести сцену с нуля: список объектов, компоненты, значения `WorldConfig` (seed 42,
   chunkSize 64, viewDistance 5, heightScale 260, waterLevel 28), создание 5 `BiomeConfig`,
   `POIConfig`, `RoadConfig`, `AnimalConfig`, `VegetationConfig`, материала на шейдере
   `DarkCrossroad/LowPolyVertexColor`, маркера POI, плоскости воды.
3. Порядок milestone M0 → M5 и что каждый добавил.
4. Типичные проблемы и что проверять (минимум 8):
   - швы по высоте → `SampleHeight` от мировых координат, а не от локальных индексов;
   - швы по освещению → не должно быть вообще (faceted); если есть — где-то включили `RecalculateNormals`;
   - площадка POI «плывёт» → окно POI не 3×3 или `poi.Height` считается от `SampleHeight`;
   - деревья висят в воздухе → растительность берёт высоту не из `ChunkData`/`SampleHeight`;
   - чёрный террейн → порядок обхода треугольников (нормали вниз);
   - невидимая дорога → то же, порядок обхода;
   - утечка памяти → не вызывается `Dispose()` у `NativeArray` или меши не возвращаются в пул;
   - пропали инстансы растительности → неверный `worldBounds` в `RenderParams`;
   - всё розовое (magenta) → шейдер не скомпилировался или материал потерял шейдер после апдейта URP;
   - FPS просел → сначала вода (depth texture/overdraw), потом тени, потом плотность растительности.
5. Чек-лист «перед тем как считать milestone готовым».

## Бюджет

M5a: 200–300 строк. M5b: без нового кода (только правки). M5c: 250–400 строк. M5d: 200–300 строк.

## Чек-лист самопроверки

```
[ ] животные спавнятся по биомам, не более maxPerChunk на чанк (укажи фактические цифры)
[ ] животные деспавнятся по дистанции и при выгрузке чанка (проверено: число объектов не растёт)
[ ] пул животных переиспользует объекты, SetActive вместо Destroy в обычном цикле
[ ] хуки OnAnimalSpawned/OnAnimalDespawned работают (проверено подпиской в тесте или логом)
[ ] все ProfilerMarker из списка присутствуют (приведи таблицу)
[ ] ни одного UnityEngine.Random / Find* / Camera.main в Update / LINQ в горячем пути
[ ] ни одного // TODO во всех файлах мира
[ ] все NativeArray/JobHandle/MeshData освобождаются (проверь через Profiler → Native memory)
[ ] run_tests: все тесты зелёные (укажи количество)
[ ] Assets/WorldREADME.md воспроизводит сцену с нуля: проверь, что по нему реально можно собрать
[ ] консоль чистая после прогона сцены 2–3 минуты полёта
```

## Формат ответа

1. Таблица «файл → строк → ProfilerMarker → нарушения».
2. Фактические цифры: тесты (зелёных/всего), животные на чанк, FPS в сцене, нативная память до/после.
3. Найденные при профилировке проблемы и фиксы.
4. Ссылка на `Assets/WorldREADME.md`.
5. Чек-лист с отметками.
6. Что осталось за рамками (честно, списком).
