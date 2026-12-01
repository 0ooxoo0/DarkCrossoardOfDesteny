using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Unity.Collections.LowLevel.Unsafe;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Burst-расстановка травы по сетке кандидатов патча. Каждый кандидат пишет ТОЛЬКО свои три
    /// вершины по фиксированному индексу, поэтому результат не зависит от порядка выполнения потоков
    /// и расписания джобы.
    ///
    /// ПОЧЕМУ БЕЗ КОМПАКЦИИ. Отсеянный кандидат пишет все три вершины в одну точку (нулевая площадь),
    /// и GPU отбрасывает такой треугольник. Приём тот же, что в <see cref="VegetationPlacementJob"/>
    /// (там отсеянный пишет <c>PrefabIndex = -1</c>): ни атомарных счётчиков, ни гонок, а порядок
    /// вершин стабилен между перестройками патча.
    /// </summary>
    [BurstCompile(FloatMode = FloatMode.Deterministic)]
    public struct GrassPlacementJob : IJobParallelFor
    {
        /// <summary>Соль PRNG травы: отделяет её от прочих потребителей хеша координат.</summary>
        private const int GrassSalt = 17;

        /// <summary>Соль смещения по X: своя на ось, иначе смещение уходит только по диагонали.</summary>
        private const int JitterSaltX = 31;

        /// <summary>Соль смещения по Z.</summary>
        private const int JitterSaltZ = 37;

        /// <summary>Соль фазы ветра: отдельно от прочих случайных величин травинки.</summary>
        private const int PhaseSalt = 41;

        /// <summary>Соль шума кучности: своя карта, не связанная с прочими величинами.</summary>
        private const int ClumpSalt = 43;

        [ReadOnly] private NativeArray<float> _heights;
        [ReadOnly] private NativeArray<float> _biomeWeights;
        [ReadOnly] private NativeArray<float3> _palette;
        [ReadOnly] private NativeArray<float3> _groundColors;

        private GrassParams _params;

        // ОГРАНИЧЕНИЕ БЕЗОПАСНОСТИ СНЯТО ОСОЗНАННО. IJobParallelFor разрешает писать только
        // _vertices[index], а травинка занимает ТРИ вершины: index*3, index*3+1, index*3+2.
        // Без этого атрибута Unity обрывает джобу исключением
        // "ReadWriteBuffers are restricted to only read & write the element at the job index",
        // причём Burst сообщает об этом один раз и молча: буфер остаётся с мусором от прошлого
        // прогона, и это выглядит как «фильтр отсева не работает».
        // Гонок здесь нет: кандидат i пишет ровно свою тройку и не трогает чужие.
        [NativeDisableParallelForRestriction] private NativeArray<Vertex> _vertices;

        /// <summary>
        /// Код причины по одному на кандидата: 0 — принят, 1 — вне радиуса, 2 — склон, 3 — вода,
        /// 4 — не зелёный биом, 5 — кучность, 6 — вне сетки высот. Каждый пишет только свой индекс,
        /// поэтому ни гонок, ни зависимости от порядка выполнения: вызывающий просто суммирует коды.
        /// Обычный счётчик потребовал бы атомарных операций и сделал бы результат зависимым
        /// от расписания потоков.
        /// </summary>
        private NativeArray<byte> _reason;

        /// <summary>Собирает джобу расстановки для одного патча травы.</summary>
        public GrassPlacementJob(
            NativeArray<float> heights,
            NativeArray<float> biomeWeights,
            NativeArray<float3> palette,
            NativeArray<float3> groundColors,
            GrassParams parameters,
            NativeArray<Vertex> vertices,
            NativeArray<byte> reason)
        {
            _heights = heights;
            _biomeWeights = biomeWeights;
            _palette = palette;
            _groundColors = groundColors;
            _params = parameters;
            _vertices = vertices;
            _reason = reason;
        }

        /// <summary>Обрабатывает одного кандидата: три вершины одной травинки либо вырожденный треугольник.</summary>
        public void Execute(int index)
        {
            int side = _params.Side;
            int ix = index % side;
            int iy = index / side;

            // Мировая позиция считается от АБСОЛЮТНОГО индекса решётки: тогда травинка, попавшая
            // в два соседних патча, получает одну и ту же позицию — ни шва, ни двойного спавна.
            int gi = _params.GridOriginI + ix;
            int gj = _params.GridOriginJ + iy;
            float step = _params.CandidateStep;
            float cellX = gi * step;
            float cellZ = gj * step;

            var rng = new Rng(Rng.Hash(_params.Seed, gi, gj, GrassSalt));

            // СМЕЩЕНИЕ ВНУТРИ КЛЕТКИ. Без него травинки стоят идеальной сеткой, и на ровном
            // газоне глаз читает ряды — «грядки». Смещение берётся из ОТДЕЛЬНОГО хеша и строго
            // в пределах ±полшага: тогда травинка не может перейти в чужую клетку, и две
            // соседние не слипаются в одну точку.
            float jitterX = 0f, jitterZ = 0f;
            if (_params.Jitter > 0f)
            {
                // Свой хеш на каждую ось: общий дал бы смещение только по диагонали.
                float hx = Hash01(Rng.Hash(_params.Seed, gi, gj, JitterSaltX));
                float hz = Hash01(Rng.Hash(_params.Seed, gi, gj, JitterSaltZ));
                jitterX = (hx * 2f - 1f) * 0.5f * step * _params.Jitter;
                jitterZ = (hz * 2f - 1f) * 0.5f * step * _params.Jitter;
            }

            float worldX = cellX + jitterX;
            float worldZ = cellZ + jitterZ;
            float2 root = new float2(worldX, worldZ);

            // ПОЗИЦИЯ ВЕРШИН — ЛОКАЛЬНАЯ, а не мировая: меш лежит в объекте патча, который сам
            // стоит на мировом origin. Мировые координаты нужны только для отсева и сэмплов.
            float2 local = new float2(worldX - _params.OriginX, worldZ - _params.OriginZ);
            int vertex = index * 3;

            // Проверка сетки идёт ПЕРВОЙ и до всякого чтения высот: NodeAt больше не зажимает
            // индекс, поэтому любой сэмпл вне буфера — это чтение за границей массива, а не
            // «высота крайнего узла». Заодно сбой виден счётчиком кода 6, а не молчанием.
            // Травинка пишется вырожденной: три вершины в одной точке — нулевая площадь,
            // GPU такой треугольник отбрасывает, высота у него поэтому не считается.
            if (OutsideGrid(root))
            {
                _reason[index] = 6;
                WriteDegenerate(vertex, local, 0f);
                return;
            }

            float height = SampleSurface(root, out float3 groundNormal);
            byte reason = Classify(root, height);
            _reason[index] = reason;
            if (reason != 0)
            {
                // Вырожденный треугольник: все три вершины в корне. Площадь ноль, GPU его отбросит.
                WriteDegenerate(vertex, local, height);
                return;
            }

            int nodeX = NodeIndexX(worldX);            int nodeZ = NodeIndexZ(worldZ);
            float3 color = SampleColor(nodeX, nodeZ, ref rng);

            float width = rng.Range(_params.MinWidth, _params.MaxWidth);
            float bladeHeight = rng.Range(_params.MinHeight, _params.MaxHeight);
            float leanAngle = rng.Range(0f, _params.MaxLeanRadians);
            float leanDir = rng.Range(0f, 6.2831853f);
            float leanX = math.cos(leanDir) * leanAngle;
            float leanZ = math.sin(leanDir) * leanAngle;

            // Uv.x — фаза ветра. Хеш от мировых координат, а не rng: соседние травинки качаются
            // не в такт, но одна и та же травинка в соседних патчах получает ту же фазу.
            float phase = Hash01(Rng.Hash(_params.Seed, gi, gj, PhaseSalt));
            float halfWidth = width * 0.5f;

            // Корень затенён, кончик нет: так трава читается объёмной без единой текстуры.
            float3 rootColor = color * _params.RootShade;
            Color32 rootRgba = ToColor32(rootColor);
            Color32 tipRgba = ToColor32(color);

            Vertex a, b, c;
            a.Position = new float3(local.x - halfWidth, height, local.y);
            a.Normal = groundNormal;
            a.Color = rootRgba;
            a.Uv = new float2(phase, 0f);

            b.Position = new float3(local.x + halfWidth, height, local.y);
            b.Normal = groundNormal;
            b.Color = rootRgba;
            b.Uv = new float2(phase, 0f);

            c.Position = new float3(local.x + leanX, height + bladeHeight, local.y + leanZ);
            c.Normal = groundNormal;
            c.Color = tipRgba;
            c.Uv = new float2(phase, 1f);

            _vertices[vertex] = a;
            _vertices[vertex + 1] = b;
            _vertices[vertex + 2] = c;
        }

        /// <summary>Пишет три вершины в одну точку: нулевая площадь, треугольник отбрасывается GPU.</summary>
        private void WriteDegenerate(int vertex, float2 root, float height)
        {
            Vertex degenerate;
            degenerate.Position = new float3(root.x, height, root.y);
            degenerate.Normal = new float3(0f, 1f, 0f);
            degenerate.Color = default;
            degenerate.Uv = default;

            _vertices[vertex] = degenerate;
            _vertices[vertex + 1] = degenerate;
            _vertices[vertex + 2] = degenerate;
        }

        /// <summary>
        /// Отсев по пяти правилам в порядке «сначала дешёвое»: радиус, склон, вода, зелёный фон,
        /// кучность. Возвращает 0 для принятого кандидата и код причины для отсеянного: номер
        /// причины нужен отладке, потому что «трава не выросла» одинаково выглядит при всех правилах.
        /// </summary>
        private byte Classify(float2 root, float height)
        {
            float dx = root.x - _params.CenterX;
            float dz = root.y - _params.CenterZ;
            if (dx * dx + dz * dz > _params.RadiusSq) return 1;

            int nodeX = NodeIndexX(root.x);
            int nodeZ = NodeIndexZ(root.y);

            if (SlopeDegrees(nodeX, nodeZ) > _params.MaxSlopeDegrees) return 2;
            if (height < _params.WaterLevel + _params.WaterBand) return 3;
            if (GreenWeight(nodeX, nodeZ) < _params.GreenWeightThreshold) return 4;

            // КУЧНОСТЬ: трава растёт куртинами, а не равномерным ковром. Решётка кандидатов
            // остаётся ровной (её шаг задаёт плотность), но КАЖДЫЙ кандидат проходит или нет
            // по карте шума. Порог сравнивается со значением шума, а не с плотностью: при
            // clumping = 0 порог равен нулю и проходят все — поведение как до правки.
            if (_params.Clumping > 0f)
            {
                float density = ClumpDensity(root.x, root.y);
                // clumping = 1 отсеивает всё, что ниже 0.9: остаются редкие плотные пятна.
                float threshold = _params.Clumping * 0.9f;
                if (density < threshold) return 5;
            }

            return 0;
        }

        /// <summary>
        /// Индекс узла сетки высот по мировой X; буфер начинается на 1 м левее патча.
        ///
        /// ОСИ СЧИТАЮТСЯ РАЗНЫМИ ФУНКЦИЯМИ, И ЭТО ПРИНЦИПИАЛЬНО. Общий <c>NodeIndex(world)</c>
        /// с вычитанием <c>NodeOriginX</c> верен только там, где origin патча совпадает по X и Z.
        /// В тестах с квадратным патчем эти поля равны (−1), поэтому ошибка не видна; в сцене
        /// они разные, и для Z получался индекс вида <c>floor(z) + 1285</c> вместо <c>floor(z) − 1395</c>.
        /// Чтение уходило за буфер: <c>IndexOutOfRangeException</c> в фоновой джобе, которую Unity
        /// глушит молча — часть кандидатов просто не обрабатывалась (замерено: 1417 из 15876).
        /// </summary>
        private int NodeIndexX(float world) => (int)math.floor(world) - _params.NodeOriginX;

        /// <summary>
        /// Индекс узла сетки высот по мировой Z; смещение своё, не общее с X.
        /// </summary>
        private int NodeIndexZ(float world) => (int)math.floor(world) - _params.NodeOriginZ;

        /// <summary>
        /// Проверяет, что все узлы, которые прочитает обработка кандидата, лежат в буфере.
        /// Проверка НЕ заменяет собой разделение осей: она ловит лишь грубый сдвиг origin,
        /// при котором индекс уходит ЗА буфер. Случай «оси перепутаны, но обе величины
        /// укладываются в сетку» ею не ловится — его ловит джоба целиком: подмена NodeOriginZ
        /// меняет высоты всех кандидатов, и это видно по разнице вершин.
        /// </summary>
        private bool OutsideGrid(float2 root)
        {
            int nodes = _params.GridNodes;
            int x0 = NodeIndexX(root.x);
            int z0 = NodeIndexZ(root.y);

            // Читаются x0-1 и z0-1 (склон), x0+1 и z0+1 (квад), то есть нужен запас в один узел.
            return x0 < 1 || z0 < 1 || x0 + 1 >= nodes || z0 + 1 >= nodes;
        }

        /// <summary>
        /// Высота и нормаль ПОВЕРХНОСТИ террейна в точке — по тому же треугольнику квада 1×1 м,
        /// что и меш (MeshBuilder строит (a, b, c) и (b, d, c) с диагональю b–c).
        ///
        /// ПОЧЕМУ НЕ БИЛИНЕЙНО. Террейн — не гладкая поверхность, а два треугольника на квад.
        /// Билинейная интерполяция даёт расхождение до нескольких сантиметров на склоне: трава
        /// либо торчала бы над землёй, либо утопала в неё.
        ///
        /// ПОЧЕМУ НОРМАЛЬ ТРЕУГОЛЬНИКА, А НЕ ЦЕНТРАЛЬНЫХ РАЗНОСТЕЙ. Трава должна освещаться
        /// ровно так же, как грань земли под ней; центральные разности сглаживают нормаль,
        /// и на стыке двух граней квада травинки «отклеивались» бы по освещению от террейна.
        /// </summary>
        private float SampleSurface(float2 point, out float3 normal)
        {
            // Доля внутри квада; math.floor корректен и для отрицательных координат.
            float localU = point.x - math.floor(point.x);
            float localV = point.y - math.floor(point.y);
            int x0 = NodeIndexX(point.x);
            int z0 = NodeIndexZ(point.y);

            float ha = NodeAt(x0, z0);
            float hb = NodeAt(x0, z0 + 1);
            float hc = NodeAt(x0 + 1, z0);

            if (localU + localV <= 1f)
            {
                // Треугольник (a, b, c): a = (x, z), b = (x, z+1), c = (x+1, z).
                normal = math.normalizesafe(
                    math.cross(new float3(0f, hb - ha, 1f), new float3(1f, hc - ha, 0f)),
                    new float3(0f, 1f, 0f));
                return ha + (hb - ha) * localV + (hc - ha) * localU;
            }

            // Треугольник (b, d, c), d = (x+1, z+1). Порядок рёбер тот же, что в MeshBuilder
            // (cross(d - b, c - b)), иначе нормаль смотрела бы вниз и трава была бы чёрной.
            float hd = NodeAt(x0 + 1, z0 + 1);
            normal = math.normalizesafe(
                math.cross(new float3(1f, hd - hb, 0f), new float3(1f, hc - hb, -1f)),
                new float3(0f, 1f, 0f));
            return hd + (hc - hd) * (1f - localV) + (hb - hd) * (1f - localU);
        }

        /// <summary>
        /// Высота узла сетки. Индекс НЕ зажимается: кламп молча маскировал бы ровно ту ошибку,
        /// ради которой оси разделены на <see cref="NodeIndexX"/>/<see cref="NodeIndexZ"/> —
        /// перепутанные <c>NodeOriginX</c>/<c>NodeOriginZ</c> давали бы не падение, а тихо неверную
        /// высоту у края патча (ловушка №21). За краем возвращается NaN: арифметика с ним даёт NaN
        /// в позиции вершины, а такую вершину GPU отбрасывает — травинка пропадает, и это видно.
        /// Чтения за пределами массива при этом не происходит.
        ///
        /// Кандидаты, у которых за буфер уходит хотя бы один читаемый узел, отсеиваются раньше —
        /// в <see cref="OutsideGrid"/> с кодом причины 6. Сюда доходят только те, кому за краем
        /// остаётся ровно один узел (его берёт <see cref="SlopeDegrees"/>), и для них проверка
        /// ниже и нужна.
        /// </summary>
        private float NodeAt(int nodeX, int nodeZ)
        {
            int nodes = _params.GridNodes;

            if (nodeX < 0 || nodeZ < 0 || nodeX >= nodes || nodeZ >= nodes) return float.NaN;
            return _heights[nodeZ * nodes + nodeX];
        }

        /// <summary>
        /// Склон в градусах по разностям УЖЕ посчитанных высот соседних узлов.
        /// Дополнительные вызовы SampleSlopeDegrees недопустимы: это полный сэмпл шума на кандидата.
        /// </summary>
        private float SlopeDegrees(int nodeX, int nodeZ)
        {
            float dhdx = (NodeAt(nodeX + 1, nodeZ) - NodeAt(nodeX - 1, nodeZ)) * 0.5f;
            float dhdz = (NodeAt(nodeX, nodeZ + 1) - NodeAt(nodeX, nodeZ - 1)) * 0.5f;
            return math.degrees(math.atan(math.sqrt(dhdx * dhdx + dhdz * dhdz)));
        }

        /// <summary>Суммарный вес биомов из белого списка: «зелёный фон» под травинкой.</summary>
        private float GreenWeight(int nodeX, int nodeZ)
        {
            int biomeCount = _params.BiomeCount;
            if (biomeCount <= 0) return 0f;

            int nodes = _params.GridNodes;
            int baseIndex = (nodeZ * nodes + nodeX) * biomeCount;

            float green = 0f;
            for (int i = 0; i < biomeCount && i < 32; i++)
            {
                if ((_params.GreenBiomeMask & (1 << i)) == 0) continue;
                green += _biomeWeights[baseIndex + i];
            }

            return green;
        }

        /// <summary>
        /// Цвет травинки: палитра × оттенок земли под ней × разброс яркости.
        /// Оттенок берётся по весам биомов, поэтому трава на стыке биомов переходит плавно.
        /// </summary>
        private float3 SampleColor(int nodeX, int nodeZ, ref Rng rng)
        {
            int paletteSize = _params.PaletteSize;
            float3 paletteColor = paletteSize > 0
                ? _palette[rng.Range(0, paletteSize)]
                : new float3(0.4f, 0.65f, 0.25f);

            int biomeCount = _params.BiomeCount;
            float3 ground = float3.zero;
            float total = 0f;
            if (biomeCount > 0 && nodeX >= 0 && nodeZ >= 0 && nodeX < _params.GridNodes && nodeZ < _params.GridNodes)
            {
                int baseIndex = (nodeZ * _params.GridNodes + nodeX) * biomeCount;
                for (int i = 0; i < biomeCount; i++)
                {
                    float weight = _biomeWeights[baseIndex + i];
                    if (weight <= 0f) continue;
                    ground += _groundColors[i] * weight;
                    total += weight;
                }
            }

            if (total > 1e-5f) ground /= total;
            else ground = paletteColor;

            float3 tint = math.lerp(paletteColor, ground, _params.GroundTintStrength);

            // НАСЫЩЕНИЕ: убирает «выбеленность», которая на самом деле — голубизна.
            // Трава даёт B/G = 0.44, а террейн — 0.108, потому что его текстура почти без синего
            // (линейный B = 0.025). Разница в 4 раза читается глазом как седая трава, и одним
            // затемнением это не лечится: серость остаётся. Формула — обычное насыщение вокруг
            // яркости: цвет уходит от серого к чистому тону.
            float luma = 0.2126f * tint.x + 0.7152f * tint.y + 0.0722f * tint.z;
            tint = math.lerp(new float3(luma, luma, luma), tint, _params.Saturation);

            float shade = rng.Range(_params.ShadeMin, _params.ShadeMax);
            // Множитель альбедо приводит яркость к масштабу террейна (см. GrassConfig.AlbedoScale).
            return tint * shade * _params.AlbedoScale;
        }

        /// <summary>Переводит линейный цвет в Color32 с непрозрачной альфой.</summary>
        private static Color32 ToColor32(float3 color) => new Color32(
            (byte)math.clamp(color.x * 255f, 0f, 255f),
            (byte)math.clamp(color.y * 255f, 0f, 255f),
            (byte)math.clamp(color.z * 255f, 0f, 255f),
            255);

        /// <summary>Хеш в диапазон [0..1): из целого кода получается равномерная величина.</summary>
        private static float Hash01(uint hash) => (hash >> 8) * (1f / 16777216f);

        /// <summary>
        /// Value-noise: плавный шум по МИРОВЫМ координатам, детерминированный и Burst-совместимый.
        ///
        /// ПОЧЕМУ СВОЙ, А НЕ FastNoiseLite. `FastNoiseLite` не Burst-совместим и держит мутируемое
        /// состояние — в параллельной джобе его использовать нельзя (PROJECT_CONTEXT §2).
        /// Здесь нужен всего один слой гладкого шума, и 15 строк его дают.
        ///
        /// Решётка шума привязана к МИРУ (деление мировых координат на масштаб), поэтому карта
        /// куртин не зависит от положения патча: травинка на том же месте мира всегда получает
        /// ту же плотность — шва на стыке патчей не возникает.
        /// </summary>
        private static float ValueNoise(float x, float z, int salt)
        {
            int x0 = (int)math.floor(x);
            int z0 = (int)math.floor(z);
            float fx = x - x0;
            float fz = z - z0;

            // Сглаживание 3t²-2t³: у линейной интерполяции видны ромбы решётки.
            float sx = fx * fx * (3f - 2f * fx);
            float sz = fz * fz * (3f - 2f * fz);

            float n00 = Hash01(Rng.Hash(0, x0, z0, salt));
            float n10 = Hash01(Rng.Hash(0, x0 + 1, z0, salt));
            float n01 = Hash01(Rng.Hash(0, x0, z0 + 1, salt));
            float n11 = Hash01(Rng.Hash(0, x0 + 1, z0 + 1, salt));

            float top = math.lerp(n00, n10, sx);
            float bottom = math.lerp(n01, n11, sx);
            return math.lerp(top, bottom, sz);
        }

        /// <summary>
        /// Плотность травы в точке по двум октавам шума: 0..1, где 0 — проплешина, 1 — густая куртина.
        /// Две октавы, а не одна: одна даёт ровные «волны», и глаз читает их как узор, а не как
        /// случайность. Смещение слоёв убирает совпадение узлов решётки.
        /// </summary>
        private float ClumpDensity(float worldX, float worldZ)
        {
            float f = _params.ClumpFrequency;
            float coarse = ValueNoise(worldX * f, worldZ * f, ClumpSalt);
            float fine = ValueNoise(worldX * f * 3.7f + 11.3f, worldZ * f * 3.7f - 7.1f, ClumpSalt + 1);
            return coarse * 0.7f + fine * 0.3f;
        }
    }
}
