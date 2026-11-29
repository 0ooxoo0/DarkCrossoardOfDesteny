using System;
using UnityEngine;

#pragma warning disable CS0414 // поля читаются реализацией M4c, скелет без логики
namespace DarkCrossroad.World
{
    /// <summary>Один участок дороги в сцене: меш полотна и его материал.</summary>
    public class RoadSegment : MonoBehaviour
    {
        [Header("Компоненты")]
        [SerializeField] private MeshFilter _meshFilter;
        [SerializeField] private MeshRenderer _meshRenderer;
        /// <summary>Меш участка дороги, созданный в main thread.</summary>
        public Mesh Mesh { get; set; }
        /// <summary>Назначает меш участку дороги и пересчитывает границы.</summary>
        public void ApplyMesh(Mesh mesh) => throw new NotImplementedException("M4c");
        /// <summary>Освобождает меш участка при выгрузке.</summary>
        public void ReleaseMesh() => throw new NotImplementedException("M4c");
    }
}
