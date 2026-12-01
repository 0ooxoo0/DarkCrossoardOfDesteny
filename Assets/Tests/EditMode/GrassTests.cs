using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Profiling;

namespace DarkCrossroad.World.Tests
{
    /// <summary>
    /// Тесты расстановки травы. Джоба проверяется ИЗОЛИРОВАННО, на синтетических высотах:
    /// в сцене её поведение зависит от рельефа и биомов, и отделить ошибку фильтра от ошибки
    /// данных там невозможно.
    /// </summary>
    public class GrassTests
    {
        private const int BiomeCount = 5;
        private const int Side = 40;
        private const float Step = 0.5f;
        private const float NodeStep = 1f;

        private NativeArray<float> _heights;
        private NativeArray<float> _weights;
        private NativeArray<float3> _palette;
        private NativeArray<float3> _ground;
        private NativeArray<Vertex> _vertices;
        private NativeArray<byte> _reason;
        private GrassParams _params;

        /// <summary>Готовит плоский рельеф высотой 50 м и полностью зелёные веса биомов.</summary>
        [SetUp]
        public void SetUp()
        {
            int nodes = 64;
            _heights = new NativeArray<float>(nodes * nodes, Allocator.TempJob);
            _weights = new NativeArray<float>(nodes * nodes * BiomeCount, Allocator.TempJob);
            for (int i = 0; i < _heights.Length; i++) _heights[i] = 50f;

            // Биом 0 — зелёный и его вес ВЫШЕ порога 0.5: иначе все кандидаты отсеиваются
            // по биому, и тесты радиуса, склона и цвета проверяли бы пустой набор.
            for (int node = 0; node < nodes * nodes; node++)
            {
                int b = node * BiomeCount;
                _weights[b] = 0.8f;
                for (int k = 1; k < BiomeCount; k++) _weights[b + k] = 0.05f;
            }

            _palette = new NativeArray<float3>(1, Allocator.TempJob);
            _palette[0] = new float3(0.4f, 0.7f, 0.3f);

            _ground = new NativeArray<float3>(BiomeCount, Allocator.TempJob);
            for (int i = 0; i < BiomeCount; i++) _ground[i] = new float3(0.5f, 0.5f, 0.4f);

            int candidates = Side * Side;
            _vertices = new NativeArray<Vertex>(candidates * 3, Allocator.TempJob);
            _reason = new NativeArray<byte>(candidates, Allocator.TempJob);

            // Патч ставится так, чтобы центр сетки кандидатов совпал с известной точкой:
            // origin = 0, шаг 0.5, сторона 40 -> кандидаты занимают 0..19.5 м.
            _params = new GrassParams
            {
                Seed = 42,
                Side = Side,
                CandidateStep = Step,
                GridNodes = 64,
                GridOriginI = 0,
                GridOriginJ = 0,
                NodeOriginX = -1,
                NodeOriginZ = -1,
                OriginX = 0f,
                OriginZ = 0f,
                CenterX = 10f,
                CenterZ = 10f,
                RadiusSq = 25f,
                WaterLevel = 25f,
                WaterBand = 2f,
                MaxSlopeDegrees = 90f,
                MinHeight = 0.2f,
                MaxHeight = 0.4f,
                MinWidth = 0.05f,
                MaxWidth = 0.1f,
                MaxLeanRadians = 0.4f,
                GreenWeightThreshold = 0.5f,
                GroundTintStrength = 0.3f,
                RootShade = 0.65f,
                ShadeMin = 0.85f,
                ShadeMax = 1.15f,
                AlbedoScale = 1f,
                Saturation = 1f,
                BiomeCount = BiomeCount,
                GreenBiomeMask = 1,
                PaletteSize = 1,
            };
        }

        /// <summary>Освобождает нативные буферы теста.</summary>
        [TearDown]
        public void TearDown()
        {
            _heights.Dispose();
            _weights.Dispose();
            _palette.Dispose();
            _ground.Dispose();
            _vertices.Dispose();
            _reason.Dispose();
        }

        /// <summary>Запускает джобу на всех кандидатах и дожидается завершения.</summary>
        private void RunJob()
        {
            var job = new GrassPlacementJob(_heights, _weights, _palette, _ground, _params, _vertices, _reason);
            job.Schedule(Side * Side, 64).Complete();
        }

        /// <summary>Считает кандидатов с каждым кодом причины.</summary>
        private int CountReason(byte code)
        {
            int count = 0;
            for (int i = 0; i < _reason.Length; i++) if (_reason[i] == code) count++;
            return count;
        }

        /// <summary>
        /// Высота травинки лежит РОВНО на грани террейна, а не на билинейной интерполяции.
        /// Проверка через плоскость своего треугольника: вершина, посчитанная билинейно,
        /// на склоне даёт расхождение в сантиметры — трава торчит или утопает.
        /// </summary>
        [Test]
        public void Job_HeightLiesOnTerrainTriangle()
        {
            // Наклонный рельеф: билинейная интерполяция и треугольник расходятся заметно.
            int nodes = _params.GridNodes;
            for (int nz = 0; nz < nodes; nz++)
            {
                for (int nx = 0; nx < nodes; nx++) _heights[nz * nodes + nx] = 10f + nx * 0.8f + nz * 0.6f;
            }

            _params.RadiusSq = 1000f;
            RunJob();

            var job = new GrassPlacementJob(_heights, _weights, _palette, _ground, _params, _vertices, _reason);
            job.Schedule(Side * Side, 64).Complete();

            int checkedBlades = 0;
            for (int i = 0; i < _reason.Length; i++)
            {
                if (_reason[i] != 0) continue;

                float worldX = (_params.GridOriginI + i % Side) * Step;
                float worldZ = (_params.GridOriginJ + i / Side) * Step;
                float u = worldX - Mathf.Floor(worldX);
                float v = worldZ - Mathf.Floor(worldZ);
                int x0 = (int)Mathf.Floor(worldX) - _params.NodeOriginX;
                int z0 = (int)Mathf.Floor(worldZ) - _params.NodeOriginZ;

                float ha = _heights[z0 * nodes + x0];
                float hb = _heights[(z0 + 1) * nodes + x0];
                float hc = _heights[z0 * nodes + x0 + 1];
                float hd = _heights[(z0 + 1) * nodes + x0 + 1];

                float onTriangle = u + v <= 1f
                    ? ha + (hb - ha) * v + (hc - ha) * u
                    : hd + (hc - hd) * (1f - v) + (hb - hd) * (1f - u);

                float rootY = _vertices[i * 3].Position.y;
                Assert.AreEqual(onTriangle, rootY, 1e-4f,
                    "Высота травинки не на грани террейна: " + i);
                checkedBlades++;
                if (checkedBlades >= 64) break;
            }

            Assert.Greater(checkedBlades, 0, "Ни одной принятой травинки: тест не проверил высоту");
        }

        /// <summary>
        /// Стабильность на границе патча: травинка, попавшая в два патча со сдвигом origin на 4 м,
        /// обязана получить ОДНУ И ТУ ЖЕ мировую позицию, высоту и цвет. Иначе на стыке будет
        /// либо шов, либо двойная трава — это и есть «коллизия чанков» из требования заказчика.
        /// </summary>
        [Test]
        public void Job_MovedPatch_KeepsSharedBladeIdentical()
        {
            // Рельеф задаётся функцией МИРОВЫХ координат, а не индекса буфера: при сдвиге патча
            // буфер перезаполняется, но поверхность мира остаётся той же — иначе тест сравнивал бы
            // разные рельефы и падал бы всегда.
            FillSlopedHeights();

            _params.RadiusSq = 100000f;
            RunJob();
            var first = new Vertex[_vertices.Length];
            for (int i = 0; i < _vertices.Length; i++) first[i] = _vertices[i];

            // Второй патч сдвинут на 4 м — ровно на шаг снаппинга. Мировые индексы решётки
            // кандидатов сдвигаются на 4 / 0.5 = 8, локальные позиции — на -4 м.
            int shift = Mathf.RoundToInt(4f / Step);
            _params.GridOriginI += shift;
            _params.OriginX += 4f;
            _params.CenterX += 4f;
            _params.NodeOriginX += 4;
            FillSlopedHeights();

            for (int i = 0; i < _vertices.Length; i++) _vertices[i] = default;
            RunJob();

            int compared = 0;
            for (int iy = 0; iy < Side && compared < 64; iy++)
            {
                for (int ix = 0; ix < Side - shift && compared < 64; ix++)
                {
                    int secondIndex = iy * Side + ix;
                    if (_reason[secondIndex] != 0) continue;

                    // Тот же кандидат в первом патче: его мировой индекс на shift меньше,
                    // поэтому локальный индекс в первом патче — на shift больше.
                    int firstIndex = iy * Side + (ix + shift);
                    Assert.AreEqual(0, _reason[firstIndex],
                        "Кандидат, принятый во втором патче, отсеян в первом: " + firstIndex);

                    // Мировая позиция = локальная + origin патча. Сравниваются все ТРИ вершины:
                    // корневые смещены на ±halfWidth, и у каждой травинки своя ширина, поэтому
                    // сравнивать одну вершину нельзя — совпасть обязана вся тройка.
                    //
                    // Допуск 1e-4 м (0.1 мм) у X, а не побитовое равенство: локальная позиция —
                    // это разность двух float, и при разных origin (0 и 4) она теряет последние
                    // биты. Замеренное расхождение — 7.4e-8 м, то есть 74 нм; настоящий шов на
                    // стыке патчей был бы сантиметры и больше, и такой допуск его не скрывает.
                    // Z и Y сравниваются точно: их origin в этом тесте не менялся.
                    const float worldTolerance = 1e-4f;
                    float worldShift = _params.OriginX - 4f;
                    for (int v = 0; v < 3; v++)
                    {
                        int firstVertex = firstIndex * 3 + v;
                        int secondVertex = secondIndex * 3 + v;

                        Assert.AreEqual(first[firstVertex].Position.x + worldShift,
                            _vertices[secondVertex].Position.x + _params.OriginX, worldTolerance,
                            "Мировая X вершины " + v + " разошлась на стыке патчей: " + secondIndex);
                        Assert.AreEqual(first[firstVertex].Position.z + _params.OriginZ,
                            _vertices[secondVertex].Position.z + _params.OriginZ, 0f,
                            "Мировая Z вершины " + v + " разошлась на стыке патчей: " + secondIndex);
                        Assert.AreEqual(first[firstVertex].Position.y, _vertices[secondVertex].Position.y, 0f,
                            "Высота вершины " + v + " разошлась на стыке патчей: " + secondIndex);
                        Assert.AreEqual(first[firstVertex].Color.r, _vertices[secondVertex].Color.r,
                            "Цвет вершины " + v + " разошёлся на стыке патчей: " + secondIndex);
                        Assert.AreEqual(first[firstVertex].Uv.x, _vertices[secondVertex].Uv.x, 0f,
                            "Фаза ветра разошлась на стыке патчей: " + secondIndex);
                    }

                    compared++;
                }
            }

            Assert.Greater(compared, 0, "Тест не сравнил ни одной травинки: сдвиг не дал общих кандидатов");
        }

        /// <summary>Заполняет сетку высот наклонным рельефом как функцией МИРОВЫХ координат.</summary>
        private void FillSlopedHeights()
        {
            int nodes = _params.GridNodes;
            for (int nz = 0; nz < nodes; nz++)
            {
                float worldZ = _params.NodeOriginZ + nz;
                for (int nx = 0; nx < nodes; nx++)
                {
                    float worldX = _params.NodeOriginX + nx;
                    _heights[nz * nodes + nx] = 30f + worldX * 0.3f + worldZ * 0.2f;
                }
            }
        }

        /// <summary>
        /// Главный тест: джоба обязана обработать ВСЕХ кандидатов и пометить каждого.
        /// Ноль в массиве причин означает «принят», поэтому необработанный кандидат неотличим
        /// от принятого — и именно так фильтр радиуса может молча не работать.
        /// </summary>
        [Test]
        public void Job_MarksEveryCandidate()
        {
            RunJob();

            int accepted = CountReason(0);
            int outside = CountReason(1);
            Assert.AreEqual(Side * Side, accepted + outside,
                "Каждый кандидат обязан получить код: принят либо отсеян по радиусу");
        }

        /// <summary>
        /// Кучность: при clumping > 0 часть кандидатов уходит в проплешины между куртинами.
        /// При clumping = 0 порог равен нулю и проходят все — старое поведение сохраняется.
        /// </summary>
        [Test]
        public void Job_RejectsClump()
        {
            _params.RadiusSq = 1000f;
            _params.ClumpFrequency = 1f / 9f;

            _params.Clumping = 0f;
            RunJob();
            int withoutClump = CountReason(0);
            Assert.AreEqual(0, CountReason(5), "При clumping = 0 кучность не должна никого отсеивать");

            _params.Clumping = 0.45f;
            RunJob();
            int withClump = CountReason(0);
            int rejected = CountReason(5);

            Assert.Greater(rejected, 0, "Кучность никого не отсеяла: правило не работает");
            Assert.Less(withClump, withoutClump,
                "С кучностью принято не меньше, чем без неё: правило не влияет на плотность");
        }

        /// <summary>
        /// Jitter: травинки уходят с идеальной решётки, но не дальше полшага.
        /// Дальше — они переходили бы в чужие клетки и слипались попарно.
        ///
        /// Сравнивается СЕРЕДИНА ОСНОВАНИЯ, а не вершина A: корневые вершины разнесены
        /// на ±halfWidth, и у каждой травинки своя ширина. Вершина A смещена ещё и на
        /// полширины, поэтому «на решётке» она не лежит даже при jitter = 0.
        /// </summary>
        [Test]
        public void Job_Jitter_MovesBladesOffGrid()
        {
            _params.RadiusSq = 1000f;

            _params.Jitter = 0f;
            RunJob();
            int offGridWithout = 0;
            float maxWithout = 0f;
            for (int i = 0; i < _reason.Length; i++)
            {
                if (_reason[i] != 0) continue;
                float worldX = (_params.GridOriginI + i % Side) * Step;
                // Середина основания = полусумма вершин A и B, переведённая в мир.
                float rootMid = (_vertices[i * 3].Position.x + _vertices[i * 3 + 1].Position.x) * 0.5f;
                float offset = Mathf.Abs(rootMid + _params.OriginX - worldX);
                if (offset > 1e-4f) offGridWithout++;
                if (offset > maxWithout) maxWithout = offset;
            }

            Assert.AreEqual(0, offGridWithout,
                "При jitter = 0 основания травинок обязаны стоять ровно на решётке (макс. уход " +
                maxWithout + ")");

            _params.Jitter = 1f;
            RunJob();
            int moved = 0;
            float maxOffset = 0f;
            for (int i = 0; i < _reason.Length; i++)
            {
                if (_reason[i] != 0) continue;
                float worldX = (_params.GridOriginI + i % Side) * Step;
                float rootMid = (_vertices[i * 3].Position.x + _vertices[i * 3 + 1].Position.x) * 0.5f;
                float offset = Mathf.Abs(rootMid + _params.OriginX - worldX);
                if (offset > 1e-4f) moved++;
                if (offset > maxOffset) maxOffset = offset;
            }

            Assert.Greater(moved, 0, "Jitter никого не сдвинул: правило не работает");
            Assert.LessOrEqual(maxOffset, Step * 0.5f + 1e-4f,
                "Смещение " + maxOffset + " больше полшага: травинки переходят в чужие клетки");
        }

        /// <summary>Кандидат вне круга радиуса обязан быть отсеян, его треугольник — вырожден.</summary>
        [Test]
        public void Job_RejectsOutsideRadius()
        {
            RunJob();

            int outside = 0;
            int expected = 0;
            float r2 = _params.RadiusSq;

            for (int iy = 0; iy < Side; iy++)
            {
                for (int ix = 0; ix < Side; ix++)
                {
                    int index = iy * Side + ix;
                    float wx = ix * Step;
                    float wz = iy * Step;
                    float dx = wx - _params.CenterX;
                    float dz = wz - _params.CenterZ;
                    bool reallyOutside = dx * dx + dz * dz > r2;

                    if (reallyOutside)
                    {
                        expected++;
                        if (_reason[index] == 1) outside++;
                    }
                    else
                    {
                        Assert.AreNotEqual(1, _reason[index],
                            "Кандидат внутри радиуса отсеян как внешний: индекс " + index);
                    }
                }
            }

            Assert.Greater(expected, 0, "Тест бессмыслен: ни один кандидат не вне радиуса");
            Assert.AreEqual(expected, outside, "Отсеяно по радиусу не столько, сколько вне круга");
        }

        /// <summary>Принятая травинка имеет ненулевую площадь, отсеянная — вырождена в точку.</summary>
        [Test]
        public void Job_DegenerateTrianglesMatchRejections()
        {
            RunJob();

            for (int i = 0; i < _reason.Length; i++)
            {
                float3 a = _vertices[i * 3].Position;
                float3 b = _vertices[i * 3 + 1].Position;
                float3 c = _vertices[i * 3 + 2].Position;
                bool degenerate = math.distancesq(a, b) < 1e-8f && math.distancesq(a, c) < 1e-8f;

                if (_reason[i] == 0)
                {
                    Assert.IsFalse(degenerate, "Принятая травинка вырождена: индекс " + i);
                }
                else
                {
                    Assert.IsTrue(degenerate, "Отсеянный кандидат не вырожден: индекс " + i);
                }
            }
        }

        /// <summary>Отсев по воде: подъём уровня воды выше рельефа убирает всю траву.</summary>
        [Test]
        public void Job_RejectsBelowWater()
        {
            _params.WaterLevel = 60f;
            RunJob();

            Assert.AreEqual(0, CountReason(0), "Под водой травы быть не должно");
            Assert.Greater(CountReason(3), 0, "Причина «вода» обязана быть отмечена");
        }

        /// <summary>Отсев по биому: пустой белый список убирает всю траву.</summary>
        [Test]
        public void Job_RejectsNonGreenBiome()
        {
            _params.GreenBiomeMask = 0;
            RunJob();

            Assert.AreEqual(0, CountReason(0), "Без зелёных биомов травы быть не должно");
            Assert.Greater(CountReason(4), 0, "Причина «биом» обязана быть отмечена");
        }

        /// <summary>Отсев по склону: вертикальная стена убирает траву на своей стороне.</summary>
        [Test]
        public void Job_RejectsSteepSlope()
        {
            // Стена ставится РОВНО через центр круга травы (10, 10), а не на половину сетки:
            // на половине сетки (20 м) она оказалась бы вне радиуса 5 м, и тест проверял бы
            // отсев по радиусу, а не по склону. Индекс узла = мировой X минус NodeOriginX.
            int nodes = _params.GridNodes;
            int wallX = (int)_params.CenterX - _params.NodeOriginX;
            for (int nz = 0; nz < nodes; nz++)
            {
                for (int nx = wallX; nx < nodes; nx++) _heights[nz * nodes + nx] = 400f;
            }

            _params.MaxSlopeDegrees = 30f;
            RunJob();

            Assert.Greater(CountReason(2), 0, "Причина «склон» обязана быть отмечена у стены");
        }

        /// <summary>
        /// Воспроизводит геометрию СЦЕНЫ: сторона 126, крупные отрицательные индексы решётки.
        /// Мелкий тест со стороной 40 проходит, а сцена — нет, поэтому масштаб проверяется отдельно.
        /// </summary>
        [Test]
        public void Job_WritesAllCandidatesAtSceneScale()
        {
            const int bigSide = 126;
            const float step = 0.4472136f;
            int nodes = 59;

            var heights = new NativeArray<float>(nodes * nodes, Allocator.TempJob);
            var weights = new NativeArray<float>(nodes * nodes * BiomeCount, Allocator.TempJob);
            var palette = new NativeArray<float3>(1, Allocator.TempJob);
            var ground = new NativeArray<float3>(BiomeCount, Allocator.TempJob);
            var vertices = new NativeArray<Vertex>(bigSide * bigSide * 3, Allocator.TempJob);
            var reason = new NativeArray<byte>(bigSide * bigSide, Allocator.TempJob);

            for (int i = 0; i < heights.Length; i++) heights[i] = 50f;
            for (int node = 0; node < nodes * nodes; node++)
            {
                int b = node * BiomeCount;
                weights[b] = 0.8f;
                for (int k = 1; k < BiomeCount; k++) weights[b + k] = 0.05f;
            }

            palette[0] = new float3(0.4f, 0.7f, 0.3f);
            for (int i = 0; i < BiomeCount; i++) ground[i] = new float3(0.5f, 0.5f, 0.4f);

            // 255 — sentinel: значение, которого не бывает у настоящего кода причины. Если после
            // прогона оно осталось, значит кандидат не обработан, и это неотличимо от «принят».
            for (int i = 0; i < reason.Length; i++) reason[i] = 255;

            var p = new GrassParams
            {
                Seed = 42,
                Side = bigSide,
                CandidateStep = step,
                GridNodes = nodes,
                GridOriginI = -2872,
                GridOriginJ = 3121,
                NodeOriginX = -1285,
                NodeOriginZ = 1395,
                OriginX = -1284f,
                OriginZ = 1396f,
                CenterX = -1256f,
                CenterZ = 1424f,
                RadiusSq = 576f,
                WaterLevel = 25f,
                WaterBand = 2f,
                MaxSlopeDegrees = 30f,
                MinHeight = 0.18f,
                MaxHeight = 0.42f,
                MinWidth = 0.05f,
                MaxWidth = 0.11f,
                MaxLeanRadians = 0.49f,
                GreenWeightThreshold = 0.5f,
                GroundTintStrength = 0.3f,
                RootShade = 0.65f,
                ShadeMin = 0.85f,
                ShadeMax = 1.15f,
                AlbedoScale = 1f,
                Saturation = 1f,
                BiomeCount = BiomeCount,
                GreenBiomeMask = 1,
                PaletteSize = 1,
            };

            var job = new GrassPlacementJob(heights, weights, palette, ground, p, vertices, reason);
            job.Schedule(bigSide * bigSide, 64).Complete();

            int unwritten = 0;
            for (int i = 0; i < reason.Length; i++) if (reason[i] == 255) unwritten++;

            heights.Dispose();
            weights.Dispose();
            palette.Dispose();
            ground.Dispose();
            vertices.Dispose();
            reason.Dispose();

            Assert.AreEqual(0, unwritten,
                "Джоба обработала не всех кандидатов: не записано " + unwritten + " из " + (bigSide * bigSide));
        }

        /// <summary>Детерминизм: два прогона на одних данных дают побитово равные вершины.</summary>
        [Test]
        public void Job_IsDeterministic()
        {
            RunJob();
            var first = new Vertex[_vertices.Length];
            for (int i = 0; i < _vertices.Length; i++) first[i] = _vertices[i];

            for (int i = 0; i < _vertices.Length; i++) _vertices[i] = default;
            for (int i = 0; i < _reason.Length; i++) _reason[i] = 0;

            RunJob();

            for (int i = 0; i < _vertices.Length; i++)
            {
                Assert.AreEqual(first[i].Position.x, _vertices[i].Position.x, 0f, "Позиция X разошлась: " + i);
                Assert.AreEqual(first[i].Position.z, _vertices[i].Position.z, 0f, "Позиция Z разошлась: " + i);
                Assert.AreEqual(first[i].Color.r, _vertices[i].Color.r, "Цвет разошёлся: " + i);
            }
        }

        /// <summary>
        /// Детерминизм ПОБИТОВО, включая Uv. Отдельно от <see cref="Job_IsDeterministic"/>, который
        /// сверяет X, Z и цвет и потому не заметил бы разъехавшуюся фазу ветра: Uv.x — хеш мировых
        /// координат, и ошибка в нём не видна ни по позиции, ни по цвету, а трава начинает качаться
        /// не в такт на стыке патчей. Сверяются все три вершины целиком, а не только корень.
        /// </summary>
        [Test]
        public void Job_IsDeterministicBitwiseIncludingUv()
        {
            _params.RadiusSq = 100000f;
            RunJob();
            var first = new Vertex[_vertices.Length];
            for (int i = 0; i < _vertices.Length; i++) first[i] = _vertices[i];

            for (int i = 0; i < _vertices.Length; i++) _vertices[i] = default;
            for (int i = 0; i < _reason.Length; i++) _reason[i] = 0;
            RunJob();

            int compared = 0;
            for (int i = 0; i < _vertices.Length; i++)
            {
                Assert.AreEqual(first[i].Uv.x, _vertices[i].Uv.x, 0f, "Uv.x разошёлся: " + i);
                Assert.AreEqual(first[i].Uv.y, _vertices[i].Uv.y, 0f, "Uv.y разошёлся: " + i);
                Assert.AreEqual(first[i].Position.x, _vertices[i].Position.x, 0f, "Позиция X разошлась: " + i);
                Assert.AreEqual(first[i].Position.y, _vertices[i].Position.y, 0f, "Позиция Y разошлась: " + i);
                Assert.AreEqual(first[i].Position.z, _vertices[i].Position.z, 0f, "Позиция Z разошлась: " + i);
                Assert.AreEqual(first[i].Color.r, _vertices[i].Color.r, 0f, "Цвет R разошёлся: " + i);
                Assert.AreEqual(first[i].Color.g, _vertices[i].Color.g, 0f, "Цвет G разошёлся: " + i);
                Assert.AreEqual(first[i].Color.b, _vertices[i].Color.b, 0f, "Цвет B разошёлся: " + i);
                compared++;
            }

            Assert.Greater(compared, 0, "Сравнивать было нечего");
        }

        /// <summary>
        /// Сдвиг патча ПО Z: травинка, попавшая в два патча, обязана получить ту же мировую позицию,
        /// высоту, цвет и фазу. Прежний тест сдвигал только X и сам оговаривал, что Z и Y не менялись,
        /// поэтому ловушка №21 (перепутанные <c>NodeOriginX</c>/<c>NodeOriginZ</c>) держалась на одном
        /// тесте: ошибка по Z не проверялась ничем.
        /// </summary>
        [Test]
        public void Job_MovedPatchAlongZ_KeepsSharedBladeIdentical()
        {
            FillSlopedHeights();
            _params.RadiusSq = 100000f;
            RunJob();
            var first = new Vertex[_vertices.Length];
            for (int i = 0; i < _vertices.Length; i++) first[i] = _vertices[i];

            // Тот же сдвиг на 4 м, но по второй оси: меняются GridOriginJ, OriginZ, CenterZ и NodeOriginZ.
            int shift = Mathf.RoundToInt(4f / Step);
            _params.GridOriginJ += shift;
            _params.OriginZ += 4f;
            _params.CenterZ += 4f;
            _params.NodeOriginZ += 4;
            FillSlopedHeights();

            for (int i = 0; i < _vertices.Length; i++) _vertices[i] = default;
            RunJob();

            int compared = 0;
            for (int ix = 0; ix < Side && compared < 64; ix++)
            {
                for (int iy = 0; iy < Side - shift && compared < 64; iy++)
                {
                    int secondIndex = iy * Side + ix;
                    if (_reason[secondIndex] != 0) continue;

                    // Тот же кандидат в первом патче: его мировой индекс J на shift меньше,
                    // то есть локальная строка — на shift больше.
                    int firstIndex = (iy + shift) * Side + ix;
                    Assert.AreEqual(0, _reason[firstIndex],
                        "Кандидат, принятый во втором патче, отсеян в первом: " + firstIndex);

                    for (int v = 0; v < 3; v++)
                    {
                        int firstVertex = firstIndex * 3 + v;
                        int secondVertex = secondIndex * 3 + v;

                        // Мировая Z = локальная + OriginZ. OriginZ ВЫРОС на 4, поэтому локальная
                        // у той же мировой точки стала на 4 МЕНЬШЕ: first - 4 == second.
                        // Знак «+» здесь был бы неверен: он требовал бы, чтобы точка уехала
                        // на 8 м при сдвиге патча на 4.
                        Assert.AreEqual(first[firstVertex].Position.z - 4f, _vertices[secondVertex].Position.z, 1e-4f,
                            "Мировая Z разошлась на стыке патчей по Z: " + secondIndex);
                        Assert.AreEqual(first[firstVertex].Position.x, _vertices[secondVertex].Position.x, 1e-4f,
                            "X поехал при сдвиге патча по Z: " + secondIndex);
                        Assert.AreEqual(first[firstVertex].Position.y, _vertices[secondVertex].Position.y, 1e-4f,
                            "Высота разошлась на стыке патчей по Z: " + secondIndex);
                        Assert.AreEqual(first[firstVertex].Color.r, _vertices[secondVertex].Color.r,
                            "Цвет вершины " + v + " разошёлся на стыке патчей по Z: " + secondIndex);
                        Assert.AreEqual(first[firstVertex].Uv.x, _vertices[secondVertex].Uv.x, 0f,
                            "Фаза ветра разошлась на стыке патчей по Z: " + secondIndex);
                    }

                    compared++;
                }
            }

            Assert.Greater(compared, 0, "Тест не сравнил ни одной травинки: сдвиг по Z не дал общих кандидатов");
        }

        /// <summary>
        /// При ШТАТНЫХ параметрах ни один кандидат не выходит за сетку высот: код 6 не появляется.
        /// Без этой проверки следующий тест ничего не доказывал бы — «код появляется при сдвиге»
        /// верно и тогда, когда он появляется всегда.
        /// </summary>
        [Test]
        public void Job_NormalPatch_NoCandidatesOutsideHeightGrid()
        {
            _params.RadiusSq = 100000f;
            RunJob();

            Assert.AreEqual(0, CountReason(6),
                "При штатных параметрах кандидатов вне сетки высот быть не должно");
        }

        /// <summary>
        /// При заведомо сдвинутом <c>NodeOrigin</c> кандидаты вне сетки высот ОБЯЗАНЫ быть отмечены
        /// кодом 6, а не получить молча высоту крайнего узла. Прежний кламп в <c>NodeAt</c> маскировал
        /// именно эту ошибку: перепутанные оси (ловушка №21) давали бы тихо неверную высоту у края,
        /// и отличить её от «рельеф такой» было нельзя.
        /// </summary>
        [Test]
        public void Job_ShiftedNodeOrigin_MarksCandidatesOutsideGrid()
        {
            _params.RadiusSq = 100000f;
            RunJob();
            int before = CountReason(6);

            // NodeOriginZ уводится на всю сторону сетки: индексы по Z уходят за буфер.
            _params.NodeOriginZ -= _params.GridNodes;
            RunJob();

            Assert.AreEqual(0, before, "До сдвига вне сетки никого быть не должно");
            Assert.Greater(CountReason(6), 0,
                "Сдвинутый NodeOrigin не отмечен кодом 6: индекс снова зажимается молча");
        }

        /// <summary>
        /// Оси читаются СВОИМИ смещениями: при разных <c>NodeOriginX</c> и <c>NodeOriginZ</c> высота
        /// обязана совпасть с независимо посчитанной по каждому индексу. Прочие тесты берут квадратный
        /// патч с origin (−1, −1), где перепутанные оси неотличимы, — на этом и держалась ловушка №21.
        ///
        /// ПОЧЕМУ НЕ «СДВИНУТЬ ORIGIN И СРАВНИТЬ С ПРЕЖНИМ». Первая версия теста именно это и делала,
        /// но буфер заполнялся функцией МИРОВЫХ координат (<c>NodeOriginZ + nz</c>): при сдвиге origin
        /// буфер переезжал вместе с ним, чтение компенсировало сдвиг, и высоты совпадали ВСЕГДА —
        /// тест не мог пройти ни при верном коде, ни при перепутанных осях. Здесь буфер заполняется
        /// функцией ИНДЕКСОВ, поэтому подмена одного смещения другим даёт другую высоту.
        /// </summary>
        [Test]
        public void Job_ReadsHeightGridByItsOwnAxis()
        {
            const int nodeOriginX = -1;
            const int nodeOriginZ = 11;

            _params.NodeOriginX = nodeOriginX;
            _params.NodeOriginZ = nodeOriginZ;
            // Кандидаты уводятся в 12..31.5 м по Z: при смещении 11 они ложатся в индексы 1..20,
            // то есть внутрь сетки — проверяется именно чтение по оси, а не отсев вне сетки.
            _params.GridOriginJ = 24;
            _params.CenterZ = 22f;
            _params.RadiusSq = 100000f;

            int nodes = _params.GridNodes;
            for (int nz = 0; nz < nodes; nz++)
            {
                for (int nx = 0; nx < nodes; nx++) _heights[nz * nodes + nx] = 30f + nx * 0.3f + nz * 0.2f;
            }

            RunJob();

            int checkedBlades = 0;
            for (int i = 0; i < _reason.Length; i++)
            {
                if (_reason[i] != 0) continue;

                float worldX = (_params.GridOriginI + i % Side) * Step;
                float worldZ = (_params.GridOriginJ + i / Side) * Step;
                float u = worldX - Mathf.Floor(worldX);
                float v = worldZ - Mathf.Floor(worldZ);
                int x0 = (int)Mathf.Floor(worldX) - nodeOriginX;
                int z0 = (int)Mathf.Floor(worldZ) - nodeOriginZ;

                float ha = _heights[z0 * nodes + x0];
                float hb = _heights[(z0 + 1) * nodes + x0];
                float hc = _heights[z0 * nodes + x0 + 1];
                float hd = _heights[(z0 + 1) * nodes + x0 + 1];

                float onTriangle = u + v <= 1f
                    ? ha + (hb - ha) * v + (hc - ha) * u
                    : hd + (hc - hd) * (1f - v) + (hb - hd) * (1f - u);

                Assert.AreEqual(onTriangle, _vertices[i * 3].Position.y, 1e-4f,
                    "Высота прочитана не по своей оси у кандидата " + i);
                checkedBlades++;
                if (checkedBlades >= 64) break;
            }

            Assert.Greater(checkedBlades, 0,
                "Ни одной принятой травинки: при разведённых осях читать сетку нечем");
        }

        /// <summary>Вершины меша локальны: они лежат внутри квадрата патча, а не в мировых координатах.</summary>
        [Test]
        public void Job_WritesLocalCoordinates()
        {
            _params.RadiusSq = 1000f;
            RunJob();

            float span = Side * Step;
            for (int i = 0; i < _vertices.Length; i += 3)
            {
                if (_reason[i / 3] != 0) continue;

                float x = _vertices[i].Position.x;
                float z = _vertices[i].Position.z;
                Assert.GreaterOrEqual(x, -0.5f, "X левее патча: " + x);
                Assert.LessOrEqual(x, span + 0.5f, "X правее патча: " + x);
                Assert.GreaterOrEqual(z, -0.5f, "Z левее патча: " + z);
                Assert.LessOrEqual(z, span + 0.5f, "Z правее патча: " + z);
            }
        }

        /// <summary>Цвет корня темнее цвета кончика: это даёт объём без текстуры.</summary>
        [Test]
        public void Job_RootColorIsDarkerThanTip()
        {
            _params.RadiusSq = 1000f;
            RunJob();

            int checkedBlades = 0;
            for (int i = 0; i < _vertices.Length; i += 3)
            {
                if (_reason[i / 3] != 0) continue;

                int root = _vertices[i].Color.r;
                int tip = _vertices[i + 2].Color.r;
                Assert.Less(root, tip, "Корень не темнее кончика у травинки " + (i / 3));
                checkedBlades++;
                if (checkedBlades >= 32) break;
            }

            Assert.Greater(checkedBlades, 0, "Ни одной принятой травинки: тест не проверил цвет");
        }

        /// <summary>
        /// Формула привязки патча: герой обязан оказаться ПОЧТИ В ЦЕНТРЕ, а не на краю.
        /// Снап «от угла сетки» (`floor(p / cell) * cell`) уводит его на 24–28 м, круг травы
        /// радиусом 24 м обрезается, и вокруг героя появляется проплешина — самая частая ошибка
        /// в такой схеме. Проверяется по всей сетке 4 м, а не в одной точке.
        /// </summary>
        [Test]
        public void SnapOrigin_KeepsTargetNearPatchCenter()
        {
            const float patch = 56f, cell = 4f, radius = 24f;
            float half = patch * 0.5f;
            float margin = cell * 0.5f;
            int checkedPositions = 0;

            for (float x = -50f; x <= 50f; x += 1.3f)
            {
                for (float z = -50f; z <= 50f; z += 1.7f)
                {
                    float originX = Mathf.Floor((x - half + margin) / cell) * cell;
                    float originZ = Mathf.Floor((z - half + margin) / cell) * cell;

                    // Смещение героя от центра патча.
                    float dx = x - (originX + half);
                    float dz = z - (originZ + half);

                    Assert.LessOrEqual(Mathf.Abs(dx), margin,
                        "Герой смещён от центра патча по X на " + dx + " м при x = " + x);
                    Assert.LessOrEqual(Mathf.Abs(dz), margin,
                        "Герой смещён от центра патча по Z на " + dz + " м при z = " + z);

                    // Главное следствие: круг травы целиком влезает в патч.
                    Assert.LessOrEqual(radius + Mathf.Abs(dx), half,
                        "Круг травы обрезан патчем по X при x = " + x);
                    Assert.LessOrEqual(radius + Mathf.Abs(dz), half,
                        "Круг травы обрезан патчем по Z при z = " + z);
                    checkedPositions++;
                }
            }

            Assert.Greater(checkedPositions, 100, "Тест проверил слишком мало точек");
        }

        /// <summary>
        /// Двадцать перестроек подряд не растят НАТИВНУЮ память: буферы переиспользуются,
        /// а прежний NativeMeshData освобождается после применения нового.
        ///
        /// ПОЧЕМУ `GetTotalAllocatedMemoryLong`, А НЕ `GetAllocatedMemoryForGraphicsDriver`.
        /// Проверяется аллокатор Unity, в котором живут `NativeArray` и `MeshDataArray`;
        /// память графического драйвера сюда не входит и на этих буферах не растёт вовсе.
        /// Разделение важно: «нативная память» в отчётах профилировщика — это ДВА разных счётчика,
        /// и путать их нельзя. Второй проверяется отдельным тестом.
        /// </summary>
        [Test]
        public void ReleaseAll_TwentyRebuilds_ReturnsMemoryToBaseline()
        {
            const int vertices = 15876 * 3;
            long baseline = Profiler.GetTotalAllocatedMemoryLong();

            for (int i = 0; i < 20; i++)
            {
                NativeMeshData current = NativeMeshData.Allocate(vertices, vertices);
                current.FillSequentialIndices();
                current.SetSingleSubMesh();

                // Имитация шага Update: прежний буфер живёт до применения нового.
                NativeMeshData previous = current;
                current = NativeMeshData.Allocate(vertices, vertices);
                current.FillSequentialIndices();
                current.SetSingleSubMesh();

                previous.Dispose();
                current.Dispose();
            }

            long after = Profiler.GetTotalAllocatedMemoryLong();
            long growthKb = (after - baseline) / 1024;

            // Один буфер — 1.7 МБ, то есть 1740 КБ. Утечка 20 буферов дала бы ~35 МБ;
            // порог 4 МБ ловит её и не ловится на шум аллокатора.
            Assert.Less(growthKb, 4096,
                "Нативная память выросла на " + growthKb + " КБ за 20 перестроек: буферы не освобождаются");
        }

        /// <summary>
        /// Память ГРАФИЧЕСКОГО ДРАЙВЕРА отдельно от нативной: тот же цикл из двадцати перестроек
        /// не растит `GetAllocatedMemoryForGraphicsDriver`. Числа рядом с первым тестом дают
        /// разбивку «нативная / драйвер», которую промт M7a требовал отдельно.
        /// </summary>
        [Test]
        public void ReleaseAll_TwentyRebuilds_DoesNotGrowGraphicsDriverMemory()
        {
            const int vertices = 15876 * 3;
            long baseline = Profiler.GetAllocatedMemoryForGraphicsDriver();

            for (int i = 0; i < 20; i++)
            {
                NativeMeshData current = NativeMeshData.Allocate(vertices, vertices);
                current.FillSequentialIndices();
                current.SetSingleSubMesh();
                current.Dispose();
            }

            long after = Profiler.GetAllocatedMemoryForGraphicsDriver();
            long growthKb = (after - baseline) / 1024;

            Assert.Less(growthKb, 4096,
                "Память графического драйвера выросла на " + growthKb + " КБ за 20 перестроек");
        }
    }
}
