using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Пул чанков и их мешей: выдаёт готовые объекты и забирает их обратно без аллокаций.</summary>
    public class ChunkPool
    {
        private readonly Stack<Chunk> _chunks = new Stack<Chunk>();
        private readonly Stack<Mesh> _meshes = new Stack<Mesh>();
        private readonly WorldConfig _cfg;
        private readonly Material _terrainMaterial;
        private int _createdChunks;
        private int _createdMeshes;

        /// <summary>Создаёт пул, привязанный к конфигу мира и материалу террейна.</summary>
        public ChunkPool(WorldConfig cfg, Material terrainMaterial)
        {
            _cfg = cfg != null ? cfg : throw new ArgumentNullException(nameof(cfg));
            _terrainMaterial = terrainMaterial;
        }

        /// <summary>Число свободных чанков в пуле.</summary>
        public int CountInPool => _chunks.Count;

        /// <summary>Число свободных мешей в пуле.</summary>
        public int CountMeshesInPool => _meshes.Count;

        /// <summary>Сколько всего объектов чанков было создано за время работы пула.</summary>
        public int CreatedChunks => _createdChunks;

        /// <summary>Сколько всего мешей было создано за время работы пула.</summary>
        public int CreatedMeshes => _createdMeshes;

        /// <summary>Берёт чанк из пула или создаёт новый; меш тоже берётся из пула.</summary>
        public Chunk Get(Transform parent)
        {
            Chunk chunk = _chunks.Count > 0 ? _chunks.Pop() : CreateChunk(parent);
            chunk.gameObject.SetActive(true);

            Mesh mesh = chunk.Mesh;
            if (mesh == null)
            {
                mesh = _meshes.Count > 0 ? _meshes.Pop() : CreateMesh();
                chunk.Mesh = mesh;
            }

            return chunk;
        }

        /// <summary>Возвращает чанк и его меш в пул, сбрасывая данные.</summary>
        public void Return(Chunk chunk)
        {
            if (chunk == null) return;

            Mesh mesh = chunk.Mesh;
            if (mesh != null)
            {
                // Меш возвращается в пул, а не уничтожается: перевыделение памяти на каждый чанк дороже.
                mesh.Clear(false);
                _meshes.Push(mesh);
                chunk.Mesh = null;
            }

            chunk.gameObject.SetActive(false);
            _chunks.Push(chunk);
        }

        /// <summary>
        /// Заранее создаёт заданное число чанков с мешами.
        /// Забирает из пула только те объекты, что уже есть, и создаёт недостающие: цикл
        /// «pop — push» внутри одной итерации переиспользовал бы один и тот же объект и создал бы ровно один.
        /// </summary>
        public void Prewarm(int count, Transform parent)
        {
            if (count <= 0) return;

            int existing = _chunks.Count;
            int missing = count - existing;

            for (int i = 0; i < missing; i++)
            {
                Chunk created = CreateChunk(parent);
                created.gameObject.SetActive(false);
                _chunks.Push(created);
            }

            // Меши нужны всем чанкам пула, включая те, что уже лежали там без меша.
            foreach (Chunk chunk in _chunks)
            {
                if (chunk.Mesh != null) continue;
                chunk.Mesh = _meshes.Count > 0 ? _meshes.Pop() : CreateMesh();
            }
        }

        /// <summary>Создаёт объект чанка с компонентами; вызывается только при расширении пула.</summary>
        private Chunk CreateChunk(Transform parent)
        {
            var go = new GameObject("Chunk");
            go.transform.SetParent(parent, false);
            go.SetActive(false);

            var meshFilter = go.AddComponent<MeshFilter>();
            var meshRenderer = go.AddComponent<MeshRenderer>();
            // Коллайдер не добавляется: по решению M1 террейн без коллайдеров.

            var chunk = go.AddComponent<Chunk>();
            chunk.Bind(meshFilter, meshRenderer, null, _cfg.ChunkSize);
            if (_terrainMaterial != null) meshRenderer.sharedMaterial = _terrainMaterial;

            _createdChunks++;
            return chunk;
        }

        /// <summary>Создаёт пустой меш; только main thread, в фоне new Mesh() запрещён.</summary>
        private Mesh CreateMesh()
        {
            var mesh = new Mesh
            {
                name = "ChunkMesh",
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32,
                // Стриминг постоянно переписывает один и тот же меш, поэтому буферы помечаются
                // как вершинный и индексный: это обычная цель для динамической геометрии.
                vertexBufferTarget = UnityEngine.GraphicsBuffer.Target.Vertex,
                indexBufferTarget = UnityEngine.GraphicsBuffer.Target.Index,
            };

            _createdMeshes++;
            return mesh;
        }
    }
}
