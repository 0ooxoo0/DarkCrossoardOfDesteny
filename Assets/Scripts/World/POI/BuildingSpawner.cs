using System;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Точка расширения для внешнего спавна зданий на площадках POI.</summary>
    public abstract class BuildingSpawner : MonoBehaviour
    {
        /// <summary>Ставит объекты здания на площадке POI.</summary>
        public abstract void Spawn(POI poi, BuildingConfig config, Transform parent);
        /// <summary>
        /// Убирает объекты здания с площадки POI при выгрузке чанка.
        /// По умолчанию ничего не делает: спавнер, который вешает объекты дочерними к чанку,
        /// освобождает их вместе с ним и переопределять этот метод не обязан.
        /// </summary>
        public virtual void Despawn(POI poi) { }
        /// <summary>Убирает все поставленные объекты при пересборке мира.</summary>
        public virtual void DespawnAll() { }
    }
}
