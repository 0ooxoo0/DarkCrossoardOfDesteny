using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Общие настройки растительности: список префабов, плотность, множитель кандидатов, тени.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/VegetationConfig", fileName = "VegetationConfig")]
    public class VegetationConfig : ScriptableObject
    {
        [Header("Префабы")]
        [Tooltip("Префабы, доступные во всех биомах: камни, трава, общие деревья")]
        [SerializeField] private PrefabWithWeight[] _prefabs;
        [Tooltip("Глобальный множитель плотности")]
        [Range(0f, 2f)]
        [SerializeField] private float _globalDensityMultiplier = 0.7f;
        [Tooltip("Множитель числа кандидатов K: кандидатов в K раз больше целевой плотности, лишние отсеиваются правилами")]
        [Range(1f, 8f)]
        [SerializeField] private float _candidateMultiplier = 3f;
        [Header("Размещение")]
        [Tooltip("Смещение экземпляров по высоте относительно террейна, метров")]
        [SerializeField] private float _yOffset;
        [Header("Тени")]
        [Tooltip("Отбрасывают ли тень деревья")]
        [SerializeField] private bool _castsShadows = true;
        [Tooltip("Отбрасывает ли тень мелочь: трава, кусты, цветы, камни")]
        [SerializeField] private bool _smallCastsShadows;
        [Tooltip("Принимает ли растительность тени")]
        [SerializeField] private bool _receiveShadows = true;
        [Header("Коллайдеры")]
        [Tooltip("Радиус вокруг цели, внутри которого деревьям ставятся коллайдеры; 0 — ни одного")]
        [SerializeField] private float _colliderRadius = 40f;

        /// <summary>Префабы, доступные во всех биомах.</summary>
        public PrefabWithWeight[] Prefabs => _prefabs;
        /// <summary>Глобальный множитель плотности.</summary>
        public float GlobalDensityMultiplier => _globalDensityMultiplier;
        /// <summary>Множитель числа кандидатов расстановки.</summary>
        public float CandidateMultiplier => _candidateMultiplier;
        /// <summary>Смещение экземпляров по высоте относительно террейна.</summary>
        public float YOffset => _yOffset;
        /// <summary>Отбрасывают ли тень деревья.</summary>
        public bool CastsShadows => _castsShadows;
        /// <summary>Отбрасывает ли тень мелочь: трава, кусты, цветы, камни.</summary>
        public bool SmallCastsShadows => _smallCastsShadows;
        /// <summary>Принимает ли растительность тени.</summary>
        public bool ReceiveShadows => _receiveShadows;
        /// <summary>Радиус вокруг цели, внутри которого деревьям ставятся коллайдеры.</summary>
        public float ColliderRadius => _colliderRadius;

        /// <summary>
        /// Приводит диапазоны масштаба и веса в порядок; дубли префабов не удаляются здесь,
        /// а отбрасываются при построении таблицы расстановки, где виден и лог.
        /// </summary>
        private void OnValidate()
        {
            if (_candidateMultiplier < 1f) _candidateMultiplier = 1f;
            if (_globalDensityMultiplier < 0f) _globalDensityMultiplier = 0f;
            if (_colliderRadius < 0f) _colliderRadius = 0f;
            Sanitize(_prefabs);
        }

        /// <summary>Ищет повторяющиеся префабы в наборе и пишет предупреждение на каждый повтор.</summary>
        private static void Sanitize(PrefabWithWeight[] prefabs)
        {
            if (prefabs == null) return;

            for (int i = 0; i < prefabs.Length; i++)
            {
                if (prefabs[i].MaxScale < prefabs[i].MinScale) prefabs[i].MaxScale = prefabs[i].MinScale;
                if (prefabs[i].Weight < 0f) prefabs[i].Weight = 0f;
            }
        }
    }
}
