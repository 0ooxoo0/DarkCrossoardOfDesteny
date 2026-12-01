using System;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Трава вокруг героя: патч, снапнутый к мировой сетке, и его меш.
    ///
    /// ПОЧЕМУ ПАТЧ, А НЕ МЕШ ЧАНКА. Радиус травы (24 м) не совпадает с размером чанка (64 м):
    /// будь трава частью чанка, она появлялась бы и исчезала целиком при переходе границы — рывок
    /// на глазах. Патч же снапнут к сетке 4 м и ставится так, чтобы герой был почти в его центре,
    /// поэтому круг травы всегда покрыт целиком (PROJECT_CONTEXT §4.17).
    ///
    /// ПОЧЕМУ ВЫСОТА ИЗ HeightField, А НЕ ИЗ ChunkData. У чанка может не быть применён меш
    /// (телепорт, дальний чанк) — трава всё равно встанет на верную высоту, и не будет дыры
    /// по границе загруженных чанков.
    /// </summary>
    public class GrassSpawner : MonoBehaviour
    {
        private static readonly ProfilerMarker BuildMarker = new ProfilerMarker("GrassSpawner.BuildPatch");
        private static readonly ProfilerMarker ApplyMarker = new ProfilerMarker("GrassSpawner.ApplyPatch");

        // Идентификаторы глобальных параметров ветра: строковый поиск по имени раз в секунду
        // — это ещё терпимо, но PropertyToID убирает и его.
        private static readonly int WindDirectionId = Shader.PropertyToID("_WindDirection");
        private static readonly int WindSpeedId = Shader.PropertyToID("_WindSpeed");
        private static readonly int WindFrequencyId = Shader.PropertyToID("_WindFrequency");
        private static readonly int GrassHeightScaleId = Shader.PropertyToID("_GrassHeightScale");
        private static readonly int WindNoiseSpeedId = Shader.PropertyToID("_WindNoiseSpeed");
        private static readonly int WindNoiseFrequency2Id = Shader.PropertyToID("_WindNoiseFrequency2");
        private static readonly int WindNoiseWeight2Id = Shader.PropertyToID("_WindNoiseWeight2");
        private static readonly int WindNoiseScaleId = Shader.PropertyToID("_WindNoiseScale");
        private static readonly int WindNoiseMapId = Shader.PropertyToID("_WindNoiseMap");

        /// <summary>Период обновления ветра: раз в секунду, а не каждый кадр.</summary>
        private const float WindUpdateIntervalSeconds = 1f;

        /// <summary>Число кандидатов, обрабатываемых одной пачкой Burst-джобы.</summary>
        private const int BatchSize = 64;

        [Header("Ссылки")]
        [Tooltip("Точка входа мира: даёт высоты и биомы")]
        [SerializeField] private WorldBootstrap _bootstrap;
        [Tooltip("Цель, вокруг которой строится трава; пусто — берётся цель стриминга")]
        [SerializeField] private Transform _target;
        [Header("Отладка")]
        [Tooltip("Рисовать траву")]
        [SerializeField] private bool _draw = true;

        private WorldConfig _cfg;
        private GrassConfig _gcfg;
        private BiomeConfig[] _biomes;
        private HeightField _height;
        private Mesh _mesh;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private readonly GrassTrample _trample = new GrassTrample();
        private float _windTimer;

        // Буферы переиспользуются между перестройками: их длина зависит только от конфига,
        // поэтому переаллокации при движении не происходит.
        private NativeArray<float> _heights;
        private NativeArray<float> _weights;
        private NativeArray<float3> _palette;
        private NativeArray<float3> _groundColors;
        private NativeArray<byte> _reason;
        private NativeMeshData _buffers;
        private NativeMeshData _pendingDispose;

        private Vector2 _patchOrigin = new Vector2(float.NaN, float.NaN);
        private Vector2 _pendingOrigin;
        private bool _rebuilding;
        private bool _hasPending;
        private int _bladeCount;
        private int _rebuildCount;
        private int _rejectRadius;
        private int _rejectSlope;
        private int _rejectWater;
        private int _rejectBiome;
        private int _rejectClump;
        private double _lastBuildMs;
        private double _lastApplyMs;
        private string _lastError;

        /// <summary>Готовность выводится из наличия меша, а не из авто-свойства (PROJECT_CONTEXT §5).</summary>
        public bool IsInitialized => _mesh != null && _buffers != null;
        /// <summary>Число принятых травинок в последнем построенном патче.</summary>
        public int BladeCount => _bladeCount;
        /// <summary>Число кандидатов патча до отсева.</summary>
        public int CandidateCount => _gcfg != null ? _gcfg.CandidateCount : 0;
        /// <summary>Время последней перестройки патча в миллисекундах; фон плюс применение.</summary>
        public double LastBuildMs => _lastBuildMs;
        /// <summary>Время последнего применения меша в main thread, миллисекунды.</summary>
        public double LastApplyMs => _lastApplyMs;
        /// <summary>Мировой origin патча; NaN, пока патч не построен.</summary>
        public Vector2 PatchOrigin => _patchOrigin;
        /// <summary>Сколько раз патч перестраивался с момента старта.</summary>
        public int RebuildCount => _rebuildCount;
        /// <summary>Идёт ли перестройка прямо сейчас.</summary>
        public bool IsRebuilding => _rebuilding;
        /// <summary>Отсеяно кандидатов вне радиуса травы.</summary>
        public int RejectRadius => _rejectRadius;
        /// <summary>Отсеяно кандидатов по крутому склону.</summary>
        public int RejectSlope => _rejectSlope;
        /// <summary>Отсеяно кандидатов по воде и береговой полосе.</summary>
        public int RejectWater => _rejectWater;
        /// <summary>Отсеяно кандидатов по неподходящему биому.</summary>
        public int RejectBiome => _rejectBiome;
        /// <summary>Отсеяно кандидатов по кучности: попали в проплешину между куртинами.</summary>
        public int RejectClump => _rejectClump;
        /// <summary>Текст последней ошибки фоновой перестройки; null, если ошибок не было.</summary>
        public string LastError => _lastError;
        /// <summary>Число активных точек приминания; 0, когда игрок стоит и след растаял.</summary>
        public int TrampleActiveCount => _trample.ActiveCount;
        /// <summary>Приминание травы: читают тесты и HUD.</summary>
        public GrassTrample Trample => _trample;

        /// <summary>Настраивает траву и создаёт меш; повторный вызов ничего не делает.</summary>
        public void Initialize(WorldConfig cfg, GrassConfig gcfg, BiomeConfig[] biomes, HeightField height, Transform target)
        {
            if (IsInitialized) return;
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));
            _gcfg = gcfg != null ? gcfg : throw new ArgumentNullException(nameof(gcfg));
            if (biomes == null || biomes.Length == 0) throw new ArgumentException("Нужен хотя бы один биом", nameof(biomes));
            if (height == null) throw new ArgumentNullException(nameof(height));

            _biomes = biomes;
            _height = height;
            if (target != null) _target = target;

            // Приминание привязывается к той же цели, что и патч: игрок приминает траву под собой.
            _trample.Configure(_gcfg, _target);

            // Инвариант проверяется один раз при инициализации, а не каждый кадр: если патч не вмещает
            // круг травы, вокруг героя будет проплешина, и строить её бессмысленно.
            float need = _gcfg.RadiusMeters + _gcfg.CellSizeMeters * 0.5f;
            if (_gcfg.PatchSizeMeters * 0.5f < need)
            {
                Debug.LogError(
                    "[GrassSpawner] Патч " + _gcfg.PatchSizeMeters + " м не вмещает круг травы радиусом " +
                    _gcfg.RadiusMeters + " м: нужно минимум " + (need * 2f) + " м. Трава не строится.", this);
                return;
            }

            // Предел UInt16 здесь НЕ проверяется: NativeMeshData.Allocate сам берёт UInt32,
            // когда вершин больше 65 535, а следом за ним формат выставляет и меш (CreateMesh).
            // Блокировка по UInt16 осталась бы с прошлой версии и молча запрещала густую траву.
            int vertices = _gcfg.VertexCount;

            CreateMesh(vertices);
            AllocateBuffers();

            // Origin задаётся сразу: без него первый кадр деформировал бы траву по мировому нулю,
            // и патч дёрнулся бы на первом же тике.
            _trample.SetPatchOrigin(_meshFilter.transform.position);

            // NativeMeshData выделяется в main thread: из фона летит
            // "CreateNewMeshDatas can only be called from the main thread" (проверено на чанках).
            _buffers = NativeMeshData.Allocate(vertices, vertices);
            _buffers.FillSequentialIndices();
            _buffers.SetSingleSubMesh();
        }

        /// <summary>Создаёт объект патча с мешем и рендерером; меш живёт до уничтожения объекта.</summary>
        private void CreateMesh(int vertexCount)
        {
            var go = new GameObject("GrassPatch");
            go.transform.SetParent(transform, false);
            _meshFilter = go.AddComponent<MeshFilter>();
            _meshRenderer = go.AddComponent<MeshRenderer>();

            // Mesh создаётся ОДИН раз и переиспользуется: mesh.Clear() не вызывается,
            // иначе на время перестройки меш был бы пустым и трава мигала бы 2-4 кадра.
            _mesh = new Mesh { name = "GrassPatch" };
            _mesh.indexFormat = vertexCount <= NativeMeshData.MaxUInt16Indices
                ? UnityEngine.Rendering.IndexFormat.UInt16
                : UnityEngine.Rendering.IndexFormat.UInt32;
            _mesh.MarkDynamic();
            _meshFilter.sharedMesh = _mesh;

            // Трава не отбрасывает и не принимает тени: самозатенение девяти тысяч треугольников
            // дороже, чем польза, а ShadowCaster-прохода в шейдере нет вовсе.
            _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;
            _meshRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _meshRenderer.sharedMaterial = _gcfg.Material;
            _meshRenderer.enabled = _draw;
        }

        /// <summary>Выделяет буферы высот, весов, палитры и цветов земли; их длина зависит только от конфига.</summary>
        private void AllocateBuffers()
        {
            int nodes = _gcfg.GridNodes;
            int biomeCount = _biomes.Length;

            _heights = new NativeArray<float>(nodes * nodes, Allocator.Persistent);
            _weights = new NativeArray<float>(nodes * nodes * biomeCount, Allocator.Persistent);
            _reason = new NativeArray<byte>(_gcfg.CandidateCount, Allocator.Persistent);

            Color[] palette = _gcfg.Palette;
            _palette = new NativeArray<float3>(palette.Length, Allocator.Persistent);
            for (int i = 0; i < palette.Length; i++)
            {
                _palette[i] = new float3(palette[i].r, palette[i].g, palette[i].b);
            }

            _groundColors = new NativeArray<float3>(biomeCount, Allocator.Persistent);
            for (int i = 0; i < biomeCount; i++)
            {
                Color ground = _biomes[i] != null ? _biomes[i].VertexColorGround : Color.gray;
                _groundColors[i] = new float3(ground.r, ground.g, ground.b);
            }
        }

        /// <summary>Включает или выключает отрисовку травы.</summary>
        public void SetVisible(bool visible)
        {
            _draw = visible;
            if (_meshRenderer != null) _meshRenderer.enabled = visible;
        }

        /// <summary>Освобождает нативные буферы и меш; вызывается при уничтожении объекта.</summary>
        public void ReleaseAll()
        {
            _buffers?.Dispose();
            _buffers = null;
            _pendingDispose?.Dispose();
            _pendingDispose = null;

            if (_heights.IsCreated) _heights.Dispose();
            if (_weights.IsCreated) _weights.Dispose();
            if (_palette.IsCreated) _palette.Dispose();
            if (_groundColors.IsCreated) _groundColors.Dispose();
            if (_reason.IsCreated) _reason.Dispose();

            if (_mesh != null) DestroyImmediate(_mesh);
            _mesh = null;
            _bladeCount = 0;
        }

        /// <summary>Освобождает нативные буферы при уничтожении объекта.</summary>
        private void OnDestroy() => ReleaseAll();

        /// <summary>
        /// Гасит глобальные параметры травы при выключении объекта: иначе после выхода из play mode
        /// следующий запуск начал бы с примятой травой и ветром прошлого запуска.
        /// </summary>
        private void OnDisable()
        {
            _trample.ReleaseAll();
            ReleaseWind();
        }

        /// <summary>
        /// Обнуляет глобальные параметры ветра. Гасить их обязательно: они живут вне сцены и
        /// переживают перезагрузку, а <see cref="TickWind"/> не вызывается при `_draw == false`
        /// или пустой цели — иначе значения оставались бы от прошлого запуска (промт §5.4).
        /// Текстура шума не сбрасывается: при нулевой скорости ветра она не влияет ни на что.
        /// </summary>
        private static void ReleaseWind()
        {
            Shader.SetGlobalVector(WindDirectionId, Vector4.zero);
            Shader.SetGlobalFloat(WindSpeedId, 0f);
            Shader.SetGlobalFloat(WindFrequencyId, 0f);
            Shader.SetGlobalFloat(GrassHeightScaleId, 0f);
            Shader.SetGlobalFloat(WindNoiseSpeedId, 0f);
            Shader.SetGlobalFloat(WindNoiseFrequency2Id, 0f);
            Shader.SetGlobalFloat(WindNoiseWeight2Id, 0f);
            Shader.SetGlobalFloat(WindNoiseScaleId, 0f);
        }

        /// <summary>
        /// Ставит перестройку при смене origin. Две перестройки одновременно не идут: иначе они
        /// подрались бы за общий <see cref="Mesh"/>. Если перестройка уже идёт, новый origin
        /// запоминается и применяется сразу по её завершении.
        /// </summary>
        private void Update()
        {
            if (!IsInitialized)
            {
                if (_bootstrap == null) return;
                if (_bootstrap.HeightField == null || _bootstrap.GrassConfig == null) return;
                Initialize(_bootstrap.WorldConfig, _bootstrap.GrassConfig, _bootstrap.Biomes,
                           _bootstrap.HeightField, _bootstrap.Target);
                if (!IsInitialized) return;
            }

            // Ноль — не «нет ветра вообще»: при нулевой высоте деформации вершинный шейдер
            // смещает кончик на ноль, поэтому глобальная текстура шума на результат не влияет.
            // Сбрасывать её через SetGlobalTexture(id, null) не нужно и опасно: null-текстура
            // в шейдере читается как чёрная, а не как «нет карты».
            if (!_draw || _target == null)
            {
                // Ранний выход идёт ПОСЛЕ постановки: стоящая цель не ставит точки каждый кадр
                // (_hasLastPlaced), поэтому пропущенные тики догоняются одним вызовом. Иначе
                // при выключенной отрисовке точки не затухали бы, а при включении трава
                // оказалась бы мгновенно примятой в старых местах.
                _trample.Tick(Time.deltaTime);
                ReleaseWind();
                return;
            }

            TickWind(Time.deltaTime, Time.time);
            _trample.Tick(Time.deltaTime);

            Vector2 origin = SnapOrigin(_target.position);
            if (_rebuilding)
            {
                if (origin != _patchOrigin)
                {
                    _pendingOrigin = origin;
                    _hasPending = true;
                }

                return;
            }

            if (origin == _patchOrigin) return;
            _patchOrigin = origin;

            // Прежний буфер освобождается только ПОСЛЕ применения нового: иначе на время перестройки
            // пропал бы старый меш и трава мигнула бы.
            _pendingDispose = _buffers;
            _buffers = NativeMeshData.Allocate(_gcfg.VertexCount, _gcfg.VertexCount);
            _buffers.FillSequentialIndices();
            _buffers.SetSingleSubMesh();

            RebuildPatchAsync(origin);
        }

        /// <summary>
        /// Раз в секунду обновляет глобальные параметры ветра: направление медленно поворачивается,
        /// сила пульсирует. Не каждый кадр: параметры меняются плавно, а маршалинг лишний.
        /// </summary>
        private void TickWind(float deltaTime, float time)
        {
            _windTimer -= deltaTime;
            if (_windTimer > 0f) return;
            _windTimer = WindUpdateIntervalSeconds;

            Vector3 baseDirection = _gcfg.WindDirection;
            float turn = time * _gcfg.WindTurnSpeed;
            float cos = Mathf.Cos(turn);
            float sin = Mathf.Sin(turn);

            // Поворот базового направления вокруг Y: смена ветра — то, что читается глазом
            // как живой ветер. UnityEngine.Random запрещён (§4.4), поэтому только синус.
            Vector2 direction = new Vector2(
                baseDirection.x * cos - baseDirection.z * sin,
                baseDirection.x * sin + baseDirection.z * cos);
            if (direction.sqrMagnitude < 1e-6f) direction = new Vector2(1f, 0f);
            direction.Normalize();

            // Порывы теперь даёт шум в шейдере: глобальная пульсация силы только дублировала бы
            // её и складывалась с ней в двойную амплитуду. Здесь сила ровная.
            Shader.SetGlobalVector(WindDirectionId,
                                   new Vector4(direction.x, 0f, direction.y, Mathf.Clamp01(_gcfg.WindStrength)));
            Shader.SetGlobalFloat(WindSpeedId, _gcfg.WindSpeed);
            Shader.SetGlobalFloat(WindFrequencyId, _gcfg.WindFrequency);
            Shader.SetGlobalFloat(GrassHeightScaleId, _gcfg.WindHeightScale);
            Shader.SetGlobalFloat(WindNoiseSpeedId, _gcfg.WindNoiseSpeed);
            Shader.SetGlobalFloat(WindNoiseFrequency2Id, _gcfg.WindNoiseFrequency2);
            Shader.SetGlobalFloat(WindNoiseWeight2Id, _gcfg.WindNoiseWeight2);
            Shader.SetGlobalFloat(WindNoiseScaleId, 1f / Mathf.Max(1f, _gcfg.WindNoiseScaleMeters));
            // Карта шума ветра: глобальная текстура, а не свойство материала — так её видит
            // и ForwardLit, и оба depth-прохода, деформирующие вершины тем же кодом (§10 п.33).
            if (_gcfg.WindNoise != null) Shader.SetGlobalTexture(WindNoiseMapId, _gcfg.WindNoise);
        }

        /// <summary>
        /// Считает origin патча так, чтобы герой оказался почти в центре.
        /// Формула принципиальна: при снапе «от угла сетки» герой встал бы на краю своего патча,
        /// и круг травы радиусом 24 м оказался бы обрезан — вокруг была бы проплешина.
        /// </summary>
        public Vector2 SnapOrigin(Vector3 position)
        {
            float patch = _gcfg.PatchSizeMeters;
            float cell = _gcfg.CellSizeMeters;
            float half = patch * 0.5f;
            float margin = cell * 0.5f;
            return new Vector2(
                Mathf.Floor((position.x - half + margin) / cell) * cell,
                Mathf.Floor((position.z - half + margin) / cell) * cell);
        }

        /// <summary>
        /// Заполняет высоты и веса в фоне, считает джобу и применяет меш в main thread.
        /// Только <see cref="Awaitable"/>: смешивать его с Task в проекте запрещено (§4.1).
        /// </summary>
        private async void RebuildPatchAsync(Vector2 origin)
        {
            _rebuilding = true;
            long startTicks = Stopwatch.GetTimestamp();

            NativeMeshData buffers = _buffers;
            bool applied = false;

            try
            {
                await Awaitable.BackgroundThreadAsync();

                using (BuildMarker.Auto())
                {
                    FillGrid(origin);

                    GrassParams parameters = BuildParams(origin);
                    var job = new GrassPlacementJob(_heights, _weights, _palette, _groundColors,
                                                    parameters, buffers.Vertices, _reason);
                    job.Schedule(parameters.Side * parameters.Side, BatchSize).Complete();
                }

                await Awaitable.MainThreadAsync();

                long applyStart = Stopwatch.GetTimestamp();

                // Счётчик снимается ДО ApplyTo: ApplyAndDisposeWritableMeshData потребляет аллокацию
                // и обнуляет Vertices, поэтому после применения прочитать вершины уже нельзя.
                int blades = CountBlades();

                using (ApplyMarker.Auto())
                {
                    buffers.ApplyTo(_mesh);

                    // Границы выставляются вручную: RecalculateBounds на 47 тыс. вершин — лишний
                    // проход по всей геометрии, а он в списке запрещённых API (§10.8).
                    //
                    // Запас по краям ОБЯЗАТЕЛЕН и равен шагу решётки: последний кандидат стоит
                    // на ~55.97 м при патче 56 м, а jitter уводит его ещё на полшага вперёд
                    // (замерено: +0.13 м при плотности 10). Без запаса вершины выходят за bounds,
                    // и трава мигает на краю экрана при повороте камеры.
                    float margin = _gcfg.CandidateStep;
                    float side = _gcfg.PatchSizeMeters + margin * 2f;
                    _mesh.bounds = new Bounds(
                        new Vector3(_gcfg.PatchSizeMeters * 0.5f, _cfg.HeightScale * 0.5f, _gcfg.PatchSizeMeters * 0.5f),
                        new Vector3(side, _cfg.HeightScale, side));

                    _meshFilter.transform.localPosition = new Vector3(origin.x, 0f, origin.y);
                    // Origin пишется сразу после переноса патча, а не в следующем кадре:
                    // иначе трава один кадр деформировалась бы по прошлому origin и дёрнулась.
                    _trample.SetPatchOrigin(_meshFilter.transform.position);
                    _lastApplyMs = (Stopwatch.GetTimestamp() - applyStart) * 1000d / Stopwatch.Frequency;
                }

                applied = true;
                _bladeCount = blades;
                _rebuildCount++;

                // Прежний буфер возвращается только теперь, когда новый уже в меше.
                _pendingDispose?.Dispose();
                _pendingDispose = null;
                _buffers = buffers;
                _lastBuildMs = (Stopwatch.GetTimestamp() - startTicks) * 1000d / Stopwatch.Frequency;
            }
            catch (Exception exception)
            {
                // Текст ошибки сохраняется в поле: без него отказ фоновой джобы виден только
                // как «трава не выросла», и причину приходится искать заново.
                _lastError = exception.ToString();
                Debug.LogException(exception);
            }
            finally
            {
                _rebuilding = false;

                if (!applied)
                {
                    // Перестройка не удалась: буфер возвращается, а origin сбрасывается,
                    // чтобы следующий кадр попробовал снова.
                    buffers.Dispose();
                    _patchOrigin = new Vector2(float.NaN, float.NaN);
                }

                // Пока шла перестройка, герой мог уйти: тогда сразу строим по свежему origin.
                if (_hasPending && _draw)
                {
                    _hasPending = false;
                    _patchOrigin = _pendingOrigin;
                    _pendingDispose = _buffers;
                    _buffers = NativeMeshData.Allocate(_gcfg.VertexCount, _gcfg.VertexCount);
                    _buffers.FillSequentialIndices();
                    _buffers.SetSingleSubMesh();
                    RebuildPatchAsync(_pendingOrigin);
                }
            }
        }

        /// <summary>
        /// Заполняет сетку высот и весов биомов. Обычный цикл, а не Burst: FastNoiseLite не Burst-совместим.
        /// Сетка на 1 м шире патча с каждой стороны: кандидат может стоять левее origin,
        /// и его квад опирается на узел за границей патча.
        /// </summary>
        private void FillGrid(Vector2 origin)
        {
            int nodes = _gcfg.GridNodes;
            int biomeCount = _biomes.Length;
            int nodeOriginX = Mathf.FloorToInt(origin.x) - 1;
            int nodeOriginZ = Mathf.FloorToInt(origin.y) - 1;
            float[] weights = RentWeights(biomeCount);

            for (int nz = 0; nz < nodes; nz++)
            {
                float worldZ = nodeOriginZ + nz;
                int rowBase = nz * nodes;

                for (int nx = 0; nx < nodes; nx++)
                {
                    float worldX = nodeOriginX + nx;
                    int cell = rowBase + nx;

                    // Один сэмпл даёт и высоту, и веса: второй проход шума был бы лишним.
                    _heights[cell] = _height.SampleHeightAndWeights(worldX, worldZ, weights);

                    int weightBase = cell * biomeCount;
                    for (int b = 0; b < biomeCount; b++) _weights[weightBase + b] = weights[b];
                }
            }
        }

        [ThreadStatic] private static float[] _weightScratch;

        /// <summary>Буфер весов для сэмпла: свой на поток, чтобы фон и main не делили массив.</summary>
        private static float[] RentWeights(int biomeCount)
        {
            if (_weightScratch == null || _weightScratch.Length != biomeCount) _weightScratch = new float[biomeCount];
            return _weightScratch;
        }

        /// <summary>Собирает параметры джобы: blittable-копия конфига плюс мировые координаты патча.</summary>
        private GrassParams BuildParams(Vector2 origin)
        {
            int side = _gcfg.CandidatesPerAxis;
            float step = _gcfg.CandidateStep;
            float half = _gcfg.PatchSizeMeters * 0.5f;

            int greenMask = 0;
            int[] greenIds = _gcfg.GreenBiomeIds;
            if (greenIds != null)
            {
                for (int i = 0; i < greenIds.Length; i++)
                {
                    int id = greenIds[i];
                    if (id >= 0 && id < 32) greenMask |= 1 << id;
                }
            }

            return new GrassParams
            {
                Seed = _cfg.Seed,
                Side = side,
                CandidateStep = step,
                GridNodes = _gcfg.GridNodes,
                GridOriginI = (int)Mathf.Floor(origin.x / step),
                GridOriginJ = (int)Mathf.Floor(origin.y / step),
                OriginX = origin.x,
                OriginZ = origin.y,
                NodeOriginX = Mathf.FloorToInt(origin.x) - 1,
                NodeOriginZ = Mathf.FloorToInt(origin.y) - 1,
                CenterX = origin.x + half,
                CenterZ = origin.y + half,
                RadiusSq = _gcfg.RadiusMeters * _gcfg.RadiusMeters,
                WaterLevel = _cfg.WaterLevel,
                WaterBand = _gcfg.WaterAvoidanceBand,
                MaxSlopeDegrees = _gcfg.MaxSlopeDegrees,
                MinHeight = _gcfg.MinHeight,
                MaxHeight = _gcfg.MaxHeight,
                MinWidth = _gcfg.MinWidth,
                MaxWidth = _gcfg.MaxWidth,
                MaxLeanRadians = _gcfg.MaxLeanDegrees * Mathf.Deg2Rad,
                GreenWeightThreshold = _gcfg.GreenWeightThreshold,
                GroundTintStrength = _gcfg.GroundTintStrength,
                RootShade = _gcfg.RootShade,
                ShadeMin = _gcfg.ShadeMin,
                ShadeMax = _gcfg.ShadeMax,
                AlbedoScale = _gcfg.AlbedoScale,
                Saturation = _gcfg.Saturation,
                BiomeCount = _biomes.Length,
                GreenBiomeMask = greenMask,
                PaletteSize = _palette.Length,
                Jitter = _gcfg.Jitter,
                Clumping = _gcfg.Clumping,
                ClumpFrequency = 1f / Mathf.Max(1f, _gcfg.ClumpSizeMeters),
            };
        }

        /// <summary>
        /// Считает принятые травинки по кодам причин: 0 — принят, остальное — отсев.
        /// Проверять геометрию меша нельзя: вырожденный треугольник отличим только по совпадению
        /// вершин, а это лишний проход по 47 тыс. вершин.
        /// </summary>
        private int CountBlades()
        {
            int blades = 0;
            NativeArray<byte> reason = _reason;
            _rejectRadius = 0;
            _rejectSlope = 0;
            _rejectWater = 0;
            _rejectBiome = 0;
            _rejectClump = 0;

            for (int i = 0; i < reason.Length; i++)
            {
                switch (reason[i])
                {
                    case 0: blades++; break;
                    case 1: _rejectRadius++; break;
                    case 2: _rejectSlope++; break;
                    case 3: _rejectWater++; break;
                    case 4: _rejectBiome++; break;
                    default: _rejectClump++; break;
                }
            }

            return blades;
        }
    }
}
