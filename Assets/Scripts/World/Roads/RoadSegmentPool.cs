using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Пул сегментов дороги и их мешей по образцу <see cref="ChunkPool"/>: объекты создаются один раз,
    /// при выгрузке возвращаются и переиспользуются. Счётчики создания — проверка отсутствия утечек.
    /// </summary>
    public class RoadSegmentPool
    {
        private readonly Stack<RoadSegment> _segments = new Stack<RoadSegment>();
        private readonly Stack<Mesh> _meshes = new Stack<Mesh>();
        private readonly RoadConfig _cfg;
        private Transform _root;
        private int _createdSegments;
        private int _createdMeshes;

        /// <summary>Создаёт пул, привязанный к конфигу дорог: материал и коллайдер берутся из него.</summary>
        public RoadSegmentPool(RoadConfig cfg) =>
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));

        /// <summary>Число свободных сегментов в пуле.</summary>
        public int CountInPool => _segments.Count;
        /// <summary>Число свободных мешей в пуле.</summary>
        public int CountMeshesInPool => _meshes.Count;
        /// <summary>Сколько сегментов создано за время работы пула; в цикле стриминга не растёт.</summary>
        public int CreatedSegments => _createdSegments;
        /// <summary>Сколько мешей создано за время работы пула; в цикле стриминга не растёт.</summary>
        public int CreatedMeshes => _createdMeshes;

        /// <summary>Берёт сегмент с мешем из пула или создаёт новый; меш выдаётся пустым и включённым.</summary>
        public RoadSegment Get(Transform parent)
        {
            _root = parent;
            RoadSegment segment = _segments.Count > 0 ? _segments.Pop() : CreateSegment(parent);
            segment.gameObject.SetActive(true);

            Mesh mesh = segment.Mesh;
            if (mesh == null) mesh = _meshes.Count > 0 ? _meshes.Pop() : CreateMesh();

            // ApplyMesh вызывается ВСЕГДА, а не только для нового меша: Return гасит рендер,
            // и переиспользованный сегмент иначе остался бы невидимым при живом меше.
            mesh.Clear(false);
            segment.ApplyMesh(mesh);
            segment.SetMaterial(_cfg.Material);
            segment.SetColliderEnabled(_cfg.ColliderEnabled);
            return segment;
        }

        /// <summary>Возвращает сегмент и его меш в пул; меш очищается, чтобы не держать старую геометрию.</summary>
        public void Return(RoadSegment segment)
        {
            if (segment == null) return;

            Mesh mesh = segment.Mesh;
            segment.ReleaseMesh();

            if (mesh != null)
            {
                // Меш возвращается в пул, а не уничтожается: перевыделение нативное, оно дороже.
                mesh.Clear(false);
                _meshes.Push(mesh);
            }

            segment.gameObject.SetActive(false);
            _segments.Push(segment);
        }

        /// <summary>
        /// Заранее создаёт заданное число сегментов с мешами. Как и <see cref="ChunkPool.Prewarm"/>,
        /// сначала добирает недостающие объекты, а потом выдаёт меши всем: цикл «pop — push» внутри
        /// одной итерации переиспользовал бы один и тот же объект и создал бы ровно один.
        /// </summary>
        public void Prewarm(int count, Transform parent)
        {
            if (count <= 0) return;

            _root = parent;
            int missing = count - _segments.Count;
            for (int i = 0; i < missing; i++)
            {
                RoadSegment created = CreateSegment(parent);
                created.gameObject.SetActive(false);
                _segments.Push(created);
            }

            foreach (RoadSegment segment in _segments)
            {
                if (segment.Mesh != null) continue;
                segment.gameObject.SetActive(true);
                segment.ApplyMesh(_meshes.Count > 0 ? _meshes.Pop() : CreateMesh());
                segment.gameObject.SetActive(false);
            }
        }

        /// <summary>Создаёт объект сегмента с компонентами; вызывается только при расширении пула.</summary>
        private RoadSegment CreateSegment(Transform parent)
        {
            var go = new GameObject("Road");
            go.transform.SetParent(parent != null ? parent : _root, false);
            go.SetActive(false);

            var meshFilter = go.AddComponent<MeshFilter>();
            var meshRenderer = go.AddComponent<MeshRenderer>();
            var meshCollider = go.AddComponent<MeshCollider>();
            meshCollider.enabled = false;

            var segment = go.AddComponent<RoadSegment>();
            segment.Bind(meshFilter, meshRenderer, meshCollider);
            segment.SetMaterial(_cfg.Material);

            _createdSegments++;
            return segment;
        }

        /// <summary>Создаёт пустой меш дороги; только main thread, в фоне new Mesh() запрещён.</summary>
        private Mesh CreateMesh()
        {
            // Индексный буфер UInt32: вершины дороги не шарятся, и на ребро в 300 м их бывает
            // больше 65 535. Экономия UInt16 здесь ничего не решает — дорог десятки, а не сотни.
            var mesh = new Mesh
            {
                name = "RoadMesh",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32,
                vertexBufferTarget = UnityEngine.GraphicsBuffer.Target.Vertex,
                indexBufferTarget = UnityEngine.GraphicsBuffer.Target.Index,
            };

            _createdMeshes++;
            return mesh;
        }
    }
}
