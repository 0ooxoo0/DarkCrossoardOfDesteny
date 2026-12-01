using System;
using UnityEngine;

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
        [Tooltip("Радиус ОТРИСОВКИ в чанках: сколько видно. Ставит пользователь, автоматически не растёт")]
        [Range(1, 32)]
        [SerializeField] private int _renderRadiusChunks = 5;
        [Tooltip("Радиус ПОДГОТОВКИ в чанках: до чего стримим в фоне; должен быть не меньше радиуса отрисовки")]
        [Range(1, 32)]
        [SerializeField] private int _targetRadiusChunks = 12;
        [Tooltip("Гистерезис выгрузки: выгрузка при дистанции > targetRadius + это значение")]
        [Range(0, 8)]
        [SerializeField] private int _unloadHysteresis = 2;
        [Tooltip("Максимальная высота мира в метрах: кламп формулы, не цель рельефа")]
        [SerializeField] private float _heightScale = 260f;
        [Tooltip("Уровень воды в метрах")]
        [SerializeField] private float _waterLevel = 28f;
        [Header("Шум высот: пологая основа")]
        [Tooltip("Частота шума основы: длинноволновые холмы. Волна = 1/частота метров")]
        [SerializeField] private float _noiseFrequency = 0.0029f;
        [Tooltip("Амплитуда основы в метрах: размах холмов вверх и вниз")]
        [SerializeField] private float _baseHeightAmplitude = 14f;
        [Tooltip("Средний уровень рельефа в метрах до масштаба биома")]
        [SerializeField] private float _baseHeightOffset = 37f;
        [Tooltip("Число октав фрактала высот")]
        [Range(1, 8)]
        [SerializeField] private int _noiseOctaves = 3;
        [Tooltip("Лакунарность фрактала")]
        [SerializeField] private float _noiseLacunarity = 2f;
        [Tooltip("Усиление фрактала")]
        [Range(0f, 1f)]
        [SerializeField] private float _noiseGain = 0.42f;
        [Header("Шум высот: низины, бугры, деталь")]
        [Tooltip("Частота низин: широкие впадины, в которых ложатся озёра")]
        [SerializeField] private float _basinFrequency = 0.0021f;
        [Tooltip("Глубина низин в метрах")]
        [SerializeField] private float _basinAmplitude = 10f;
        [Tooltip("Частота бугров: рельеф, читаемый на 20-50 м")]
        [SerializeField] private float _midFrequency = 0.01f;
        [Tooltip("Высота бугров в метрах")]
        [SerializeField] private float _midAmplitude = 3f;
        [Tooltip("Частота мелкой детали: неровности под ногами")]
        [SerializeField] private float _detailFrequency = 0.033f;
        [Tooltip("Высота мелкой детали в метрах")]
        [SerializeField] private float _detailAmplitude = 1f;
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
        [Tooltip("Бюджет времени main thread на стриминг за кадр, мс: это и есть «не понижая FPS». Главный механизм")]
        [Range(0.5f, 8f)]
        [SerializeField] private float _streamingBudgetMs = 2f;
        [Tooltip("Жёсткий верхний предел применений за кадр, safety cap; бюджет по времени главный")]
        [Range(1, 64)]
        [SerializeField] private int _maxChunksAppliedPerFrame = 8;
        [Tooltip("Предел включений/выключений рендера за кадр; смена enabled триггерит перестройку батчей")]
        [Range(1, 512)]
        [SerializeField] private int _maxVisibilityChangesPerFrame = 64;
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
        /// <summary>Радиус отрисовки в чанках: сколько видно.</summary>
        public int RenderRadiusChunks => _renderRadiusChunks;
        /// <summary>Радиус подготовки в чанках: до чего готовим чанки в фоне.</summary>
        public int TargetRadiusChunks => _targetRadiusChunks;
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
        /// <summary>Частота низин.</summary>
        public float BasinFrequency => _basinFrequency;
        /// <summary>Глубина низин в метрах.</summary>
        public float BasinAmplitude => _basinAmplitude;
        /// <summary>Частота бугров.</summary>
        public float MidFrequency => _midFrequency;
        /// <summary>Высота бугров в метрах.</summary>
        public float MidAmplitude => _midAmplitude;
        /// <summary>Частота мелкой детали.</summary>
        public float DetailFrequency => _detailFrequency;
        /// <summary>Высота мелкой детали в метрах.</summary>
        public float DetailAmplitude => _detailAmplitude;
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
        /// <summary>Бюджет времени стриминга на кадр в миллисекундах.</summary>
        public float StreamingBudgetMs => _streamingBudgetMs;
        /// <summary>Жёсткий предел применений чанков за кадр.</summary>
        public int MaxChunksAppliedPerFrame => _maxChunksAppliedPerFrame;
        /// <summary>Предел изменений видимости за кадр.</summary>
        public int MaxVisibilityChangesPerFrame => _maxVisibilityChangesPerFrame;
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
            if (_renderRadiusChunks < 1) _renderRadiusChunks = 1;
            if (_renderRadiusChunks > 32) _renderRadiusChunks = 32;
            if (_targetRadiusChunks > 32) _targetRadiusChunks = 32;

            // Задел меньше видимого бессмысленен: игрок упрётся в границу, где чанков ещё нет.
            // Это ошибка настройки, а не повод бросить исключение: возвращаем управление, подобрав значение.
            if (_targetRadiusChunks < _renderRadiusChunks)
            {
                _targetRadiusChunks = _renderRadiusChunks;
                Debug.LogError("WorldConfig: targetRadiusChunks меньше renderRadiusChunks; поднят до renderRadiusChunks", this);
            }

            if (_unloadHysteresis < 1) _unloadHysteresis = 1;
            if (_heightScale < 1f) _heightScale = 1f;
            if (_streamingBudgetMs < 0.5f) _streamingBudgetMs = 0.5f;
            if (_streamingBudgetMs > 8f) _streamingBudgetMs = 8f;
            if (_maxChunksAppliedPerFrame < 1) _maxChunksAppliedPerFrame = 1;
            if (_maxVisibilityChangesPerFrame < 1) _maxVisibilityChangesPerFrame = 1;
            if (_noiseFrequency <= 0f) _noiseFrequency = 0.0001f;
            if (_basinFrequency <= 0f) _basinFrequency = 0.0001f;
            if (_midFrequency <= 0f) _midFrequency = 0.0001f;
            if (_detailFrequency <= 0f) _detailFrequency = 0.0001f;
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
