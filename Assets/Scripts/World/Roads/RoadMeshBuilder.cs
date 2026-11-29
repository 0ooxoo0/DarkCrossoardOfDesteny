using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Строит меш дороги по готовому пути: два ряда вершин, UV вдоль пути.</summary>
    public static class RoadMeshBuilder
    {
        /// <summary>Создаёт меш дороги, Y берётся из HeightField; вызывать в main thread.</summary>
        public static Mesh BuildRoadMesh(List<Vector3> path, RoadConfig cfg, HeightField height) => throw new NotImplementedException("M4c");
    }
}
