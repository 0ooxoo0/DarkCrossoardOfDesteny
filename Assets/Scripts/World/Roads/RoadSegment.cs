using System;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Один участок дороги в сцене: меш полотна, материал из <see cref="RoadConfig"/> и коллайдер по флагу.
    /// MonoBehaviour и владеет мешем ⇒ только main thread.
    /// </summary>
    public class RoadSegment : MonoBehaviour
    {
        [Header("Компоненты")]
        [SerializeField] private MeshFilter _meshFilter;
        [SerializeField] private MeshRenderer _meshRenderer;
        [SerializeField] private MeshCollider _meshCollider;

        /// <summary>Меш участка дороги; владелец — пул сегментов, а не сам сегмент.</summary>
        public Mesh Mesh { get; set; }

        /// <summary>Включён ли рендер участка; флаг хранится, чтобы не дёргать enabled каждый кадр.</summary>
        public bool IsVisible => _meshRenderer != null && _meshRenderer.enabled;

        /// <summary>Привязывает компоненты, созданные пулом; вызывается один раз при создании объекта.</summary>
        public void Bind(MeshFilter meshFilter, MeshRenderer meshRenderer, MeshCollider meshCollider)
        {
            _meshFilter = meshFilter != null ? meshFilter : throw new ArgumentNullException(nameof(meshFilter));
            _meshRenderer = meshRenderer != null ? meshRenderer : throw new ArgumentNullException(nameof(meshRenderer));
            _meshCollider = meshCollider;
            _meshRenderer.enabled = false;
        }

        /// <summary>Назначает материал полотна; null допустим — тогда остаётся материал по умолчанию.</summary>
        public void SetMaterial(Material material)
        {
            if (_meshRenderer != null && material != null) _meshRenderer.sharedMaterial = material;
        }

        /// <summary>
        /// Назначает меш участку и включает рендер. Границы меша уже посчитаны билдером,
        /// поэтому RecalculateBounds здесь не вызывается.
        /// </summary>
        public void ApplyMesh(Mesh mesh)
        {
            if (_meshFilter == null) throw new InvalidOperationException("RoadSegment.Bind не вызывался");

            Mesh = mesh;
            _meshFilter.sharedMesh = mesh;
            _meshRenderer.enabled = mesh != null;
            if (_meshCollider != null) _meshCollider.sharedMesh = mesh;
        }

        /// <summary>Снимает меш с участка: рендер гаснет, коллайдер отпускает геометрию, меш возвращает пул.</summary>
        public void ReleaseMesh()
        {
            if (_meshFilter != null) _meshFilter.sharedMesh = null;
            if (_meshCollider != null)
            {
                _meshCollider.sharedMesh = null;
                _meshCollider.enabled = false;
            }

            if (_meshRenderer != null) _meshRenderer.enabled = false;
            Mesh = null;
        }

        /// <summary>Включает или выключает коллайдер дороги; без меша включение невозможно.</summary>
        public void SetColliderEnabled(bool enabled)
        {
            if (_meshCollider == null) return;
            _meshCollider.enabled = enabled && _meshFilter != null && _meshFilter.sharedMesh != null;
        }
    }
}
