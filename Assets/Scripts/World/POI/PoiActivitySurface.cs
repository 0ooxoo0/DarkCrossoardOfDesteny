using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Метка корня POI-активности. Коллайдеры внутри неё — точная геометрия постройки,
    /// поэтому они служат опорой, даже если лежат на слое CameraOccluder: этот слой
    /// общий с фоновыми деревьями и декорациями, по которым ходить нельзя.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PoiActivitySurface : MonoBehaviour
    {
    }
}
