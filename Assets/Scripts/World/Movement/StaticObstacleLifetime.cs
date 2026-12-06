using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Снимает препятствие, зарегистрированное процедурным объектом (маркер POI, постройка),
    /// когда сам объект уничтожается. Без этого карта копила бы владельцев до перезагрузки мира.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StaticObstacleLifetime : MonoBehaviour
    {
        private StaticObstacleMap _map;
        private int _owner;

        /// <summary>Привязывает владельца препятствия к времени жизни этого объекта.</summary>
        public void Bind(StaticObstacleMap map, int owner)
        {
            _map = map;
            _owner = owner;
        }

        private void OnDestroy()
        {
            if (_map == null) return;
            _map.ReleaseOwner(_owner);
            _map = null;
        }
    }
}
