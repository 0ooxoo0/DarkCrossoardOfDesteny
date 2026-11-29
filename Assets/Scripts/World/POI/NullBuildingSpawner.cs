using System;
using UnityEngine;

#pragma warning disable CS0414 // поле читается реализацией M3, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Заглушка спавнера: ставит маркер-куб по размеру площадки вместо реального здания.</summary>
    public class NullBuildingSpawner : BuildingSpawner
    {
        [Tooltip("Конфиг POI, из него берётся префаб маркера")]
        [SerializeField] private POIConfig _poiConfig;
        /// <summary>Ставит маркер-куб, отмасштабированный под размер площадки.</summary>
        public override void Spawn(POI poi, BuildingConfig config, Transform parent) => throw new NotImplementedException("M3");
        /// <summary>Убирает маркер с площадки POI.</summary>
        public override void Despawn(POI poi) => throw new NotImplementedException("M3");
    }
}
