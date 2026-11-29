# PROJECT_CONTEXT.md — процедурная генерация мира

> Этот файл — единственный источник правды по архитектуре. Каждый промт milestone начинается
> со слов «Прочитай Assets/PROJECT_CONTEXT.md». Если решение меняется — правится ТОЛЬКО этот файл,
> и об изменении сообщается в первом сообщении нового промта.
>
> Все пути ниже — относительно корня Unity-проекта `DarkCrossoardOfDesteny`.

---

## 1. Проект

- Unity **6000.2.10f1**, URP **17.6.0** (RenderGraph, Forward+), Windows PC. Мобильный RP в проекте есть,
  но мир под мобилки не оптимизируем (цель — средний/сильный ПК: GTX 1650 … RTX 3060+).
- Текущая игра: `Assets/Scenes/Game.unity` (open world RPG в стиле cultivation/wuxia),
  `Assets/Scenes/Dungeon 2.0.unity`, `Assets/Scenes/Menu.unity`.
- Новый мир делается **в отдельной сцене `Assets/Scenes/AutoMap.unity`**. Существующие сцены не трогаем.
- Стиль: **low-poly, faceted** (плоские грани, hard normals), НЕ воксельный, НЕ smooth-terrain.
- Ассеты мира: `Assets/Assets/SimpleLowPolyNature`, `Assets/Assets/PolygonElvenRealm`,
  `Assets/Assets/DarkFantasy/PolygonDarkFantasy`, `Assets/Assets/Stylized Medieval Kingdom URP`,
  префабы — `Assets/Prefabs/Tree and plants`, `Assets/Prefabs/Animals`, `Assets/Prefabs/Building`,
  `Assets/Prefabs/Stown`, `Assets/Prefabs/Terrain`.

## 2. Сборки (asmdef) — НЕ МЕНЯТЬ

Проект модульный. Код без asmdef попадает в predefined-сборку (`Assembly-CSharp-firstpass`),
которую asmdef-сборки **не видят**. Поэтому вендоренные библиотеки лежат внутри asmdef.

| Сборка | Путь | Назначение | Ссылки |
|---|---|---|---|
| `DarkCrossroad.ThirdParty` | `Assets/Scripts/ThirdParty/` | FastNoiseLite + DelaunatorSharp (вендорено, НЕ РЕДАКТИРУЕМ) | — |
| `DarkCrossroad.World` | `Assets/Scripts/World/` | вся процедурная генерация | `DarkCrossroad.ThirdParty`, `Unity.Burst`, `Unity.Collections`, `Unity.Mathematics` |
| `DarkCrossroad.Runtime` | `Assets/Scripts/` (существующая) | игра: бой, инвентарь, магия, данжи | НЕ трогаем, World-код туда не кладём |
| `DarkCrossroad.EditModeTests` | `Assets/Tests/EditMode/` | тесты | нужно добавить `DarkCrossroad.World` в references |

Корневой namespace всего нового кода: **`DarkCrossroad.World`**.
Подпапки namespace не дробят (никаких `DarkCrossroad.World.Vegetation`) — так проще искать.

### Вендоренные библиотеки — API (проверено, не выдумывать)

`Assets/Scripts/ThirdParty/FastNoiseLite/FastNoiseLite.cs` — v1.1.1, глобальный класс `FastNoiseLite`.
```csharp
var noise = new FastNoiseLite();          // конструктор БЕЗ аргументов, ctor(int seed) НЕ существует
noise.SetSeed(int);                       // свойства: noise.Seed = ... — тоже есть
noise.SetNoiseType(FastNoiseLite.NoiseType.OpenSimplex2);
noise.SetFractalType(FastNoiseLite.FractalType.FBm);
noise.SetFractalOctaves(int);
noise.SetFractalLacunarity(float);
noise.SetFractalGain(float);
noise.SetFrequency(float);
float v = noise.GetNoise(float x, float y);            // диапазон примерно [-1..1]
float n = noise.GetNoiseNormalized(float x, float y);  // [-1..1] с гарантированной нормализацией
```
Экземпляр `FastNoiseLite` НЕ потокобезопасен и содержит мутируемое состояние → **один экземпляр на поток**,
никогда не шарить между параллельными джобами. В `IJobParallelFor` шум считается либо через
`FastNoiseLite` в `[ReadOnly]`-поле (только `GetNoise`, без `Set*`), либо через свой pure-шум.

`Assets/Scripts/ThirdParty/DelaunatorSharp/` — namespace `DelaunatorSharp`.
```csharp
var d = new Delaunator(IPoint[] points);  // минимум 3 точки, иначе ArgumentOutOfRangeException
int[] tris      = d.Triangles;   // индексы точек, по 3 на треугольник
int[] halfedges = d.Halfedges;
foreach (var e in d.GetEdges()) { IPoint p = e.P; IPoint q = e.Q; }  // удобно для рёбер графа
```
`IPoint` — интерфейс с `double X, double Y`. Своя структура обязана его реализовать
(обёртка `WorldPoint : IPoint` в коде мира). `GetEdges()` содержит `yield`/LINQ — вызывать
**вне горячего пути** или в фоне, результат кэшировать.

**Библиотеки вендорены и проверены рефлексией в редакторе (Unity 6000.2.10f1):**
`FastNoiseLite` и `DelaunatorSharp.Delaunator` видны сборке `DarkCrossroad.ThirdParty`.
Сцена `Assets/Scenes/AutoMap.unity` создана и добавлена в Build Settings третьей.

## 3. Мир: числа и смысл

| Параметр | Значение | Комментарий |
|---|---|---|
| Размер чанка | **64 × 64 м** | `WorldConfig.chunkSize` |
| Сетка высот | **1 м**, 65 × 65 вершин на чанк | `chunkSize + 1` |
| Высота мира | 0 … **260 м** (кламп), типичный рельеф 7…240 м | `heightScale` — потолок, не цель |
| Уровень воды | **28 м** | `waterLevel`, отдельная плоскость, НЕ меш чанка |
| Средний уклон | **~11°**, круче 30° — 5.3% | проверяется замером, см. §4.5 |
| Горы | **~11% площади**, ~13 массивов на 4×4 км | маска + купола, в гору можно зайти пешком |
| View distance | **5 чанков** | радиус в чанках от игрока |
| Радиус выгрузки | загрузка + **2** чанка | гистерезис, `unloadHysteresis` |
| Расширение для POI | **3 × 3 чанка** вокруг генерируемого | иначе швы на площадках |
| Расширение для дорог | **+1 чанк** за радиус загрузки | иначе дороги рвутся на границе |
| Цель по FPS | 60+ на среднем ПК при view distance 5 | профилировать в билде, не в редакторе |
| Стартовая плотность растительности | `globalDensityMultiplier = 0.7` | экономный старт; поднимать по факту FPS |
| Коллайдеры террейна | **не создавать** (ходьба игрока — вне scope) | проверка полётом камеры |
| Бюджет чанка | < 6 мс в фоне, < 1 мс в main thread | ProfilerMarker обязателен |

Мир **бесконечный и безграничный**, координаты чанка — `int` (`ChunkCoord`), мировые — `float`.
Отрицательные координаты обязаны работать: деление координаты на размер чанка — только через
`FloorDiv` (`Mathf.FloorToInt((float)world / chunkSize)`), не через целочисленное деление.

## 4. Архитектурные решения — НЕ МЕНЯТЬ, НЕ ПРЕДЛАГАТЬ АЛЬТЕРНАТИВ

### 4.1 Потоки и асинхронность
- Асинхронность: **`UnityEngine.Awaitable`** (нативный Unity 6), не UniTask, не корутины.
- Фоновая работа: `await Awaitable.BackgroundThreadAsync();` … расчёт … `await Awaitable.MainThreadAsync();` … применение.
- **Запрещено смешивать с `Task.Run` без явного возврата.** После `await Task.Run(...)` продолжение
  идёт на пуле потоков: обращение к `Transform`/`GameObject`/`Mesh`/`Material` оттуда = краш или рандом.
  Разрешено только: `await Awaitable.BackgroundThreadAsync()` перед фоном и `await Awaitable.MainThreadAsync()`
  перед применением. Если очень нужен `Task` — сразу после него `await Awaitable.MainThreadAsync()`.
- В фоне **можно**: математика, `FastNoiseLite.GetNoise`, `System.Random`/свой PRNG, заполнение
  `NativeArray`, `Mesh.MeshData` через `Mesh.AllocateWritableMeshData`, чтение `ScriptableObject`-конфигов.
- В фоне **нельзя**: создавать `Mesh` (`new Mesh()`), трогать `Transform`, `GameObject`, `Material`,
  `Camera`, `Physics`, любые `UnityEngine.Object` кроме конфигов; вызывать `Debug.Log` в цикле.
- Передача данных фон → main: **только** через `Awaitable` (запись завершена до `await`), тип — `ChunkData`
  (plain struct/class без ссылок на `UnityEngine.Object`). Никаких `volatile`, `lock` и общих буферов.

### 4.2 Генерация меша
- Фон строит `Mesh.MeshData`: `Mesh.AllocateWritableMeshData(1)` → заполнить `SetVertexBufferParams`,
  `SetIndexBufferParams`, `GetVertexData<T>()`, `GetIndexData<T>()`.
- Main thread: `Mesh.ApplyAndDisposeWritableMeshData(handle, mesh, MeshUpdateFlags.DontRecalculateBounds)`
  (bounds считать самому, `DontValidateIndices` не использовать).
- `new Mesh()` — только при создании объекта пула, не в фоне.
- `Mesh.RecalculateNormals()` — **не использовать вообще** (см. 4.3).
- **Индекс-буфер нужен обязательно** (`SetIndexBufferParams` + `SetSubMesh` требуются для подмеша;
  без индексов меша не существует). Но при faceted он последовательный `0..N-1`, поэтому:
  формат — `IndexFormat.UInt16` (24 576 вершин < 65 536), это **49 КБ вместо 98 КБ** на чанк.
  Паттерн индексов одинаков для всех чанков одного размера — построить один раз статически
  и копировать (`NativeArray.Copy`), не пересчитывать каждый чанк.

### 4.3 Low-poly faceted — единственный режим
- Вершины **не шарятся** между треугольниками: у каждого треугольника свои 3 вершины.
  На чанк 64×64: 64 × 64 × 2 треуг. × 3 верш. = **24 576 вершин**, индекс-буфер не нужен
  (`MeshTopology.Triangles` с последовательными индексами, либо `MeshUpdateFlags` + 0..N-1).
- Нормаль — `normalize(cross(b - a, c - a))` по каждой грани, кладётся в 3 вершины этой грани.
- Следствие: **швов освещения на границах чанков нет by design** (грани не делят нормали с соседями),
  и halo-полоса вокруг чанка не нужна. Это главная причина выбора faceted.
- Цвет — vertex color `Color32`, считается из весов биомов (см. 4.6), не из текстуры.

### 4.4 Случайность и детерминизм
- `UnityEngine.Random` — **ЗАПРЕЩЁН** полностью (в том числе `Random.InitState`, `Random.insideUnitCircle`).
- Базовый PRNG: **свой PCG32/xorshift** (`Rng` struct, `NextUInt`, `NextFloat`, `Range(int,int)`)
  поверх хеша координат. ~20 строк, без аллокаций, детерминирован на любой платформе и версии рантайма.
- Хеш: `Hash(seed, x, y, salt)` — целочисленный (например, 64-бит mix: умножить на простые константы,
  `x ^= x >> 29` и т.п.). `string.GetHashCode()` и `object.GetHashCode()` — **запрещены**
  (рандомизированы между запусками).
- Правила детерминизма:
  - Порядок обхода клеток чанка: `for (int z = 0; z <= size; z++) for (int x = 0; x <= size; x++)` — ВСЕГДА.
  - Каждый элемент (дерево, камень, POI, животное) получает свой `Rng` от `Hash(chunkSeed, x, z, kindIndex)`.
  - Никакой зависимости от времени, `Time.frameCount`, порядка загрузки чанков, `GetHashCode`.
  - Никаких `float`-накоплений, зависящих от порядка (сумма весов биомов — фиксированный порядок биомов).
- Дважды сгенерированный чанк `(5,7)` при `seed = 42` обязан дать **побитово одинаковые** высоты,
  цвета и позиции объектов. Это проверяется тестом (`Assets/Tests/EditMode`), а не глазами.

### 4.5 Высоты: одна чистая функция на весь проект
```
HeightField.SampleHeight(worldX, worldZ) -> float   // метры, УЖЕ с flattening от POI
```
- Это **единственный** источник истины о высоте. Террейн, растительность, животные, дороги и
  проверки «на воде/на склоне» берут высоту **только** отсюда.
- `SampleHeight` — pure-функция: зависит от `WorldConfig` + биомов + POI в окне 3×3 чанка, ни от чего больше.
  Она не читает `ChunkData` конкретного чанка (иначе объект на границе получит высоту соседа из другого меша).
- **Формула высоты — ТРИ слоя шума (утверждено, не упрощать обратно):**
  ```
  height = baseHeightOffset + base(x,z) * baseHeightAmplitude          // 1. пологая основа
         + mountainMask(x,z) * dome(x,z) * mountainAmplitude           // 2+3. редкие горы
  ```
  - **Слой 1, основа.** `OpenSimplex2` + fBm, 3 октавы, частота **0.0013**, амплитуда **32 м**,
    смещение **44 м**. Это длинноволновые холмы: уклон синусоиды `atan(2πA/L)` при L≈770 м
    и A≈32 м даёт ~15°, то есть рельеф проходим.
  - **Слой 2, маска гор.** Отдельный сид (`seed ^ 0x85EBCA6B`), 2 октавы, частота **0.0005**.
    Значение проходит через `smoothstep(threshold, threshold + ramp)` при **0.36 / 0.22**.
    Вне маски слагаемое равно нулю — поэтому большая часть мира остаётся пологой, а горы
    занимают ~11% площади отдельными массивами (≈13 регионов на 4×4 км).
  - **Слой 3, купола гор.** Отдельный сид (`seed ^ 0xC2B2AE35`), частота **0.00095**,
    амплитуда **200 м**. `dome = noise*0.5+0.5` в `[0..1]`, затем `sharpened = dome + (dome²-dome)*mask`:
    на подходе к массиву (`mask` мал) гора пологая, в центре (`mask` → 1) — заметно резче.
    Так получается «резкие и не очень» без четвёртого слоя шума.
  - **Почему нельзя вернуть старую формулу.** Было `(noise*0.5+0.5) * heightScale` при частоте 0.01:
    длина волны 100 м при амплитуде 60 м даёт уклон `atan(2π·60/100)` ≈ 75°. Замеренный результат:
    средний склон **54.6°**, круче 30° — **90.6% мира**. Это были не горы, а вертикальные обои.
    После правки: средний склон **11.4°**, круче 30° — **5.3%**, пешком проходимо **91.6%**.
- **Биомный модификатор высоты — прибавка в МЕТРАХ, не множитель.** `mountainHeightDelta = 0`
  (горы уже в формуле), `swampHeightDelta = -8` (болото просаживает низины).
  Множитель (`baseHeight * scale`) при постоянном смещении 44 м искажал бы рельеф:
  болото ×0.55 уводило бы низины под воду. Поля `mountainHeightScale` / `swampHeightScale`
  оставлены в конфиге для совместимости и **не используются**.
- `heightScale = 260` — это **кламп формулы**, а не цель рельефа. Держать его выше
  фактического максимума (`baseHeightOffset + baseHeightAmplitude + mountainAmplitude`),
  иначе горы срежутся в плоские плато.
- Реализация: `baseHeight(x,z)` от шума → `ApplyBiomeModifier` → `ApplyPOIFlattening(x, z)`.
  Flattening — **часть** `SampleHeight`, а не постпроцесс над готовым массивом.
- **Порядок инициализации (разрывает цикл `HeightField` ↔ `POIManager`), обязателен именно такой:**
  1. `heightField.Initialize(worldConfig, biomes)` — POI ещё нет, flattening выключен.
  2. `poiManager.Initialize(seed, poiConfig, heightField, biomes)` — читает **только**
     `SampleBaseHeight` и `SampleBaseSlopeDegrees` (без flattening).
  3. `heightField.BindPOISource(poiManager)` — с этого момента `SampleHeight` учитывает площадки.

  Пока источник POI не привязан, `ApplyPOIFlattening` возвращает высоту без изменений
  (не бросает исключение — иначе M1 не запустится до M3). `HeightField` — единственный объект,
  который держит ссылку на `POIManager`; обратная ссылка идёт через интерфейс-параметр `Initialize`,
  а не через поле.
- Дороговизна: `SampleHeight` вызывается миллионы раз. Кэш на чанк (`float[65*65]`) + функция
  `SampleHeightBilinear(x, z)` по кэшу для потребителей внутри одного чанка (растительность, меш дороги).

### 4.6 Биомы
Стартовый набор — 5 биомов, привязанных к ассетам проекта (`BiomeConfig` — ScriptableObject на каждый):

| id | Имя | Характер | Растительность (из проекта) |
|---|---|---|---|
| 0 | `Elven` | светлый лес, равнины с холмами | `TreePink1`, `TreeYellow1`, `Tree_01..05`, `Bush_01..03`, `Flower1..4` |
| 1 | `Plains` | открытые поля, трава, редкие камни | `Grass1..4`, `PlantEx1..4`, камни |
| 2 | `Mountains` | скалы, крутые склоны, почти без деревьев | только камни, `SM_Env_Moss_*` |
| 3 | `Swamp` | низины у воды, dead-деревья | `TreeDead1/2`, `TreeStump`, `SM_Env_Plant_Fern_*` |
| 4 | `DarkFantasy` | мрачный лес | `Tree1..3`, `FallenBranch`, `Ivy1/2`, `LightingPlant1/2` |

- Определение биома: **второй шум** (температура/влажность), частота ~0.005, + правило высоты
  (выше `mountainHeightThreshold` → Mountains, ниже `waterLevel + swampBand` → Swamp).
- Веса считаются непрерывно (не «победитель забирает всё»), сумма весов нормализуется к 1.
  Ненормализованные веса дают выцветание цветов к серому — это проверяется чек-листом.
- Цвет вершины = сумма `BiomeConfig.vertexColorGround * weight_i`, затем `Color.linear` → `Color32`.
- Смена биома обязана быть плавной по пространству: резкие границы = резкие полосы цвета на террейне.

### 4.7 POI (точки интереса)
- POI — это: поселения/лагеря, входы в данжи/руины, природные достопримечательности.
  Реальный спавн зданий — **снаружи системы**, через `BuildingSpawner`.
- Позиции — детерминированный **глобальный** Poisson-disk по мировой координате, ячейка/сид от глобальной
  клетки, НЕ «Poisson внутри чанка с сидом чанка» (иначе `minDistance` рвётся на границе чанков и
  позиции нестабильны при смене view distance).
- POI имеет **стабильный детерминированный `id`** от позиции — он ключ для кэша A* и для сохранений.
- Площадка: прямоугольник `platformSize` (8×8, 12×16, 20×20 — список в `POIConfig`), выбирается
  детерминированно от `id`. Ориентация площадки — по осям (без поворота), чтобы flattening был дешёвым.
- Flattening: для клетки внутри площадки — плавный переход
  `t = clamp(max(|dx|/halfW, |dz|/halfH), 0, 1)`; `h = lerp(poiHeight, baseHeight, smoothstep(t))`.
  `poiHeight` = высота **до** flattening в центре площадки (не средняя по площадке — иначе площадка
  «плывёт» при повторной генерации).
- Ограничения: POI не ставится на воду и на склон > `maxSlopeDegrees`; площадка не может пересекать
  другую площадку. Проверка — при выборе позиции, а не после.
- **Инвариант**: `max(platformSize) <= chunkSize / 2`. При 64 м чанке и площадке ≤ 32 м выборка
  «3×3 чанков вокруг» гарантированно накрывает все площадки, влияющие на чанк. В `POIConfig.OnValidate`
  обязательна проверка с `Debug.LogError`.

### 4.8 Дороги
- Граф: POI → **Delaunator** (триангуляция) → фильтр длинных рёбер (`maxEdgeLength`) →
  **MST (Краскал + Union-Find с path compression)** → добавить 15–20 % не-MST рёбер (сортировка по весу)
  для развилок (degree > 2) и циклов.
- Пересчёт сети — **только** при изменении набора POI, не каждый кадр. Цель < 2 мс на 100 POI.
- Пути: **A\*** по сетке 1 × 1 м, 8 направлений, эвристика **octile** (диагональ = 1.414), свой `BinaryHeap`.
  Стоимость: база 1; вода `waterCost`; склон > `maxSlopeDegrees` — запрет (не «дорого», а непроходимо);
  лес — множитель; **площадка POI — проходима** (это концы маршрута, «непроходимо» = маршрут не доедет).
- Отмена: `CancellationToken` (POI выгрузился → путь не нужен). Кэш путей по ключу `(poiA.id, poiB.id)`.
- Меш: два ряда вершин (левая/правая кромка), Y из `SampleHeight`, **UV вдоль пути** обязателен
  (U — по длине, V — поперёк), сглаживание пути (Catmull-Rom или Chaikin, 2 итерации).
  `LineRenderer` — **запрещён**.

### 4.9 Растительность
- Расстановка — **Burst** `IJobParallelFor` (это единственное место, где Burst обязателен на M2):
  вход — `NativeArray<float>` высот чанка, `NativeArray<int>` биомов, параметры биомов;
  выход — `NativeArray<InstanceData>` (позиция, поворот вокруг Y, масштаб, индекс префаба).
- Один префаб = один `Mesh` + один `Material` + один список матриц. Списки собираются в main thread.
- Рендер: **`Graphics.RenderMeshInstanced(in RenderParams, Mesh, int submeshIndex, NativeArray<Matrix4x4>)`**
  (Unity 6 API; `DrawMeshInstanced` с лимитом 1023 — не использовать).
  Вызывать в `LateUpdate`, `RenderParams` кэшировать (создание структуры каждый кадр = мусор).
- `material.enableInstancing` проверяется один раз при старте; при `false` — `Debug.LogWarning`
  с именем материала и префаба. Инстансинг-совместимость префабов — ответственность пользователя,
  но система обязана громко ругаться.
- Отсев на этапе расстановки: склон (min/max), дистанция до POI (`poiAvoidanceRadius`), до дороги
  (`roadAvoidanceRadius`), под водой (`height < waterLevel`), плотность = `densityPerChunk × weight(биома)`.
- Коллайдеры на растительности — **выключены по умолчанию**, включаются флагом `WorldConfig.vegetationColliders`.
  Это дорого: включать только для деревьев и только если нужно стрелять/сталкиваться.
- Тени: **только деревья** (`ShadowCastingMode.On`), трава/кусты/цветы — `Off`. Регулируется
  `VegetationConfig.castsShadows` отдельно для деревьев и для мелочи.

### 4.10 Животные
- Спавн только в загруженных чанках, `maxPerChunk` из `AnimalConfig`, выбор префаба по весам биома.
- Пул объектов + **деспавн по дистанции** (дальше `despawnDistance` от игрока — вернуть в пул).
- AI не входит в задачу. Хук: `public event Action<GameObject> OnAnimalSpawned` и `OnAnimalDespawned`.
- Префабы: `Assets/Prefabs/Animals/Horse Variant.prefab`, `Pig Variant.prefab`, `Sheep Variant.prefab`.

### 4.11 Вода (утверждено пользователем)
- Вода — **одна общая плоскость** (квад 4 вершины) на `Y = waterLevel`, растянутая под игрока,
  материал — существующий `Assets/Assets/Stylized Medieval Kingdom URP/Materials/Water IS.mat`
  (Shader Graph `Stylized Water`: refraction UV + depth fade).
- Не делать воду мешем на чанк: это overdraw × N чанков и главный убийца FPS.
- Depth Texture в URP (PC_RPAsset) **включена** — нужна для depth fade воды. Отключать только если FPS ниже цели.
- Береговая линия визуально формируется террейном (цвет песка/грязи у `waterLevel ± band`), не мешем воды.

### 4.12 Материалы и шейдеры
- Террейн: свой **URP-шейдер** `Assets/Scripts/World/Shaders/LowPolyVertexColor.shader`
  (`Shader "DarkCrossroad/LowPolyVertexColor"`): vertex color × albedo-текстура, ambient + main light,
  shadow caster pass, fog, `#pragma multi_compile_instancing`, SRP Batcher-совместимый.
  URP/Lit **не подходит** — он игнорирует vertex color.
- Растительность/POI/дороги/животные — материалы из ассетов; проверять `enableInstancing`
  (для URP/Lit это свойство материала `m_EnableInstancingVariants`).
- Текстура террейна — одна бесшовная (трава/земля), тайлинг по мировым UV; цвет биома — из vertex color.

## 5. Правила кода

- Namespace `DarkCrossroad.World`. Один **основной** тип на файл, имя файла = имя основного типа.
  Вспомогательные типы (структуры данных, enum, вложенные хелперы) допускаются в том же файле,
  если они используются только этим типом и меньше ~40 строк: `PrefabWithWeight`, `Vertex`,
  `RoadEdge`, `InstanceData`, `BinaryHeap`. Отдельный файл — только если тип используется
  в 3+ местах или самостоятелен по смыслу.
- `[SerializeField] private` + публичные свойства; публичных полей нет (кроме `struct`/DTO).
- XML-док (одна строка) над каждым `public`/`protected` членом.
- В горячем пути (`Update`, джобы, генерация) запрещены: `GameObject.Find*`, `FindObjectsOfType*`,
  `Camera.main`, `GetComponent*`, `Resources.Load`, LINQ, строковая интерполяция, `foreach` по интерфейсам,
  аллокации массивов/списков/LINQ-итераторов.
- Структуры вместо классов для данных (`ChunkData`, `POI`, `ChunkCoord`, `BuildingInstance`).
- `// TODO` — **запрещены**. Фича вне scope milestone → `throw new NotImplementedException("M[номер]")`.
- **Бюджет строк считается по `wc -l` файла целиком**, включая `using`, XML-доки, атрибуты, скобки
  и пустые строки. Это единственная объективная мера. Если указано «1500–1800 строк на M1» —
  имеется в виду суммарный вывод `Get-ChildItem -Recurse -Filter *.cs | Get-Content | Measure-Object -Line`
  по всем файлам milestone. Считать «только код без доков» — запрещено, это способ обмануть бюджет.
- Если не влезаешь в бюджет строк — **СТОП**, сказать «нужно разбить на MXXa/MXXb», не срезать углы.
- Многоточие `...` в сигнатуре промта — это **не** разрешение додумать параметры. Если сигнатура
  неполная, спросить и зафиксировать точный вид в `PROJECT_CONTEXT.md` до реализации.
- Если не уверен в API Unity 6 — **СПРОСИТЬ**, не выдумывать. Проверять через `unity_reflect` / `unity_docs`.
- `ProfilerMarker` (`Unity.Profiling`) обязателен в: `TerrainGenerator.GenerateChunk`, `MeshBuilder.Build`,
  `ChunkManager.Update`, `VegetationSpawner.BuildInstances`, `POIManager.CollectPOIs`,
  `RoadNetwork.Rebuild`, `RoadPathfinder.FindPath`.
- Комментарии и XML-доки — на русском. Идентификаторы — на английском.
- Все новые `.cs` — **UTF-8 без BOM** (в проекте есть файлы в cp1251, их не копировать и не трогать).
- **`OnValidate()` и `Awake()`/`Start()` НИКОГДА не бросают исключений.** `OnValidate` вызывается Unity
  автоматически при загрузке ассета, импорте и любом изменении в инспекторе. `throw` внутри него =
  спам в консоли, сломанный инспектор и невозможность создать конфиг. В скелете M0 было
  `private void OnValidate() => throw new NotImplementedException("M1")` — это дефект, он обязан
  быть заменён на пустое тело или на реальную валидацию в том же milestone, где создаётся ассет.
  Проверка инвариантов в `OnValidate` логирует (`Debug.LogError`) и **возвращает управление**,
  а не бросает.
- **Plain-классы (`POIManager`, `RoadNetwork`, `HeightField`, `NoiseWrapper`, `ChunkPool`,
  `ChunkStreamingPlanner`, `RoadPathfinder`, `VegetationRegistry`) не сериализуются Unity.**
  Они живут как обычные `private`-поля `WorldBootstrap`, создаются в `Awake` через `new`.
  `[SerializeReference]` не использовать — он не нужен и ломает инспектор на несериализуемых типах.
  В инспекторе видны только `MonoBehaviour` и `ScriptableObject`.
- **`RoadSegment` — MonoBehaviour и создаёт `Mesh` ⇒ только main thread.** Из фоновых задач его не звать.
- **Публичность ради тестов разрешена.** `ChunkManager.GenerateAsync`, `ChunkPool.Prewarm`,
  `TerrainGenerator.GenerateChunk` и прочие точки, которые нужны `WorldBootstrap.Regenerate()`
  или EditMode-тестам, делаются `public` (или `internal` + `InternalsVisibleTo`), а не `private`.
  Скрывать логику ради «инкапсуляции» и потом писать тесты через reflection — запрещено.
- **Сигнатуры, зафиксированные в M0 (не менять без правки этого файла):**
  `ChunkPool.Prewarm(int count, Transform parent)`, `ChunkPool.Prewarm(int count, Transform parent, int meshVertexCapacity)`
  — вторая перегрузка добавляется в M1, если понадобится предрезерв буферов; базовая остаётся.
  `ChunkManager.GenerateAsync(ChunkCoord coord) -> Awaitable<ChunkData>` — `public`.

## 6. Структура файлов (итоговая, создаётся milestone'ами)

```
Assets/Scripts/ThirdParty/                  [готово] DarkCrossroad.ThirdParty.asmdef
  FastNoiseLite/FastNoiseLite.cs                      (v1.1.1, MIT)
  DelaunatorSharp/Delaunator.cs + Interfaces/ + Models/ (MIT)

Assets/Scripts/World/                       DarkCrossroad.World.asmdef
  Core/
    ChunkCoord.cs        struct, IEquatable, хеш-функции, соседи
    Rng.cs               PCG32 + Hash(seed,x,y,salt) + FloorDiv
    ChunkState.cs        enum Unloaded, Queued, Generating, Ready, Failed
    ChunkData.cs         struct/class: heights, biomes(float[][] веса), yMin/yMax, bounds, version
    NativeMeshData.cs    обёртка Mesh.MeshData + временные NativeArray
    MeshBuilder.cs       вершинный формат, faceted-нормали, vertex colors, билд MeshData
    WorldBootstrap.cs    MonoBehaviour: единственная точка входа, порядок инициализации систем
  Config/
    WorldConfig.cs       seed, chunkSize, viewDistanceChunks, unloadHysteresis, heightScale,
                         waterLevel, noise*, biomeConfigs[], vegetationColliders, timeBudgetMs
    BiomeConfig.cs       name, id, vertexColorGround, mountainScale, swampScale, vegetation[], densityPerChunk,
                         slopes, roadAvoidanceRadius, poiAvoidanceRadius, animalPrefabs[]
    POIConfig.cs         densityPerChunk, minDistance, platformSizes[], maxSlopeDegrees, markerPrefab,
                         buildingSpawner, types[]
    RoadConfig.cs        width, material, maxSlopeDegrees, waterCost, slopeCostMultiplier, maxEdgeLength,
                         extraEdgePercent, uvScale
    AnimalConfig.cs      maxPerChunk, despawnDistance, biomeAnimalPrefabs[]
    VegetationConfig.cs  PrefabWithWeight[], globalDensityMultiplier, castsShadows, receiveShadows
  World/
    NoiseWrapper.cs      pure-функции высот/биомов поверх FastNoiseLite, без состояния после инициализации
    HeightField.cs       SampleHeight(worldX,worldZ) + ApplyPOIFlattening + кэш чанка + билинейный сэмпл
    TerrainGenerator.cs  plain class, GenerateChunk(ChunkCoord, WorldConfig, BiomeConfig[], POIConfig) → ChunkData
    Chunk.cs             MonoBehaviour: данные + MeshFilter/MeshRenderer/MeshCollider, ApplyMesh (main thread)
    ChunkPool.cs         пул GameObject И Mesh, статистика, возврат всех объектов
    ChunkManager.cs      стриминг, очередь по дистанции, гистерезис, бюджет времени на кадр
    ChunkStreamingPlanner.cs  чистая логика «какие чанки грузить/выгружать» (тестируемо без сцены)
  POI/
    POIManager.cs        глобальный детерминированный Poisson + сбор POI из окна чанков
    BuildingSpawner.cs   abstract MonoBehaviour: Spawn(POI, BuildingConfig)
    NullBuildingSpawner.cs  маркер-куб по размеру площадки
    BuildingConfig.cs    ScriptableObject: размеры, prefabToPlaceLater, тип POI
  Vegetation/
    VegetationSpawner.cs   Burst-джоб расстановки + RenderMeshInstanced
    VegetationRegistry.cs  список префабов → меш/материал/матрицы, проверка enableInstancing
  Roads/
    RoadNetwork.cs       Delaunay + Kruskal MST + 20% доп. рёбер, стабильный id POI
    RoadPathfinder.cs    A*, BinaryHeap, octile, CancellationToken, кэш путей
    RoadMeshBuilder.cs   меш дороги, UV вдоль пути, сглаживание, RoadSegment
  Animals/
    AnimalSpawner.cs     спавн/деспавн по дистанции, пул, event-хуки
  Debug/
    WorldDebugHUD.cs     FPS, чанков загружено/в очереди, POI, draw calls, кнопки регенерации
    FlyCameraController.cs  WASD + мышь, ускорение (только для сцены AutoMap)
  Shaders/
    LowPolyVertexColor.shader

Assets/Settings/World/       .asset: WorldConfig, 5 × BiomeConfig, POIConfig, RoadConfig, AnimalConfig, VegetationConfig
Assets/Materials/World/      материалы террейна/дороги/маркеров
Assets/Scenes/AutoMap.unity  тестовая сцена
Assets/Tests/EditMode/       WorldDeterminismTests.cs и др.
```

## 7. Milestones (порядок обязателен, следующий не начинать пока текущий не работает)

| # | Что | Ключевой критерий приёмки |
|---|---|---|
| **M0** | Скелет: все файлы, сигнатуры, `NotImplementedException("M[n]")`, `PROJECT_CONTEXT.md` дополняется секцией «Классы и ответственности» | Компилируется. Архитектура проверена до написания логики |
| **M1** | Шум + `HeightField` + `TerrainGenerator` + `MeshBuilder` + `Chunk`/`ChunkPool`/`ChunkManager` + сцена | Летаешь — чанки стримятся, нет швов, нет утечек, 60 FPS, консоль чистая |
| **M2a** | Растительность: Burst-расстановка, отсев по склону/воде/POI, нативные буферы на чанк | Плотность по биомам 40…120, дважды сгенерированный чанк = те же позиции, < 1.5 мс на чанк |
| **M2b** | Растительность: `VegetationRegistry`, `RenderMeshInstanced`, кэш `RenderParams`, `worldBounds`, проверка `enableInstancing` | Ни одного GameObject на дерево, draw calls по префабам, консоль чистая |
| **M3** | POI: Poisson, площадки, flattening внутри `HeightField`, маркеры | Площадка на границе чанков идеально плоская, без ступенек и наклона |
| **M4a** | Дороги: Delaunay + MST + развилки, только граф | Есть развилки (degree > 2), пересчёт < 2 мс на 100 POI |
| **M4b** | A*: пути по всем рёбрам, кэш, отмена | Путь обходит горы и воду, доходит до площадок POI |
| **M4c** | Меш дороги: UV, сглаживание, стык на площадках | Дорога лежит на рельефе, UV вдоль пути, нет разрывов на POI |
| **M5** | Животные + полировка (ProfilerMarker, запрещённые API, README, тесты) | Все чек-листы review пройдены, README воспроизводит сцену с нуля |

## 8. Сцена `AutoMap.unity`

Создаётся в M0/M1. Состав:
```
AutoMap
├── WorldBootstrap (ChunkManager + WorldConfig + POIManager + RoadNetwork + VegetationSpawner + AnimalSpawner)
├── Directional Light (Sun)         — угол 50°, интенсивность 1.2, тени Soft, shadow distance 150
├── Water Plane                     — Quad, Y = waterLevel, материал Water IS, БЕЗ коллайдера
├── FlyCamera (Camera + FlyCameraController) — для проверки стриминга
├── WorldDebugHUD (Canvas: FPS, чанки, POI, draw calls, кнопка Regenerate)
└── Volume (Global)                 — существующий профиль сцены/URP, туман Linear 60..400
```
Build Settings: `AutoMap.unity` добавляется **после** `Game.unity`, активной сценой не делается.

## 9. Чек-лист приёмки каждой итерации (заполняется в конце ответа модели)

```
[ ] компилируется без ошибок и предупреждений (Unity Console, фильтр Warning)
[ ] нет // TODO, все отложенные фичи — NotImplementedException("M[n]")
[ ] нет UnityEngine.Random, Find*, Camera.main, GetComponent в Update, LINQ в горячем пути
[ ] дважды сгенерированный чанк (x,z) при одном seed даёт идентичный результат (тест)
[ ] высоты на границе чанков A и B совпадают (SampleHeight, не ChunkData соседа)
[ ] в фоне не трогаются UnityEngine.Object, кроме конфигов
[ ] Mesh создаётся только в main thread, применяется через ApplyAndDisposeWritableMeshData
[ ] пул вернул все GameObject И Mesh при выгрузке (нет роста памяти в Profiler)
[ ] ProfilerMarker на перечисленных в §5 методах
[ ] консоль чистая: нет warning об enableInstancing, утечек, null-ref
```

## 10. Известные подводные камни (проверено на этом проекте)

1. **`Assets/Plugins/*.cs` не виден из asmdef** → библиотеки лежат в `Assets/Scripts/ThirdParty` со своим asmdef.2. **`new FastNoiseLite(seed)` не существует** — только `new FastNoiseLite()` + `SetSeed`.
3. **`Assets/Scripts/Map/`** — папка занята пустой заготовкой, новый код туда не кладём (используем `Assets/Scripts/World`).
4. **9 файлов в проекте в cp1251** (`GameManager.cs`, `SettingsManager.cs`, `AimController.cs`, `HealthBar.cs`,
   `Timer.cs`, `DropManager.cs`, `ConfirmationDialog.cs`, `SoundManager.cs`, `BazeCharacterRotation.cs`).
   Их не читать как UTF-8, не пересохранять, не трогать.
5. **`Assets/Assets/`** — вложенная папка с паками; путь к ассетам мира начинается именно с неё.
6. **Старый `Assets/TerrainMaterials/New Terrain.asset`** — не использовать, мир мешами, а не Terrain.
7. **`Graphics.DrawMeshInstanced` и `MaterialPropertyBlock`** — не использовать, только `RenderMeshInstanced`.
8. **`Mesh.RecalculateNormals`** — не использовать, нормали считаются вручную (faceted).

### Подводные камни, найденные на M1 (проверено на живом Unity 6000.2.10f1)

9. **`Mesh.AllocateWritableMeshData` работает ТОЛЬКО в main thread.** Из фонового потока летит
   `UnityException: CreateNewMeshDatas can only be called from the main thread`.
   Это уточняет §4.2: в фоне НЕЛЬЗЯ выделять `MeshData`. Правильный порядок:
   аллокация в main (≈0.003 мс, замерено) → `await Awaitable.BackgroundThreadAsync()` →
   `SetVertexBufferParams`/`SetIndexBufferParams`/`GetVertexData`/`GetIndexData`/`SetSubMesh`
   и вся запись (это и есть дорогие ~5–7 мс) → `await Awaitable.MainThreadAsync()` →
   `ApplyAndDisposeWritableMeshData`. Все операции с уже выделенным `MeshData`, кроме аллокации,
   в фоне разрешены и проверены.
10. **Порядок атрибутов в вершинном буфере задаёт ПОРЯДОК ЗНАЧЕНИЙ `VertexAttribute`, а не порядок
    переданных дескрипторов.** `MeshData` сортирует атрибуты по enum: `Position`(0), `Normal`(1),
    `Tangent`(2), `Color`(3), `TexCoord0`(4). Дескрипторы, объявленные в обратном порядке,
    всё равно дают смещения 0/12/24/28. Поэтому `Vertex` обязан иметь порядок полей
    **`float3 Position; float3 Normal; Color32 Color; float2 Uv;`** (размер 36 байт).
    Если поменять `Uv` и `Color` местами (как было в скелете M0), UV и цвета читаются из чужих
    смещений: нормали и позиции при этом остаются верными, поэтому баг не виден на глаз —
    он проявляется только чтением `mesh.uv` / `mesh.colors32`.
11. **`MeshData.SetSubMesh` валидирует индексный буфер немедленно.** Если заполнять индексы
    ПОСЛЕ `SetSubMesh`, летит `ArgumentException: Index buffer element #0 (value N) is out of bounds`,
    потому что в буфере ещё лежит неинициализированная память. Правильный порядок:
    `SetIndexBufferParams` → заполнить индексы → `SetSubMesh`. По той же причине
    `subMeshCount` выставляется до `SetSubMesh`: у свежего `MeshData` он равен 0 и вызов падает
    с `Invalid submesh index - got 0, should be [0,0)`.
12. **`Mesh.MeshData` — структура-обёртка над указателем, и её нельзя менять через свойство.**
    `nativeMeshData.Data.subMeshCount = 1` не компилируется (`CS1612`). Нужно взять локальную копию
    (`Mesh.MeshData data = buffers.Data;`), править её и вернуть обратно в поле. Нативные вызовы
    внутри работают по общему указателю, поэтому такой паттерн корректен.
13. **`Awaitable<T>` НЕ имеет свойства `IsCompleted`** (оно есть только у негенерик `Awaitable`).
    Поэтому схема «запустить `await`-задачу и опрашивать её готовность в `Update`» невозможна.
    Рабочая схема стриминга: счётчик `_inFlightCount` + `Queue<ChunkData> _ready`, куда
    `async`-метод кладёт результат уже после `await Awaitable.MainThreadAsync()`.
14. **Объект чанка позиционируется через `transform.position = origin`, а вершины меша — ЛОКАЛЬНЫЕ
    (0..size).** Если записать в вершины мировые координаты, чанк уедет на удвоенный origin,
    а `mesh.bounds` перестанут соответствовать локальному пространству. По той же причине
    `ChunkData.Bounds` — локальные границы меша; мировые получаются добавлением `transform.position`.
    UV при этом считаются от МИРОВЫХ координат (`origin + position`), иначе текстура повторяется в каждом чанке.
15. **Winding-порядок проверен экспериментально:** `cross(b - a, c - a)` для `a = (x, z)`,
    `b = (x, z+1)`, `c = (x+1, z)` даёт нормаль в +Y. Треугольники квада:
    `(a, b, c)` и `(b, d, c)`, где `d = (x+1, z+1)`. Обратный порядок даёт нормаль в −Y и чёрный террейн.

### Открытые вопросы M1

- **Бюджет строк M1 превышен: 2192 строки `.cs` против 1500–1800 (без шейдера, он отдельно 364 строки).**
  Причина — 4 открытия из списка выше (9–12), потребовавшие комментариев-предупреждений в коде,
  и развёрнутые XML-доки. Логику это не раздувает, но формально бюджет нарушен — решение за заказчиком:
  принять как есть либо разделить M1 на M1a/M1b задним числом.
- **Фоновый бюджет чанка: 6.63 мс при цели < 6 мс** (замерено в редакторе, `GenerateChunk` 3.79 мс
  + `BuildTerrainMeshData` 2.73 мс). Основной потребитель — `FastNoiseLite.GetNoise`, вызываемый
  6561 раз на высоты и столько же на веса. Кандидат на оптимизацию в M2: кэшировать веса биомов
  на узел вместо повторного сэмпла, либо понизить `noiseOctaves` до 3. В билде (не в редакторе)
  время будет ниже — по PROJECT_CONTEXT профилировать надо в билде.
- **Main thread на применение: 0.016 мс** (бюджет < 1 мс) — с большим запасом.


## 11. Классы и ответственности (добавлено на M0)

35 файлов в `Assets/Scripts/World` (34 `.cs` + 1 `.shader`), только сигнатуры, тела — `NotImplementedException("M[n]")`.

### Core/
| Класс | Ответственность | Зависит от |
|---|---|---|
| `ChunkCoord` | координата чанка, `FloorDiv`-переход из мира, соседи | — |
| `Rng` | детерминированный PRNG и целочисленный `Hash(seed,x,y,salt)` | — |
| `ChunkState` | состояние чанка в стриминге | — |
| `ChunkData` | высоты, веса биомов, границы; **без ссылок на `UnityEngine.Object`** | `ChunkCoord` |
| `NativeMeshData` + `Vertex` | нативные буферы меша до применения в main thread | `Unity.Collections`, `Unity.Mathematics` |
| `MeshBuilder` | faceted-вершины террейна и дороги в `Mesh.MeshData` | `ChunkData`, `WorldConfig`, `RoadConfig` |
| `WorldBootstrap` | единственная точка входа, порядок инициализации | все подсистемы и конфиги |

### Config/
`WorldConfig`, `BiomeConfig`, `POIConfig`, `RoadConfig`, `AnimalConfig`, `VegetationConfig` (+ `PrefabWithWeight`),
`BuildingConfig` — только данные, ни от чего не зависят. `POIConfig.OnValidate` проверяет инвариант
`max(platformSize) <= chunkSize / 2`.

### World/
| Класс | Ответственность | Зависит от |
|---|---|---|
| `NoiseWrapper` | чистые функции шума высот и весов биомов | `WorldConfig`, `BiomeConfig` |
| `HeightField` | единственный источник истины о высоте: шум → масштаб биома → flattening POI, кэш чанка, билинейный сэмпл | `WorldConfig`, `BiomeConfig`, `POIManager` |
| `TerrainGenerator` | фоновая генерация `ChunkData` | `NoiseWrapper`, `HeightField`, `POIManager`, конфиги |
| `Chunk` | MonoBehaviour: меш, коллайдер, состояние | `ChunkPool` |
| `ChunkPool` | пул `Chunk` **и** `Mesh` | `Chunk`, `WorldConfig` |
| `ChunkStreamingPlanner` | чистая логика «грузить/выгружать», без Unity | `ChunkCoord` |
| `ChunkManager` | стриминг, бюджет кадра, `Awaitable`-переходы потоков | `TerrainGenerator`, `ChunkPool`, `ChunkStreamingPlanner`, `POIManager` |

### POI / Vegetation / Roads / Animals / Debug
`POIManager` (глобальный Poisson, окно 3×3, `TryGetPlatformAt` для flattening) → `POIConfig`, `HeightField`.
`BuildingSpawner` (abstract) / `NullBuildingSpawner` (маркер-куб) / `BuildingConfig` — точка расширения наружу.
`VegetationSpawner` (Burst + `RenderMeshInstanced`) → `VegetationRegistry` (меш + материал + матрицы, `ValidateInstancing`).
`RoadNetwork` (Delaunay + MST) → `RoadPathfinder` (A*, `BinaryHeap<T>`, `PathCacheKey`) → `RoadMeshBuilder` → `RoadSegment`.
`AnimalSpawner` — пул и деспавн по дистанции. `WorldDebugHUD`, `FlyCameraController` — только сцена `AutoMap`.

### Решения M0, зафиксированные здесь
1. **`ChunkData.BiomeWeights` — плоский `float[]`** размером `biomeCount * (size+1)^2`, биом-мажорный порядок.
   Причина: один непрерывный блок памяти под `NativeArray` для Burst-джобы и без аллокации массивов
   на каждый биом. `float[][]` потребовал бы `biomeCount` отдельных `NativeArray`.
2. **`NativeMeshData` хранит один `NativeArray<Vertex>` (stream 0), а не отдельные потоки цвета и UV.**
   Исходное решение M0 предполагало `Vertices` + `Colors` + `Indices`, но при `Color` в том же
   stream 0 (см. подводный камень 10) отдельный поток не нужен и только добавил бы вызов
   `SetVertexBufferParams`. Индексный буфер не хранится в `NativeMeshData` как `NativeArray<int>`:
   паттерн `0..N-1` строится одним статическим массивом `ushort` на размер чанка и копируется
   через `FillSequentialIndices()`. Фактический размер `Vertex` — 36 байт
   (`float3 Position + float3 Normal + Color32 Color + float2 Uv`), проверено `Marshal.SizeOf`.
3. **Направление зависимостей** (без циклов):
   `WorldBootstrap → ChunkManager → Chunk → ChunkPool`, `ChunkManager → TerrainGenerator → {NoiseWrapper, HeightField, MeshBuilder}`,
   `HeightField → POIManager → POIConfig`, `VegetationSpawner → VegetationRegistry`, `RoadMeshBuilder → RoadConfig`.
4. **Общий stress-тест на все нулевые ссылки:** скелет намеренно не защищён от `NullReferenceException`,
   `throw new NotImplementedException` стоит первым оператором каждого метода.
   На M1 это правило отработало: `WorldBootstrap.Awake` не падает при незаполненных ссылках
   на подсистемы следующих milestone, а `NoiseWrapper`/`HeightField`/`TerrainGenerator` бросают
   `InvalidOperationException` с внятным текстом, если `Initialize` не вызывался.
5. **`#pragma warning disable CS0414/CS0169/CS0067`** в файлах с `[SerializeField]`-полями: в скелете
   поля не читаются, без подавления компилятор даёт предупреждения и чек-лист «консоль чистая» не проходит.
   Подавление снимается в том milestone, который реализует соответствующий класс.
6. **`ChunkStreamingPlanner` не использует `UnityEngine`** — только `System.Collections.Generic`.
   На M1 подтверждено: файл обходится `System` + `System.Collections.Generic`, компаратор
   сортировки хранится в поле, чтобы не аллоцировать делегат на каждый пересчёт плана.

### Решения M1, зафиксированные здесь

1. **Шум высот и шум биомов — по экземпляру `FastNoiseLite` на поток** (`[ThreadStatic]`),
   с запоминанием сида: `Regenerate()` с новым сидом пересоздаёт шум. Потокобезопасного
   `FastNoiseLite` не существует, а шарить его между фоновыми задачами нельзя.
2. **Веса биомов считаются из одного климатического шума** (smoothstep по `u`) плюс правила
   высоты. Климатические веса (`Elven`, `Plains`, `DarkFantasy`) в сумме дают ровно 1
   без нормализации, затем горы и болото «выдавливают» их пропорционально. После этого
   делается финальная нормализация и защита от нулевой суммы (`into[0] = 1`).
   Порядок биомов фиксирован индексом массива, поэтому результат не зависит от обхода.
3. **`HeightField.SampleHeightAndWeights(x, z, weightsInto)`** — основной вход для `TerrainGenerator`:
   высота и веса берутся за один сэмпл шума, а не за два. Публичные `SampleHeight`/`SampleBaseHeight`
   остаются в сигнатуре как обёртки — единственный источник истины о высоте сохранён.
4. **`ChunkManager` не хранит `Awaitable` и не опрашивает его готовность** (см. подводный камень 13).
   Схема: `_inFlightCount` + `Queue<ChunkData> _ready`; `GenerateAsync` публичный и возвращает
   `Awaitable<ChunkData>` для тестов и `Regenerate()`.
5. **Коллайдер террейна не создаётся вовсе** (`ChunkPool.CreateChunk` не добавляет `MeshCollider`).
   `Chunk.SetColliderEnabled` оставлен рабочим: он включается только при наличии коллайдера,
   которого сейчас нет. `Physics.Raycast` по террейну в M1 не находит ничего — это ожидаемо.
6. **`ChunkPool` не использует префаб** — объекты создаются кодом (`new GameObject` + компоненты) при
   расширении пула, как и допускает `PROJECT_CONTEXT.md` §11. Префаб `Chunk.prefab` не нужен.
7. **Статистика пула для проверки утечек:** `ChunkPool.CreatedChunks` / `CreatedMeshes` —
   счётчики, которые не должны расти в цикле стриминга. На M1 после трёх кругов полёта
   по миру (по 9 с) остаются 81/81 при 81 активном чанке.
8. **`ChunkManager.PeakAppliedPerFrame`** — счётчик максимума применений за кадр, для проверки
   бюджета `maxChunksAppliedPerFrame` без внешнего профилировщика. На M1 замерено значение 2.

### Решения M2a (расстановка), зафиксированные здесь

**M2 разбит на M2a (расстановка) и M2b (рендер и пул) по требованию бюджета строк.**
M2a не рисует ничего: инстансы считаются и лежат в нативной памяти, `RenderAll` бросает
`NotImplementedException("M2b")`. `VegetationRegistry` остаётся нереализованным до M2b.

1. **`VegetationPlacementJob` — `IJobParallelFor`, один кандидат = один индекс выхода.**
   `ParallelWriter` не используется: он даёт нестабильный порядок. Каждый поток пишет только
   в свою ячейку `NativeArray<InstanceData>`, поэтому результат побитово одинаков при любом
   числе потоков и любом расписании. Отсеянный кандидат — это `InstanceData` с `PrefabIndex = -1`.
   `BurstCompile(FloatMode = FloatMode.Deterministic)` — запрет FMA-переассоциации.
2. **Сетка кандидатов задаётся целым шагом по узлам высот**, а не дробным: `step = round(chunkSize / sqrt(target))`,
   `side = chunkSize / step + 1`, кандидатов `side²`. Шаг в узлах нужен, чтобы склон считался
   по реальным узлам сетки высот, а не по интерполяции. Целевое число кандидатов —
   `meanDryDensity × globalDensityMultiplier × candidateMultiplier (K = 3) / dryFraction`.
   Число кандидатов берётся по средней плотности чанка: сторона сетки обязана быть известна
   до запуска джобы, точные веса внутри неё считаются уже в джобе.
3. **`BiomeConfig.densityPerChunk` — объектов на чанк СУШИ, а не на весь чанк.**
   В болоте под водой стоит 60–80 % площади (`Swamp`-чанки замерены на 62–82 %), и при
   трактовке «на весь чанк» биом выглядел бы пустым: на оставшиеся 20 % суши приходилось бы
   впятеро меньше объектов. Поэтому доля суши считается по полной сетке высот (проход
   фиксированный: `for z → for x`), а вероятность выживания нормируется на число кандидатов
   **на суше** (`VegetationParams.CandidateDensity`), а не на общее число кандидатов.
   Вода отсеивается в джобе до броска на выживание — иначе мокрый чанк получил бы меньше
   объектов, чем сухой, при той же плотности биома.
4. **Вероятность выживания кандидата = `density(точка) × globalDensityMultiplier / CandidateDensity`.**
   Это даёт ожидаемое число объектов, равное целевой плотности, независимо от размера сетки
   кандидатов: `K` влияет только на дискретность, но не на среднее. Иначе `K` умножал бы плотность.
5. **Сид кандидата — от МИРОВОГО индекса узла:** `Rng.Hash(seed, originNodeX + x, originNodeZ + z, 7)`.
   Позиция объекта не зависит ни от размера чанка, ни от числа кандидатов, ни от порядка обхода,
   поэтому смена `candidateMultiplier` сдвигает не весь лес, а только часть точек.
   `UnityEngine.Random` и `System.Random` не используются нигде.
6. **Веса биомов в узлах кандидатов копируются в `NativeArray<float>` в main thread** из
   `ChunkData.BiomeWeights`. Джоба шум не считает: `FastNoiseLite` не Burst-совместим
   и не потокобезопасен, а веса в `ChunkData` уже посчитаны генератором террейна.
7. **Склон — максимальная разность высот по четырём соседям на расстоянии шага сетки,
   `atan(dy / dx)` в градусах.** Отсутствующий сосед (кромка чанка) даёт вклад 0, а не 90°:
   иначе вдоль всех границ чанков появлялись бы полосы без деревьев и с одними камнями.
   Правила: дерево — `slope <= MinSlopeForTrees` биома, камень — `slope >= MaxSlopeForRocks`
   биома (0 — без ограничения), трава/цветы — без ограничения по склону.
8. **`PrefabWithWeight` получил поле `Kind` (`VegetationKind`: Plant / Tree / Rock).**
   Без категории в конфиге правило склона применить нечем: «дерево или камень» — свойство
   префаба, а не файла. Порядок полей структуры сохранён (`Prefab`, `Weight`, `MinScale`,
   `MaxScale`, `Kind`) — она сериализуется в ассетах, менять порядок нельзя.
9. **Плоская таблица префабов `NativeArray<PrefabEntry>`:** `BiomeIndex = -1` — общий префаб
   из `VegetationConfig.Prefabs`, доступный всем биомам (камни); `BiomeIndex >= 0` —
   префаб биома. Вес записи умножается на вес биома в точке; для общих префабов порог склона
   берётся у доминирующего биома точки. Порядок записей: сначала общие, затем по биомам —
   фиксирован, от него зависит результат взвешенного выбора.
   Дубли префабов не удаляются (это был бы тихий сюрприз), а логируются один раз при старте.
10. **Позиция Y — ровно высота террейна** (`heights[z * (size+1) + x]`) плюс
    `VegetationConfig.yOffset` (по умолчанию 0). Поворот — только `quaternion.RotateY`,
    масштаб — равномерный из `[MinScale, MaxScale]`.
11. **`VegetationSpawner.Exclusion` — `Func<float, float, bool>` (true = точка запрещена).**
    Один делегат-предикат вместо интерфейса: M3 подключит к нему площадки POI, M4 — дороги.
    Сложная абстракция не заводится, как и требует промт M2.
12. **`InstanceData` хранится в `NativeArray<InstanceData>` (`Allocator.Persistent`) на чанк**,
    в словаре `ChunkCoord → ChunkInstances`. Отсев по `Exclusion` **сжимает массив на месте
    с сохранением порядка**, поэтому первые `Count` элементов — принятые объекты, а порядок
    не зависит от того, какие кандидаты отсеялись. Длина буфера = число кандидатов.
    `ReleaseInstances(coord)` освобождает буфер; `OnDestroy` освобождает всё.
13. **`ChunkData.Coord` заполняется через `ChunkData.Reset(coord)`** — `TerrainGenerator` создаёт
    новый `ChunkData(size, biomeCount)` с координатой `(0,0)` и вызывает `Reset`. В тестах
    и в замерах координату нужно задавать так же, иначе инстансы уедут в чанк `(0,0)`.
14. **`ChunkManager.SetVegetationSpawner(spawner)`** — отдельный сеттер, а не параметр
    `Initialize`: `WorldBootstrap` создаёт растительность после менеджера, а чанки, применённые
    до подключения, останутся без инстансов до ближайшей выгрузки. Порядок в `Awake` обязателен:
    `ChunkManager.Initialize` → `VegetationSpawner.Initialize` → `SetVegetationSpawner`.
15. **`VegetationConfig.CandidateMultiplier` (K) и `YOffset`** добавлены в конфиг; `BiomeConfig`
    получил `WaterAvoidanceBand`. `OnValidate` в обоих конфигах правит диапазоны и **не бросает**.
16. **Тестовой сборке `DarkCrossroad.EditModeTests` добавлены ссылки `Unity.Collections`
    и `Unity.Mathematics`**: без них тест, читающий `NativeArray<InstanceData>`, не компилируется
    (`CS0012: The type 'float3' is defined in an assembly that is not referenced`).
17. **`ScriptableObject`-ассеты правятся через `SerializedObject`, а не перезаписью YAML вручную.**
    Ручная правка `.asset` в обход `AssetDatabase` оставляет `EditorUtility.SetDirty` невызванным,
    и Unity перезаписывает файл своим состоянием в памяти при следующем сохранении.

### Замеры M2a (живой Unity 6000.2.10f1, редактор)

Расстановка 112 чанков (view distance 5): 5369 инстансов, `vegChunks == loaded` (112 = 112),
средняя длительность `BuildInstances` **0.206–0.46 мс** при бюджете < 1.5 мс.
Плотность по биомам (объектов на чанк суши, `globalDensityMultiplier = 0.7`):

| Биом | Чанков | Среднее | Мин | Макс | `densityPerChunk × 0.7` |
|---|---|---|---|---|---|
| Elven | 15 | 55.7 | 42 | 70 | 63.0 |
| Plains | 15 | 53.7 | 43 | 63 | 42.0 |
| Mountains | 15 | 47.3 | 38 | 55 | 49.0 |
| Swamp | 15 | 48.1 | 0 | 84 | 63.0 |
| DarkFantasy | 15 | 53.1 | 45 | 67 | 56.0 |

Целевой коридор 40…120 объектов на чанк выдержан всеми биомами. Минимум 0 у `Swamp` —
это чанк, целиком залитый водой: ставить там нечего by design.


