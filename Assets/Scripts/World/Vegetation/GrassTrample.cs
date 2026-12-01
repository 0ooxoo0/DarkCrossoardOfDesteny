using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Кольцо точек приминания травы: постановка под игроком, линейное затухание, запись в шейдер.</summary>
    public class GrassTrample
    {
        /// <summary>Наибольшее число точек, которое читает шейдер. Обязано совпадать с GRASS_MAX_TRAMPLE_POINTS.</summary>
        public const int MaxPoints = 8;

        // Идентификаторы глобальных параметров берутся один раз: строковый поиск по имени
        // на каждом кадре — лишняя работа, а имя нужно только здесь.
        private static readonly int TramplePointsId = Shader.PropertyToID("_TramplePoints");
        private static readonly int TrampleCountId = Shader.PropertyToID("_TrampleCount");
        private static readonly int TrampleStrengthId = Shader.PropertyToID("_TrampleStrength");
        private static readonly int TrampleDownRatioId = Shader.PropertyToID("_TrampleDownRatio");
        private static readonly int PatchOriginId = Shader.PropertyToID("_GrassPatchOrigin");

        // Массив и буфер компакции создаются ОДИН раз на объект: Tick не должен аллоцировать.
        private readonly Vector4[] _points = new Vector4[MaxPoints];
        private readonly Vector4[] _writeBuffer = new Vector4[MaxPoints];
        private readonly Vector4[] _emptyPoints = new Vector4[MaxPoints];

        private GrassConfig _cfg;
        private Transform _target;
        private Vector3 _lastPlaced;
        private bool _hasLastPlaced;
        private int _count;
        private float _radius;
        private float _strength;
        private float _downRatio;
        private float _lifetime;
        private float _step;

        // Скорость затухания в единицах w за секунду. w точки равен РАДИУСУ (radius × strength,
        // §4.18), поэтому вычитать deltaTime / lifetime нельзя: точка жила бы lifetime × radius ×
        // strength секунд (0.9 × 1.0 при дефолтах вместо 1.5, а при strength = 0.5 — 0.675).
        // Нормировка на радиус возвращает времени жизни ровно trampleLifetimeSeconds.
        private float _decayPerSecond;
        private bool _written;

        /// <summary>Число активных точек сейчас.</summary>
        public int ActiveCount => _count;

        /// <summary>Задаёт конфиг, цель (игрока) и радиус приминания.</summary>
        public void Configure(GrassConfig cfg, Transform target)
        {
            _cfg = cfg;
            _target = target;

            if (cfg == null)
            {
                ReleaseAll();
                return;
            }

            // Значения копируются из конфига на момент настройки: в горячем пути чтение
            // ScriptableObject-свойств ни к чему, а конфиг травы в рантайме не меняется.
            _radius = Mathf.Max(0.01f, cfg.TrampleRadius);
            _strength = Mathf.Clamp01(cfg.TrampleStrength);
            _downRatio = Mathf.Clamp01(cfg.TrampleDownRatio);
            _lifetime = Mathf.Max(0.05f, cfg.TrampleLifetimeSeconds);
            _step = Mathf.Max(0.05f, cfg.TrampleStepMeters);

            // w точки стартует с радиуса и обязан дойти до нуля ровно за _lifetime секунд.
            // При strength = 0 точка не приминает вовсе: w = 0, значит затухать нечему.
            _decayPerSecond = _radius * _strength > 0f ? _radius * _strength / _lifetime : 0f;
        }

        /// <summary>Ставит точку под целью, если она отошла на шаг; затухает и пишет параметры в шейдер.</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            Decay(deltaTime);

            if (_target != null && _cfg != null)
            {
                Vector3 position = _target.position;
                // Проверка идёт по ПОСЛЕДНЕЙ ПОСТАВЛЕННОЙ точке, а не по массиву: массив к этому
                // моменту уже отработал, и стоящий игрок ставил бы новую точку каждый раз,
                // как только прежняя погасла — трава под стоящим не восстанавливалась бы никогда.
                if (!_hasLastPlaced || HasMovedAway(position)) Place(position);
            }

            if (_count > 0 || _written) WriteToShader();
        }

        /// <summary>Сбрасывает все точки и глобальные параметры шейдера; цель и конфиг сохраняются.</summary>
        public void ReleaseAll()
        {
            _count = 0;
            _hasLastPlaced = false;
            _written = false;

            // Обнуление обязательно: без него после выхода из play mode трава следующего
            // запуска осталась бы примятой в точках прошлого (глобальные параметры живут
            // вне сцены и переживают её перезагрузку).
            Shader.SetGlobalVectorArray(TramplePointsId, _emptyPoints);
            Shader.SetGlobalFloat(TrampleCountId, 0f);

            // Прочие параметры приминания гасятся здесь же: промт §5.4 требует сброса ВСЕХ
            // глобальных параметров, а не только массива точек. Значения нулевые, а не «как
            // в конфиге»: конфига в момент выключения может уже не быть, а ноль безвреден —
            // следующий запуск пишет свои значения первым же тиком.
            Shader.SetGlobalFloat(TrampleStrengthId, 0f);
            Shader.SetGlobalFloat(TrampleDownRatioId, 0f);
            Shader.SetGlobalVector(PatchOriginId, Vector4.zero);
        }

        /// <summary>Задаёт мировой origin патча: деформация считается в мировых координатах.</summary>
        public void SetPatchOrigin(Vector3 origin)
        {
            Shader.SetGlobalVector(PatchOriginId, new Vector4(origin.x, 0f, origin.z, 0f));
        }

        /// <summary>Уменьшает силу точек и выбрасывает отработавшие; порядок остальных не меняется.</summary>
        private void Decay(float deltaTime)
        {
            float decrement = _decayPerSecond * deltaTime;

            for (int i = 0; i < _count; i++)
            {
                _points[i].w -= decrement;
            }

            // Компакция: точек максимум восемь, поэтому сдвиг вручную дешевле списка.
            int alive = 0;
            for (int i = 0; i < _count; i++)
            {
                if (_points[i].w > 0f) _points[alive++] = _points[i];
            }

            _count = alive;
        }

        /// <summary>Проверяет, отошла ли цель от последней поставленной точки больше чем на шаг.</summary>
        private bool HasMovedAway(Vector3 position)
        {
            float dx = position.x - _lastPlaced.x;
            float dz = position.z - _lastPlaced.z;
            return dx * dx + dz * dz >= _step * _step;
        }

        /// <summary>Ставит точку в свободный слот либо вытесняет самую слабую (её след уже почти исчез).</summary>
        private void Place(Vector3 position)
        {
            _lastPlaced = position;
            _hasLastPlaced = true;

            if (_count < MaxPoints)
            {
                _points[_count++] = new Vector4(position.x, position.y, position.z, _radius * _strength);
                return;
            }

            int weakest = 0;
            for (int i = 1; i < MaxPoints; i++)
            {
                if (_points[i].w < _points[weakest].w) weakest = i;
            }

            _points[weakest] = new Vector4(position.x, position.y, position.z, _radius * _strength);
        }

        /// <summary>Пишет параметры приминания в глобальные uniform шейдера.</summary>
        private void WriteToShader()
        {
            for (int i = 0; i < MaxPoints; i++)
            {
                _writeBuffer[i] = i < _count ? _points[i] : Vector4.zero;
            }

            Shader.SetGlobalVectorArray(TramplePointsId, _writeBuffer);
            Shader.SetGlobalFloat(TrampleCountId, _count);
            Shader.SetGlobalFloat(TrampleStrengthId, _strength);
            Shader.SetGlobalFloat(TrampleDownRatioId, _downRatio);
            _written = _count > 0;
        }
    }
}
