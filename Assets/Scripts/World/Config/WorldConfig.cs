using System;
using UnityEngine;

#pragma warning disable CS0414 // поля читаются реализацией M1..M5, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Параметры генерации мира: размеры, шум, биомы, бюджеты кадра.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/WorldConfig", fileName = "WorldConfig")]
    public class WorldConfig : ScriptableObject
    {
        [Header("Мир")]
        [Tooltip("Сид генерации, определяет весь мир")]
        [SerializeField] private int _seed = 42;
        [Tooltip("Размер чанка в метрах")]
        [SerializeField] private int _chunkSize = 64;
        [Tooltip("Радиус загрузки в чанках вокруг игрока")]
        [Range(1, 16)]
        [SerializeField] private int _viewDistanceChunks = 5;
        [Tooltip("Гистерезис выгрузки: радиус выгрузки = загрузка + это значение")]
        [Range(0, 8)]
        [SerializeField] private int _unloadHysteresis = 2;
        [Tooltip("Максимальная высота мира в метрах: кламп формулы, не цель рельефа")]
        [SerializeField] private float _heightScale = 260f;
        [Tooltip("Уровень воды в метрах")]
        [SerializeField] private float _waterLevel = 28f;
        [Header("Шум высот: пологая основа")]
        [Tooltip("Частота шума основы: длинноволновые холмы")]
        [SerializeField] private float _noiseFrequency = 0.0013f;
        [Tooltip("Амплитуда основы в метрах: размах холмов вверх и вниз")]
        [SerializeField] private float _baseHeightAmplitude = 32f;
        [Tooltip("Средний уровень рельефа в метрах до масштаба биома")]
        [SerializeField] private float _baseHeightOffset = 44f;
        [Tooltip("Число октав фрактала высот")]
        [Range(1, 8)]
        [SerializeField] private int _noiseOctaves = 3;
        [Tooltip("Лакунарность фрактала")]
        [SerializeField] private float _noiseLacunarity = 2f;
        [Tooltip("Усиление фрактала")]
        [Range(0f, 1f)]
        [SerializeField] private float _noiseGain = 0.42f;
        [Header("Шум высот: горы")]
        [Tooltip("Частота маски гор: чем меньше, тем крупнее горные массивы")]
        [SerializeField] private float _mountainMaskFrequency = 0.0005f;
        [Tooltip("Порог маски гор: ниже него гор нет вообще, выше начинается подъём")]
        [Range(-1f, 1f)]
        [SerializeField] private float _mountainMaskThreshold = 0.36f;
        [Tooltip("Ширина перехода маски гор: больше — положе подход к горам")]
        [Range(0.01f, 1f)]
        [SerializeField] private float _mountainMaskRamp = 0.22f;
        [Tooltip("Частота куполов гор: чем меньше, тем шире и положе склоны")]
        [SerializeField] private float _mountainFrequency = 0.00095f;
        [Tooltip("Высота гор в метрах поверх основы")]
        [SerializeField] private float _mountainAmplitude = 200f;
        [Header("Биомы")]
        [Tooltip("Частота шума биомов")]
        [SerializeField] private float _biomeNoiseFrequency = 0.005f;
        [Tooltip("Высота, выше которой доминируют горы")]
        [SerializeField] private float _mountainHeightThreshold = 85f;
        [Tooltip("Полоса над уровнем воды, где доминирует болото")]
        [SerializeField] private float _swampBand = 6f;
        [Tooltip("Множитель высоты в горном биоме оставлен для совместимости, не используется")]
        [SerializeField] private float _mountainHeightScale = 1.6f;
        [Tooltip("Добавка высоты в метрах в горном биоме (горы уже учтены в формуле шума)")]
        [SerializeField] private float _mountainHeightDelta = 0f;
        [Tooltip("Множитель высоты в болотном биоме оставлен для совместимости, не используется")]
        [SerializeField] private float _swampHeightScale = 0.55f;
        [Tooltip("Просадка высоты в метрах в болотном биоме")]
        [SerializeField] private float _swampHeightDelta = -8f;
        [Tooltip("Конфиги биомов в фиксированном порядке, индекс = BiomeId")]
        [SerializeField] private BiomeConfig[] _biomeConfigs;
        [Header("Производительность")]
        [Tooltip("Сколько чанков разрешено применить в main thread за кадр")]
        [Range(1, 8)]
        [SerializeField] private int _maxChunksAppliedPerFrame = 2;
        [Tooltip("Включать коллайдеры растительности (дорого)")]
        [SerializeField] private bool _vegetationColliders;
        [Tooltip("Материал террейна с шейдером DarkCrossroad/LowPolyVertexColor")]
        [SerializeField] private Material _terrainMaterial;
        [Tooltip("Масштаб UV террейна: сколько метров мира приходится на один тайл текстуры")]
        [Range(1f, 64f)]
        [SerializeField] private float _terrainUvScale = 8f;
        /// <summary>Сид генерации мира.</summary>
        public int Seed => _seed;
        /// <summary>Размер чанка в метрах.</summary>
        public int ChunkSize => _chunkSize;
        /// <summary>Радиус загрузки в чанках.</summary>
        public int ViewDistanceChunks => _viewDistanceChunks;
        /// <summary>Гистерезис выгрузки в чанках.</summary>
        public int UnloadHysteresis => _unloadHysteresis;
        /// <summary>Максимальная высота мира в метрах.</summary>
        public float HeightScale => _heightScale;
        /// <summary>Уровень воды в метрах.</summary>
        public float WaterLevel => _waterLevel;
        /// <summary>Базовая частота шума высот (пологая основа).</summary>
        public float NoiseFrequency => _noiseFrequency;
        /// <summary>Амплитуда основы в метрах.</summary>
        public float BaseHeightAmplitude => _baseHeightAmplitude;
        /// <summary>Средний уровень рельефа в метрах.</summary>
        public float BaseHeightOffset => _baseHeightOffset;
        /// <summary>Число октав фрактала высот.</summary>
        public int NoiseOctaves => _noiseOctaves;
        /// <summary>Лакунарность фрактала высот.</summary>
        public float NoiseLacunarity => _noiseLacunarity;
        /// <summary>Усиление фрактала высот.</summary>
        public float NoiseGain => _noiseGain;
        /// <summary>Частота маски гор.</summary>
        public float MountainMaskFrequency => _mountainMaskFrequency;
        /// <summary>Порог маски гор.</summary>
        public float MountainMaskThreshold => _mountainMaskThreshold;
        /// <summary>Ширина перехода маски гор.</summary>
        public float MountainMaskRamp => _mountainMaskRamp;
        /// <summary>Частота куполов гор.</summary>
        public float MountainFrequency => _mountainFrequency;
        /// <summary>Высота гор в метрах поверх основы.</summary>
        public float MountainAmplitude => _mountainAmplitude;
        /// <summary>Частота шума биомов.</summary>
        public float BiomeNoiseFrequency => _biomeNoiseFrequency;
        /// <summary>Порог высоты для горного биома.</summary>
        public float MountainHeightThreshold => _mountainHeightThreshold;
        /// <summary>Полоса болота над уровнем воды.</summary>
        public float SwampBand => _swampBand;
        /// <summary>Множитель высоты горного биома (устарел, горы в формуле шума).</summary>
        public float MountainHeightScale => _mountainHeightScale;
        /// <summary>Добавка высоты в метрах в горном биоме.</summary>
        public float MountainHeightDelta => _mountainHeightDelta;
        /// <summary>Множитель высоты болотного биома (устарел).</summary>
        public float SwampHeightScale => _swampHeightScale;
        /// <summary>Просадка высоты в метрах в болотном биоме.</summary>
        public float SwampHeightDelta => _swampHeightDelta;
        /// <summary>Конфиги биомов в фиксированном порядке.</summary>
        public BiomeConfig[] BiomeConfigs => _biomeConfigs;
        /// <summary>Бюджет применения чанков на кадр.</summary>
        public int MaxChunksAppliedPerFrame => _maxChunksAppliedPerFrame;
        /// <summary>Включены ли коллайдеры растительности.</summary>
        public bool VegetationColliders => _vegetationColliders;
        /// <summary>Материал террейна.</summary>
        public Material TerrainMaterial => _terrainMaterial;
        /// <summary>Масштаб UV террейна в метрах на тайл текстуры.</summary>
        public float TerrainUvScale => _terrainUvScale;
        /// <summary>Проверяет корректность настроек в редакторе; не бросает исключений никогда.</summary>
        private void OnValidate()
        {
            // Верхний предел выведен из бюджета памяти: 512² узлов даёт больше миллиона вершин на чанк.
            if (_chunkSize < 1) _chunkSize = 1;
            if (_chunkSize > 512) _chunkSize = 512;
            if (_viewDistanceChunks < 1) _viewDistanceChunks = 1;
            if (_unloadHysteresis < 1) _unloadHysteresis = 1;
            if (_heightScale < 1f) _heightScale = 1f;
            if (_maxChunksAppliedPerFrame < 1) _maxChunksAppliedPerFrame = 1;
            if (_noiseFrequency <= 0f) _noiseFrequency = 0.0001f;
            if (_mountainMaskFrequency <= 0f) _mountainMaskFrequency = 0.0001f;
            if (_mountainFrequency <= 0f) _mountainFrequency = 0.0001f;
            if (_mountainMaskRamp < 0.01f) _mountainMaskRamp = 0.01f;
            if (_baseHeightAmplitude < 0f) _baseHeightAmplitude = 0f;
            if (_mountainAmplitude < 0f) _mountainAmplitude = 0f;
            if (_biomeNoiseFrequency <= 0f) _biomeNoiseFrequency = 0.0001f;
            if (_terrainUvScale < 0.01f) _terrainUvScale = 0.01f;
        }
    }
}
