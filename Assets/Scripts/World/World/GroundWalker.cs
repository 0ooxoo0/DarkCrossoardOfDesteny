using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Держит объект на высоте рельефа: единственный источник высоты — HeightField (§4.5).</summary>
    public class GroundWalker : MonoBehaviour
    {
        private static readonly ProfilerMarker StepMarker = new ProfilerMarker("GroundWalker.Step");

        [Tooltip("Источник высоты: HeightField берётся только отсюда")]
        [SerializeField] private WorldBootstrap _bootstrap;
        [Tooltip("Смещение над землёй, м: своя точка опоры объекта")]
        [SerializeField] private float _groundOffset;
        [Tooltip("Доля сглаживания подъёма в секунду; 0 — высота ставится мгновенно")]
        [SerializeField, Min(0f)] private float _heightLerp = 18f;

        /// <summary>Готовность выведена из поля, а не из флага (§5): флаг переживает перезагрузку домена, поле — нет.</summary>
        public bool IsInitialized => _bootstrap != null && _bootstrap.HeightField != null;

        /// <summary>Один шаг удержания на высоте рельефа. Зовётся из LateUpdate; публичен ради EditMode-тестов.</summary>
        public void Step(float deltaTime)
        {
            if (!IsInitialized) return;

            StepMarker.Begin();
            Vector3 position = transform.position;

            // Высота берётся ровно в текущей точке XZ: сглаживание только по Y, иначе объект
            // уезжал бы вбок и расходился с будущими коллизиями.
            float target = _bootstrap.HeightField.SampleHeight(position.x, position.z) + _groundOffset;
            float y = _heightLerp > 0f
                ? Mathf.Lerp(position.y, target, Mathf.Clamp01(_heightLerp * deltaTime))
                : target;

            // Стоящий объект не трогает трансформ: иначе он пишется каждый кадр без изменений.
            if (y != position.y) transform.position = new Vector3(position.x, y, position.z);
            StepMarker.End();
        }

        /// <summary>
        /// Позже PlayerController: он двигает объект в Update, и высоту надо ставить после него,
        /// иначе на подъёме появляется дрожание на кадр.
        /// </summary>
        private void LateUpdate()
        {
            Step(Time.deltaTime);
        }
    }
}
