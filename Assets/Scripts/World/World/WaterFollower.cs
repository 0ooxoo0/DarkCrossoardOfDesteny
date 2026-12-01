using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Держит плоскость воды на постоянной высоте строго под целью стриминга (игроком).
    ///
    /// Зачем: мир стримится бесконечно, а плоскость воды конечна. Без следования вода
    /// кончалась бы у начала координат, и озёра на дальних чанках оставались бы пустыми ямами.
    ///
    /// Размер плоскости выводится из радиуса отрисовки, а не задаётся «на глаз»:
    /// видимый террейн — круг радиусом `renderRadiusChunks * chunkSize`, значит сторона квадрата
    /// должна быть не меньше его диаметра, иначе по краям обзора появятся полосы без воды.
    /// Лишнего не берём: всё, что дальше тумана, только тратит fill rate.
    /// </summary>
    [RequireComponent(typeof(MeshRenderer))]
    public class WaterFollower : MonoBehaviour
    {
        [Header("Следование")]
        [Tooltip("Цель, под которой держится вода; обычно совпадает с целью стриминга чанков")]
        [SerializeField] private Transform _follow;
        [Tooltip("Размер чанка в метрах, для расчёта размера плоскости")]
        [SerializeField] private int _chunkSize = 64;
        [Tooltip("Радиус отрисовки в чанках: из него выводится сторона плоскости")]
        [SerializeField] private int _renderRadiusChunks = 5;
        [Tooltip("Запас поверх диаметра видимой зоны, чтобы при сдвиге на шаг сетки не оголялся край")]
        [Range(1f, 2f)]
        [SerializeField] private float _sizeMargin = 1.2f;

        /// <summary>Текущая сторона плоскости в метрах, для HUD и тестов.</summary>
        public float PlaneSize { get; private set; }

        /// <summary>Задаёт цель следования и пересчитывает размер плоскости по радиусу отрисовки.</summary>
        public void Configure(Transform follow, int chunkSize, int renderRadiusChunks)
        {
            _follow = follow;
            _chunkSize = chunkSize > 0 ? chunkSize : 64;
            _renderRadiusChunks = renderRadiusChunks > 0 ? renderRadiusChunks : 1;
            ApplySize();
        }

        /// <summary>
        /// Сторона квадрата воды: диаметр видимой зоны с запасом на сдвиг сетки.
        /// Чистая функция — вынесена отдельно, чтобы проверялась тестом без сцены.
        /// </summary>
        public static float ComputeSize(int chunkSize, int renderRadiusChunks, float margin)
        {
            int visibleRadius = chunkSize * renderRadiusChunks;
            return 2f * visibleRadius * margin;
        }

        /// <summary>Применяет вычисленный размер к трансформу плоскости (квад 1x1 масштабируется).</summary>
        private void ApplySize()
        {
            PlaneSize = ComputeSize(_chunkSize, _renderRadiusChunks, _sizeMargin);
            Vector3 scale = transform.localScale;
            scale.x = PlaneSize;
            scale.y = PlaneSize;
            transform.localScale = scale;
        }

        /// <summary>
        /// Округляет координату до шага сетки чанка. Сдвиг кратен размеру чанка, а не метру:
        /// при непрерывном следовании плоскость «плывёт» относительно рельефа и по кромке воды
        /// видно дрожание береговой линии.
        /// </summary>
        public static float SnapToGrid(float value, int chunkSize)
        {
            if (chunkSize <= 0) return value;
            return Mathf.Round(value / chunkSize) * chunkSize;
        }

        /// <summary>Ставит воду под цель, сохраняя высоту (уровень воды един для всего мира).</summary>
        private void LateUpdate()
        {
            if (_follow == null) return;

            Vector3 target = _follow.position;
            Vector3 position = transform.position;
            position.x = SnapToGrid(target.x, _chunkSize);
            position.z = SnapToGrid(target.z, _chunkSize);
            transform.position = position;
        }

#if UNITY_EDITOR
        /// <summary>Пересчитывает размер при правке настроек в инспекторе.</summary>
        private void OnValidate()
        {
            if (_chunkSize <= 0) _chunkSize = 64;
            if (_renderRadiusChunks <= 0) _renderRadiusChunks = 1;
            ApplySize();
        }
#endif
    }
}
