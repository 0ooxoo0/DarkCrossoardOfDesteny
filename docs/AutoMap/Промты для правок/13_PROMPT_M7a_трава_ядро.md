# M7a — трава: патч вокруг героя, меш из треугольников, цвета

> Скопировать целиком в новый чат DeepSeek с доступом к проекту. M1, M2 и M6 работают.
> **M3/M4/M5 не сделаны** — это нормально, трава от них не зависит (см. §2).
>
> Этот промт — **только ядро**: генерация, отсев, цвет, рендер. **Ветер и приминание — в M7b**,
> в этом milestone их быть не должно ни в каком виде (ни полей, ни заглушек, ни `// TODO`).

---

Прочитай `Assets/PROJECT_CONTEXT.md`. Особое внимание: §4.1 (потоки), §4.3 (faceted),
§4.4 (детерминизм), §4.5 (высоты), §4.6 (биомы), §4.11 (вода), §4.12 (шейдеры), §5 (правила кода).

## 1. Требование пользователя (дословно, не переформулировать)

> «Процедурно генерировалась трава в определённой области вокруг героя, с учётом местности:
> только на зелёном фоне, если чанк не зелёный — трава там не спавнится. Из простых треугольников,
> для оптимизации. С учётом коллизии чанков. Цвета должны быть разными, похожими на настоящую
> траву в стиле лоуполе. Трава не должна генерироваться в воде или рядом с водой.»

Уточнено с заказчиком:

| Вопрос | Ответ |
|---|---|
| Радиус | **20–25 м вокруг героя**, плотно |
| «Зелёный фон» | **белый список биомов** (Elven, Plains) **+ оттенок от цвета земли в точке** |
| «Коллизия чанков» | **швы**: трава не рвётся и не дублируется на границе; высота — только из `HeightField` |
| Ветер, приминание | **M7b**, в этом milestone не делать |

## 2. Почему трава — патч вокруг игрока, а не часть меша чанка

Зафиксировано, **не предлагать альтернатив**:

1. Радиус травы (24 м) **не совпадает** с размером чанка (64 м). Если трава — часть меша чанка,
   она появляется и исчезает целиком при переходе границы чанка — рывок на глазах.
2. Патч снапнут к мировой сетке **4 м**, и патч ставится так, чтобы **герой был почти в его центре**
   (см. §3.3): тогда круг травы радиусом 24 м всегда покрывает героя целиком, а сам патч (56 м)
   целиком содержит этот круг. Если поставить патч «от угла сетки», герой в углу окажется
   в 33.9 м от центра — **дальше радиуса травы**, и вокруг него будет пусто. Это не мелочь,
   это самая частая ошибка в такой схеме.
3. Кандидаты берутся с **мировой решётки** шагом 0.447 м: индекс решётки `(i, j)` — целое,
   одинаковое для любого патча. Позиция травинки — чистая функция `(seed, i, j)`.
   При сдвиге патча травинки, попавшие в оба патча, дают **одну и ту же мировую позицию**:
   ни шва, ни двойного спавна. Это и есть «коллизия чанков» из требования заказчика.
4. Высота берётся из `HeightField`, а **не** из `ChunkData`. Преимущество: у чанка может быть
   не применён меш (телепорт, дальний чанк) — трава всё равно встанет на верную высоту,
   и не будет дыры по границе загруженных чанков.
5. M3/M4/M5 не сделаны и не нужны: `HeightField.SampleHeight` работает, POI-flattening выключен
   (`_poi == null` → возвращает высоту как есть). Трава подключится к POI/дорогам позже
   через существующий хук `VegetationSpawner.Exclusion` — **в этом milestone его не трогать**.

## 3. Что реализовать

| Файл | Что именно |
|---|---|
| `Assets/Scripts/World/Config/GrassConfig.cs` | Новый `ScriptableObject`: радиус, шаг, цвета, отсев, материал |
| `Assets/Scripts/World/Vegetation/GrassTypes.cs` | Новый: `GrassParams` (blittable, для джобы) |
| `Assets/Scripts/World/Vegetation/GrassPlacementJob.cs` | Новый: Burst-джоба расстановки → вершины |
| `Assets/Scripts/World/Vegetation/GrassSpawner.cs` | Новый: `MonoBehaviour`, патч, фон, применение меша |
| `Assets/Scripts/World/Shaders/LowPolyGrass.shader` | Новый шейдер (без ветра и приминания в M7a) |
| `Assets/Scripts/World/Core/WorldBootstrap.cs` | Дописать поля и инициализацию травы |
| `Assets/Scripts/World/Debug/WorldDebugHUD.cs` | Дописать: травинок, время сборки, время применения |
| `Assets/Materials/World/Grass.mat` | Материал с новым шейдером |
| `Assets/Tests/EditMode/GrassDeterminismTests.cs` | Новый: детерминизм и стабильность на границе патча |
| `Assets/PROJECT_CONTEXT.md` | Дописать §4.14 «Трава», дополнить §6 и §11 |

### 3.1 Ключевое решение: переиспользовать существующий меш-путь

**Новый вершинный формат НЕ заводить.** Трава использует уже существующие
`DarkCrossroad.World.Vertex` и `DarkCrossroad.World.NativeMeshData` **как есть**:

```csharp
Vertex { float3 Position; float3 Normal; Color32 Color; float2 Uv; }   // NativeMeshData.cs
NativeMeshData.Allocate(int vertexCount, int indexCount)                // только main thread
buffers.Vertices            // NativeArray<Vertex>, заполняется в фоне
buffers.FillSequentialIndices(); buffers.SetSingleSubMesh();            // в фоне
buffers.ApplyTo(Mesh);                                                  // main thread
```

Смысл полей для травы:

| Поле | Что кладём |
|---|---|
| `Position` | локальная позиция внутри патча (0..patchSize), Y — точная высота поверхности |
| `Normal` | нормаль земли в точке травинки (трава освещается как земля, а не как плоскость) |
| `Color` | RGB — цвет травинки, **A = 255 всегда** (альфа не используется) |
| `Uv.x` | фаза ветра 0..1 (в M7a только пишется, шейдером не читается) |
| `Uv.y` | 0 у корня травинки, 1 у кончика |

### 3.2 Геометрия: один треугольник на травинку

Травинка = **один треугольник** (требование заказчика «из простых треугольников»):

```
корень A = (x - w/2, y, z)          Uv = (phase, 0)
корень B = (x + w/2, y, z)          Uv = (phase, 0)
кончик C = (x + leanX, y + h, z + leanZ)   Uv = (phase, 1)
```

- `w` — ширина основания из `[minWidth, maxWidth]`;
- `h` — высота из `[minHeight, maxHeight]`;
- `leanX/leanZ` — наклон кончика: случайное направление, угол из `[0, maxLeanDegrees]`;
- порядок обхода — **A, B, C** (нормаль плоско вверх, но шейдер двусторонний, `Cull Off`);
- нормаль для всех трёх вершин — **нормаль земли** в точке (посчитана по треугольнику террейна, см. §3.4).

**Вырожденный случай.** Отсеянный кандидат пишет **все три вершины в одну точку** (позиция корня,
`h = 0`). Нулевая площадь → GPU отбрасывает треугольник. Это тот же приём, что уже применён
в `VegetationPlacementJob` (отсеянный кандидат пишет `PrefabIndex = -1`): никакой компакции,
никаких атомарных счётчиков, никаких гонок, порядок вершин стабилен между перестройками.

### 3.3 Числа (зафиксированы, менять только через конфиг)

| Параметр | Значение | Смысл |
|---|---|---|
| `radiusMeters` | **24** | радиус отсева по кругу вокруг героя |
| `cellSizeMeters` | **4** | шаг снаппинга патча к мировой сетке |
| `patchSizeMeters` | **56** | сторона патча, кратна `cellSize` (14 клеток) |
| `densityPerSqm` | **5** | травинок на м² |
| `candidateStep` | `1/sqrt(densityPerSqm)` = **0.4472 м** | шаг мировой решётки кандидатов |
| кандидатов по оси | `ceil(56 / 0.4472) = ` **126** | фиксировано конфигом, не зависит от отсева |
| всего кандидатов | `126 × 126 = ` **15 876** | |
| вершин | `15 876 × 3 = ` **47 628** | **< 65 535 ⇒ `IndexFormat.UInt16`**, память ~1.7 МБ |
| узлов сетки высот | `59 × 59 = ` **3 481** | `gridNodes = patchSize + 3` = 59, см. §3.4 |
| принятых | круг 24 м = 1810 м² × 5 ≈ **9 050** травинок | после отсева по кругу/воде/склону/биому |

**Привязка патча — считать ровно так, иначе трава уедет от героя:**

```csharp
int half   = Mathf.RoundToInt(patchSize * 0.5f);            // 28
int margin = Mathf.RoundToInt(cellSize * 0.5f);             // 2
float originX = Mathf.Floor((target.x - half + margin) / cellSize) * cellSize;
float originZ = Mathf.Floor((target.z - half + margin) / cellSize) * cellSize;
```

Почему именно так, а не «`floor(p / cellSize) * cellSize`»:

| Вариант | Смещение героя от центра патча | Итог |
|---|---|---|
| `floor(p / cellSize) * cellSize` | **от 24 до 28 м** | герой стоит **на краю** своего же патча ⇒ круг травы 24 м **обрезан**, вокруг пусто |
| формула выше | **от −2 до +2 м** | круг 24 м целиком влезает в патч: `24 + 2 = 26 ≤ 28` |

Ошибка «патч от угла сетки» — самая частая в такой схеме, и она не видна на глаз в центре карты:
она проявляется как проплешина вокруг героя, которая то появляется, то исчезает.

**Ассерт в рантайме** (один раз при инициализации, не каждый кадр):
`patchSize * 0.5f >= radiusMeters + cellSize * 0.5f`. Если не выполнено — `Debug.LogError`
и **не строить траву** (не бросать исключение).

**Проверка лимита UInt16 в `OnValidate`:** если `ceil(patchSize / candidateStep)^2 * 3 > 65535`,
писать `Debug.LogError` и **возвращать управление** (не бросать исключение, см. §5 PROJECT_CONTEXT).

Вершинный буфер **выделяется на всех кандидатов** и переиспользуется между перестройками —
длина всегда одна и та же при неизменном конфиге. Переаллокации быть не должно.

**Кандидаты — на мировой решётке.** Мировая позиция кандидата считается от **абсолютного** индекса
решётки, а не от локального индекса внутри патча:

```csharp
// i, j — целые индексы в МИРОВОЙ решётке шага candidateStep
int i0 = (int)Mathf.Floor(originX / candidateStep);
int j0 = (int)Mathf.Floor(originZ / candidateStep);
float worldX = (i0 + ix) * candidateStep;     // ix — индекс внутри патча, 0..125
float worldZ = (j0 + jy) * candidateStep;
Rng rng = new Rng(Rng.Hash(seed, i0 + ix, j0 + jy, GrassSalt));   // хеш ОТ МИРОВЫХ индексов
```

Хеш обязан брать **мировые** индексы `(i0+ix, j0+jy)`. Если взять локальные `(ix, jy)`,
травинка на одном и том же месте мира получит разные высоту/цвет/наклон в соседних патчах —
это и есть шов, которого заказчик просил не допустить.

### 3.4 Высоты: точная поверхность террейна, а не билинейная интерполяция

Террейн — не гладкая поверхность, а два треугольника на квад 1×1 м с диагональю `b–c`:

```
a = (x,   z)     b = (x, z+1)
c = (x+1, z)     d = (x+1, z+1)
треугольник 1: (a, b, c)      треугольник 2: (b, d, c)
```

(`MeshBuilder.BuildTerrainMeshData`, строки 79 и 81 — **не перепроверять, читать**.)

Билинейная интерполяция высот дала бы расхождение до нескольких сантиметров на склоне —
трава торчала бы или утопала. Поэтому высота травинки считается **по тому же треугольнику**,
что и меш террейна:

```
localU = frac(x / 1)          // доля внутри квада, сетка высот 1 м
localV = frac(z / 1)
if (localU + localV <= 1) → треугольник (a, b, c):
    h = ha + (hb - ha) * localV + (hc - ha) * localU
else                      → треугольник (b, d, c):
    h = hd + (hc - hd) * (1 - localV) + (hb - hd) * (1 - localU)
```

Нормаль земли — векторное произведение рёбер того же треугольника,
`normalize(cross(b - a, c - a))` для первого, `normalize(cross(d - b, c - b))` для второго
(порядок вершин такой же, как в `MeshBuilder`, иначе нормаль будет смотреть вниз).

**Сетка высот для патча** — буфер `gridNodes × gridNodes`, где `gridNodes = patchSize + 3` (**59**),
покрывающий узлы от `origin - 1` до `origin + 57` включительно, шаг 1 м (сетка высот мира).

Запас в 3 узла — не перестраховка, а необходимость, и вот почему. Кандидаты стоят на мировой
решётке шагом 0.447 м, и первый из них может оказаться **левее** `origin` (до `origin − 0.447`).
Его квад тогда опирается на узел `origin − 1`. Если буфера хватит только с `origin`,
на дальнем краю патча высота посчитается по неполным данным — трава уйдёт под землю
полосой шириной в одну клетку. Такая ошибка видна только на краю патча и легко пропускается.

Узел `(nx, nz)` буфера = мир `(origin.x − 1 + nx, origin.z − 1 + nz)`, `nx, nz` из `0..58`.
`59 × 59 = ` **3 481 узел**.

Заполнение буфера высот и весов биомов — **обычный цикл в фоне** (не Burst, `FastNoiseLite`
не Burst-совместим):

```csharp
_heightField.SampleHeightAndWeights(worldX, worldZ, weightsBuffer);   // 1 вызов на узел
```

`SampleHeightAndWeights` уже существует и делает высоту вместе с весами за один проход шума —
второй сэмпл был бы лишним. **Проверь сигнатуру по файлу, не по этому промту.**

Замер ожидаемого времени: 3 481 узел × 2 вызова шума ≈ **0.5 мс** в фоне. Если вышло
больше 3 мс — сообщить в ответе, это повод для отдельного milestone, а не для самодеятельности.

### 3.5 Отсев — четыре правила, порядок обязателен

Порядок важен: сначала дешёвое, потом дорогое.

```
1. вне круга радиуса radiusMeters от центра патча                       → отсев
2. slopeDegrees > maxSlopeDegrees (по умолчанию 30)                     → отсев
3. height < WaterLevel + waterAvoidanceBand (полоса берётся из конфига) → отсев
4. greenWeight < greenWeightThreshold (по умолчанию 0.5)                → отсев
```

- **«Зелёный фон»** — это правило 4: `greenWeight` = сумма весов биомов из белого списка
  `greenBiomeIds` в узле сетки. Биомы берутся **по id** (`BiomeConfig.IdElven = 0`,
  `IdPlains = 1`), а **не по имени** и не по цвету.
  Дефолт `greenBiomeIds = { 0, 1 }` (Elven `#7FB069`, Plains `#A8C256`).
  Если заказчик захочет добавить Swamp (`#5A6B3B`) или DarkFantasy (`#3F5B45`) — он правит
  массив в инспекторе, код не меняется.
- **Вода.** `WorldConfig.WaterLevel` (= 28) плюс полоса `GrassConfig.waterAvoidanceBand`
  (дефолт **2 м**). Отдельного поля в `BiomeConfig` для травы не заводить: у травы своя полоса,
  деревьям и камням чужая не подходит. Плюс: если в узле есть вода и высота ниже уровня — отсев.
- **Склон** считается по разностям **уже посчитанных** высот соседних узлов сетки:
  `dhdx = (h[x+1] - h[x-1]) / (2 * nodeStep)`, аналогично `dhdz`,
  `slope = atan(sqrt(dhdx² + dhdz²)) * Rad2Deg`. **Никаких дополнительных вызовов
  `SampleSlopeDegrees` — это 3 лишних полных сэмпла шума на каждого кандидата.**
- Радиус (правило 1) — квадрат расстояния против `radius²`, `sqrt` не вызывать.

### 3.6 Цвет: палитра × оттенок земли, с градиентом у корня

Требование «цвета должны быть разными, похожими на настоящую траву».

```
paletteColor = palette[rng.Range(0, palette.Length)]      // выбор из палитры, детерминированно
groundColor  = Σ (weights[i] * biomeGroundColor[i])        // «оттенок от цвета земли в точке»
tint         = lerp(paletteColor, groundColor, groundTintStrength)   // дефолт 0.3
color        = tint * rng.Range(shadeMin, shadeMax)                   // разброс яркости 0.85..1.15
```

Палитра по умолчанию (`GrassConfig._palette`, 6 цветов — от жёлто-зелёного к тёмно-зелёному,
подобрана под цвета земли Elven/Plains):

| # | HEX | Смысл |
|---|---|---|
| 0 | `#7CB342` | светлая трава |
| 1 | `#689F38` | основная |
| 2 | `#558B2F` | основная тёмная |
| 3 | `#9CCC65` | выгоревшая на солнце |
| 4 | `#33691E` | тень у корней |
| 5 | `#8BC34A` | молодой побег |

**Градиент у корня.** У корневых вершин (`Uv.y = 0`) цвет умножается на `rootShade`
(дефолт **0.65**), у кончика — на 1. Это даёт затенение у земли и читаемый объём без единой
текстуры. Считается прямо в джобе: у травинки две корневые вершины и одна кончиковая,
так что цвет корня и цвет кончика — две разные величины.

**`groundColor` берётся по весам биомов в узле сетки**, цвета — из **blittable**-таблицы.
В `BiomeParams` (существующая структура в `VegetationTypes.cs`) **добавить одно поле**:

```csharp
/// <summary>Цвет земли биома, линейный RGB; нужен траве и растительности для тонирования.</summary>
public float3 GroundColor;
```

Заполнить его в `VegetationSpawner.Initialize` рядом с остальными полями `BiomeParams`.
`BiomeConfig.VertexColorGround` — managed-объект, в Burst-джобу его передать нельзя,
именно поэтому цвет обязан лежать в blittable-структуре. **Порядок полей `BiomeParams`
не менять** — дописывать только в конец.

### 3.7 Сигнатуры (зафиксированы, не додумывать)

```csharp
namespace DarkCrossroad.World
{
    /// <summary>Настройки травяного патча: радиус, плотность, палитра, отсев.</summary>
    public class GrassConfig : ScriptableObject
    {
        public float RadiusMeters { get; }            // 24
        public float CellSizeMeters { get; }          // 4
        public float PatchSizeMeters { get; }         // 56 (кратно CellSizeMeters: 14 клеток)
        public int GridNodes { get; }                 // 59 = PatchSizeMeters + 3, НЕ поле конфига:
                                                      // вычисляется, покрывает origin-1 .. origin+57
        public int CandidateSide { get; }             // 126, вычисляется из PatchSizeMeters/CandidateStep
        public float DensityPerSqm { get; }           // 5
        public float MinHeightMeters { get; }         // 0.25
        public float MaxHeightMeters { get; }         // 0.55
        public float MinWidthMeters { get; }          // 0.06
        public float MaxWidthMeters { get; }          // 0.13
        public float MaxLeanDegrees { get; }          // 22
        public float MaxSlopeDegrees { get; }         // 30
        public float WaterAvoidanceBand { get; }      // 2
        public int[] GreenBiomeIds { get; }           // { 0, 1 }
        public float GreenWeightThreshold { get; }    // 0.5
        public Color[] Palette { get; }               // 6 цветов, см. §3.6
        public float GroundTintStrength { get; }      // 0.3
        public float RootShade { get; }               // 0.65
        public float ShadeMin { get; }                // 0.85
        public float ShadeMax { get; }                // 1.15
        public Material Material { get; }             // Grass.mat
        public int CandidateStep { get; }             // НЕ поле: вычисляется как 1f / sqrt(DensityPerSqm)
    }

    /// <summary>Неизменяемые параметры расстановки травы, передаются в Burst-джобу по значению.</summary>
    public struct GrassParams
    {
        public int Seed;
        public int CandidateSide;     // 126: число кандидатов по оси
        public float CandidateStep;   // 0.4472
        public int GridNodes;         // 59: сторон сетки высот (patchSize + 3), 1 м на узел
        public float PatchSize;       // 56
        public float Radius;          // 24
        public int GridOriginI;       // мировой индекс решётки кандидатов левого нижнего угла
        public int GridOriginJ;
        public float WaterLevel;
        public float WaterBand;
        public float MaxSlopeDegrees;
        public float MinHeight;
        public float MaxHeight;
        public float MinWidth;
        public float MaxWidth;
        public float MaxLeanRadians;
        public float GreenWeightThreshold;
        public float GroundTintStrength;
        public float RootShade;
        public float ShadeMin;
        public float ShadeMax;
        public int BiomeCount;
        public int GreenBiomeMask;    // битовая маска: бит i = биом i в белом списке (до 32 биомов)
        public int PaletteSize;
    }

    /// <summary>Burst-расстановка травы по сетке кандидатов патча.</summary>
    [BurstCompile(FloatMode = FloatMode.Deterministic)]
    public struct GrassPlacementJob : IJobParallelFor { /* ... */ }

    /// <summary>Трава вокруг героя: патч, снапнутый к мировой сетке, и его меш.</summary>
    public class GrassSpawner : MonoBehaviour
    {
        public bool IsInitialized { get; }                                  // выводить из поля, НЕ авто-свойство
        public int BladeCount { get; }                                      // принятых травинок в патче
        public double LastBuildMs { get; }
        public double LastApplyMs { get; }
        public Vector2 PatchOrigin { get; }                                 // мировой origin патча, НЕ индекс
        public int RebuildCount { get; }                                    // сколько раз перестраивали

        public void Initialize(WorldConfig cfg, GrassConfig gcfg, BiomeConfig[] biomes, HeightField height, Transform target);
        public void SetVisible(bool visible);
        public void ReleaseAll();
    }
}
```

`GrassSpawner` **НЕ** использует `VegetationSpawner.Exclusion` в этом milestone — хук
подключится позже, когда появятся дороги и POI (M4/M3).

### 3.8 Порядок кадра — как в проекте, не изобретать

```
Update (main):
  if (!IsInitialized || _target == null) return;

  // origin — МИРОВЫЕ координаты (не индекс клетки). Формула из §3.3, не «floor(p/cell)*cell».
  Vector2 origin = SnapOrigin(_target.position);          // см. §3.3
  if (origin == _patchOrigin && _mesh != null) return;    // ничего не изменилось — выходим
  _patchOrigin = origin;

  // Прежний буфер возвращается в пул/освобождается только ПОСЛЕ применения нового,
  // иначе на время перестройки пропадёт старый меш (см. правило про мигание ниже).
  buffers = NativeMeshData.Allocate(vertexCount, indexCount);   // ТОЛЬКО main thread
  RebuildPatchAsync(origin);                                     // fire-and-forget Awaitable

RebuildPatchAsync (async Awaitable):
  await Awaitable.BackgroundThreadAsync();
    - заполнить NativeArray<float> высот gridNodes² и весов gridNodes² × biomeCount
      через HeightField.SampleHeightAndWeights (обычный цикл, НЕ Burst), origin — в узлах 1 м
    - job.Schedule(candidateCount, 64).Complete()               // Burst, в фоне
    - buffers.FillSequentialIndices(); buffers.SetSingleSubMesh();   // в фоне
  await Awaitable.MainThreadAsync();
    - buffers.ApplyTo(_mesh)                                    // main thread
    - transform.position = new Vector3(origin.x, 0f, origin.y);
    - Shader.SetGlobalVector(GrassPatchOriginId, new Vector4(origin.x, 0f, origin.y, 0f));  // M7b
    - вернуть ПРЕЖНИЙ NativeMeshData в Dispose()                // только теперь, не раньше
```

Правила, которые нельзя нарушить:

- `NativeMeshData.Allocate` — **только main thread** (проверено на живом Unity: из фона летит
  `CreateNewMeshDatas can only be called from the main thread`).
- Перестройка запускается **не каждый кадр**, а только при смене `origin`. При снапе 4 м
  и ходьбе 5 м/с это раз в ~0.8 с.
- **Две перестройки не должны идти одновременно.** Если игрок бежит быстрее, чем строится патч,
  вторая задача стартует поверх первой и они подерутся за общий `Mesh`. Защита — булев флаг
  `_rebuilding`: пока он `true`, `Update` не запускает новую задачу, а запоминает последний
  `origin` в `_pendingOrigin`; по завершении — сразу строится по нему, если он отличается
  от применённого. Без этого получите «трава мигает и дёргается» на быстром беге.
- Пока новая перестройка не завершилась, **старый меш продолжает рисоваться**: прежний
  `NativeMeshData` освобождается только после `ApplyTo` нового. Обратный порядок даст
  пустой меш на 2–4 кадра — заметное мигание.
- `Mesh` создаётся **один раз** в `Awake`, переиспользуется; `mesh.Clear()` не вызывать.
- `Mesh.RecalculateNormals` / `RecalculateBounds` — **запрещены** (§10.8).
  Границы меша выставить вручную: `mesh.bounds = new Bounds(центр патча, size)`.
- `ProfilerMarker` обязателен: `GrassSpawner.BuildPatch`, `GrassSpawner.ApplyPatch`.
- `Debug.Log` в цикле — запрещён.

### 3.9 Шейдер `DarkCrossroad/LowPolyGrass`

Скопировать структуру из `Assets/Scripts/World/Shaders/LowPolyVertexColor.shader`
(он в проекте рабочий — **читать его, а не писать URP-шейдер по памяти**):

- `Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }`, `Cull Off` (трава двусторонняя);
- проход `ForwardLit` (`UniversalForward`), **без** PBR: трава не должна блистать.
  Освещение — `GetMainLight()` + `LightingLambert`/`saturate(dot(N,L))` + ambient `SampleSH`.
  Если проще и надёжнее взять `UniversalFragmentPBR` с `_Smoothness = 0` — допустимо, но тогда
  `_Smoothness` обязан быть в `CBUFFER_START(UnityPerMaterial)`, иначе SRP Batcher сломается;
- проходы `DepthOnly` и `DepthNormals` (нужны URP), **`ShadowCaster` НЕ делать**:
  трава тени не отбрасывает (это ещё и экономит целый проход по 35 тыс. вершин);
- `#pragma multi_compile_instancing` не нужен — трава не инстансится;
- `#pragma multi_compile_fog` + `ComputeFogFactor`/`MixFog` — туман обязателен,
  иначе трава будет «светиться» на фоне затуманенного террейна;
- albedo = `_BaseColor * vertexColor.rgb`, `_BaseColor` по умолчанию белый;
- **`Uv` в M7a не читать.** Ветёр и приминание — M7b; в этом milestone шейдер только
  рисует статичную траву. Поля `Uv.x`/`Uv.y` заполняются в меше уже сейчас, чтобы M7b
  не переписывал джобу.

На рендерере: `shadowCastingMode = ShadowCastingMode.Off`,
`receiveShadows = false` (трава не принимает тени — иначе самозатенение 9 тыс. треугольников),
`lightProbeUsage = LightProbeUsage.Off`.

### 3.10 Подключение в `WorldBootstrap`

Дописать по образцу растительности (порядок в `Awake` обязателен, см. §11.17):

```csharp
[SerializeField] private GrassConfig _grassConfig;
[SerializeField] private GrassSpawner _grassSpawner;
...
// после блока растительности:
if (_grassSpawner != null && _grassConfig != null)
{
    _grassSpawner.Initialize(_worldConfig, _grassConfig, biomes, _heightField, _target);
}
else if (_grassSpawner != null)
{
    Debug.LogError("WorldBootstrap: у GrassSpawner не задан GrassConfig", this);
}
```

`_target` уже существует в `WorldBootstrap` и уже используется стримингом и водой — второй
цели не заводить. **Если `_target == null`, трава не строится вообще** (а не падает).

## 4. Чего в этом milestone быть НЕ должно

| Запрещено | Почему |
|---|---|
| Ветер, покачивание, `_Time` в шейдере | Это M7b |
| Приминание, `_TramplePoints`, следы игрока | Это M7b |
| `Graphics.RenderMeshInstanced` для травы | `RenderParams` не несёт per-instance цвет (проверено рефлексией); цветной ковёр через инстансы невозможен без `MaterialPropertyBlock`, а он запрещён §10.7 |
| `MaterialPropertyBlock`, `DrawMeshInstanced`, `DrawMesh` | §10.7 |
| Compute-шейдеры, `GraphicsBuffer`, indirect-рендер | Не нужны на 35 тыс. вершин, лишняя сложность |
| Коллайдеры у травы | Трава не участвует в физике |
| Текстуры и alpha-test | Трава — чистые треугольники, `Opaque` |
| LOD, `LODGroup`, затухание плотности по радиусу | Одна плотность по всему патчу: разная плотность ломает стабильность позиций на границе зон |
| Трава в меше чанка террейна | См. §2 |
| `HeightField.SampleSlopeDegrees` на каждого кандидата | Дорого, см. §3.5 |
| Правки `VegetationSpawner`, `VegetationPlacementJob`, `ChunkManager` | Трава независима; единственное исключение — одно поле `GroundColor` в `BiomeParams` |
| `// TODO`, заглушки, `throw new NotImplementedException("M7b")` в коде травы | §5 PROJECT_CONTEXT: отложенное оформляется как `NotImplementedException`, но здесь откладывать нечего — M7b это отдельный milestone |

## 5. Проверка (обязательна, а не «потом»)

Работать через Unity MCP: `create_script` / `apply_text_edits` → `refresh_unity` → `read_console`.
Сборка и тесты — **только** через MCP (`run_tests`, `get_test_job`), не через `dotnet build`.

```
[ ] компилируется без ошибок, Unity Console без warning
[ ] сцена AutoMap: трава видна вокруг камеры, не мигает при полёте
[ ] трава НЕ появляется: в воде, в полосе 2 м над водой, на склонах > 30°,
    в биомах Mountains / Swamp / DarkFantasy
[ ] пролёт 200 м: на стыках патчей нет проплешин и нет двойной травы (проверить визуально)
[ ] герой стоит на месте 10 с — трава НЕ меняется (снап работает, джоба не крутится каждый кадр)
[ ] `BladeCount` в пределах 8 000 .. 10 500, `RebuildCount` растёт только при переходе границы 4 м
    (стоя на месте 10 с — `RebuildCount` НЕ меняется)
[ ] Profiler: `BuildPatch` < 3 мс в фоне, `ApplyPatch` < 1 мс в main thread
[ ] draw calls: +1 к прежнему числу, треугольников ~9 тыс.
[ ] нет `RecalculateNormals`, нет `UnityEngine.Random`, нет `Camera.main`, нет `Find*`
[ ] `GrassSpawner.IsInitialized` — свойство от поля, НЕ авто-свойство (§5 PROJECT_CONTEXT)
[ ] EditMode-тесты: чанк патча (3,-2) дважды строится побитово одинаково (позиции, цвета, Uv)
[ ] EditMode-тест: герой сместился на 4 м → травинки, попавшие в оба патча, дали одинаковые
    мировые позиции (проверка отсутствия швов)
[ ] `Dispose`/`ReleaseAll`: нативная память не растёт после 20 перестроек подряд
[ ] нативная память после 20 перестроек вернулась к базовой (Profiler → Memory → Native)
[ ] `PROJECT_CONTEXT.md` дополнен: §4.14 «Трава», §6 (структура файлов), §11 (классы), §10 (подводные камни M7a)
[ ] ни одного GameObject на травинку (в Hierarchy только один объект патча)
```

## 6. Формат ответа

1. Таблица «файл → строк → что сделано».
2. **Код джобы `GrassPlacementJob` целиком** — это ядро milestone.
3. Фактические замеры: `BladeCount`, `BuildPatch` мс (p50/max за 20 перестроек), `ApplyPatch` мс,
   треугольников, draw calls, нативная память до/после.
4. Скриншот сцены `AutoMap` с травой (через `manage_camera`/`execute_code`, если доступно) —
   либо честно сказать, что скриншот не снят.
5. Как проверял детерминизм (какой тест, что сравнивал).
6. Чек-лист с отметками.
7. Что не влезло и где потребовалось решение, которого не было в промте.
