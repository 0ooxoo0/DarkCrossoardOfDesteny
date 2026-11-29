using System;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Точка расширения для внешнего спавна зданий на площадках POI.</summary>
    public abstract class BuildingSpawner : MonoBehaviour
    {
        /// <summary>Ставит объекты здания на площадке POI.</summary>
        public abstract void Spawn(POI poi, BuildingConfig config, Transform parent);
        /// <summary>Убирает объекты здания с площадки POI при выгрузке чанка.</summary>
        public virtual void Despawn(POI poi) => throw new NotImplementedException("M3");
        /// <summary>Убирает все поставленные объекты при пересборке мира.</summary>
        public virtual void DespawnAll() => throw new NotImplementedException("M3");
    }
}
