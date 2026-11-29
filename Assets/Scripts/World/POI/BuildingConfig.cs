using UnityEngine;

#pragma warning disable CS0414 // поля читаются реализацией M3, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Конфиг здания, которое ставит внешний спавнер: имя, размер, тип, префаб.</summary>
    [CreateAssetMenu(menuName = "DarkCrossroad/World/BuildingConfig", fileName = "BuildingConfig")]
    public class BuildingConfig : ScriptableObject
    {
        [Header("Здание")]
        [Tooltip("Отображаемое имя здания")]
        [SerializeField] private string _displayName = "Building";
        [Tooltip("Размер здания в метрах")]
        [SerializeField] private Vector2Int _size = new Vector2Int(8, 8);
        [Tooltip("Идентификатор типа POI, к которому относится здание")]
        [SerializeField] private int _typeId;
        [Tooltip("Префаб здания, будет поставлен позже, может быть пустым")]
        [SerializeField] private GameObject _prefabToPlaceLater;
        /// <summary>Отображаемое имя здания.</summary>
        public string DisplayName => _displayName;
        /// <summary>Размер здания в метрах.</summary>
        public Vector2Int Size => _size;
        /// <summary>Идентификатор типа POI здания.</summary>
        public int TypeId => _typeId;
        /// <summary>Префаб здания, который будет поставлен позже, может быть null.</summary>
        public GameObject PrefabToPlaceLater => _prefabToPlaceLater;
    }
}
