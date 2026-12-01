using System;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Один чанк мира: данные генерации и принадлежащие ему меш и коллайдер.</summary>
    public class Chunk : MonoBehaviour
    {
        private static readonly ProfilerMarker ApplyMarker = new ProfilerMarker("Chunk.ApplyChunkData");

        [Header("Компоненты")]
        [SerializeField] private MeshFilter _meshFilter;
        [SerializeField] private MeshRenderer _meshRenderer;
        [Tooltip("Опциональный коллайдер террейна, отключён по умолчанию")]
        [SerializeField] private MeshCollider _meshCollider;

        private int _chunkSize;
        private bool _visible;

        /// <summary>Координата чанка в сетке мира.</summary>
        public ChunkCoord Coord { get; private set; }
        /// <summary>Текущее состояние чанка в стриминге.</summary>
        public ChunkState State { get; private set; }
        /// <summary>Данные последней генерации или null после выгрузки.</summary>
        public ChunkData Data { get; private set; }
        /// <summary>Меш чанка, созданный заранее и переиспользуемый пулом.</summary>
        public Mesh Mesh { get; set; }
        /// <summary>Включён ли рендер чанка; флаг хранится, чтобы не дёргать enabled каждый кадр.</summary>
        public bool IsVisible => _visible;

        /// <summary>Привязывает компоненты, созданные пулом, и запоминает размер чанка.</summary>
        public void Bind(MeshFilter meshFilter, MeshRenderer meshRenderer, MeshCollider meshCollider, int chunkSize)
        {
            _meshFilter = meshFilter != null ? meshFilter : throw new ArgumentNullException(nameof(meshFilter));
            _meshRenderer = meshRenderer != null ? meshRenderer : throw new ArgumentNullException(nameof(meshRenderer));
            _meshCollider = meshCollider;
            _chunkSize = chunkSize;
            State = ChunkState.Unloaded;
            _visible = false;
            SetColliderEnabled(false);
        }

        /// <summary>Задаёт координату и переводит чанк в очередь генерации.</summary>
        public void SetCoord(ChunkCoord coord)
        {
            Coord = coord;
            State = ChunkState.Queued;
        }

        /// <summary>Отмечает, что фоновая генерация чанка началась.</summary>
        public void MarkGenerating() => State = ChunkState.Generating;

        /// <summary>Отмечает, что данные готовы и ждут применения по бюджету времени.</summary>
        public void MarkDataReady() => State = ChunkState.DataReady;

        /// <summary>Отмечает, что меш применён, а рендер ещё выключен: чанк лежит в заделе.</summary>
        public void MarkMeshApplied() => State = ChunkState.MeshApplied;

        /// <summary>Отмечает, что фоновая генерация чанка завершилась ошибкой.</summary>
        public void MarkFailed() => State = ChunkState.Failed;

        /// <summary>Применяет готовые данные в main thread: меш, цвета, границы. Рендер остаётся выключенным.</summary>
        public void ApplyChunkData(ChunkData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));

            using (ApplyMarker.Auto())
            {
                NativeMeshData buffers = data.MeshData != null
                    ? data.MeshData
                    : throw new InvalidOperationException("ChunkData без меша: генератор не заполнил MeshData");

                // Mesh создан один раз в пуле, здесь только применяются готовые буферы.
                buffers.ApplyTo(Mesh);
                Mesh.bounds = data.Bounds;

                _meshFilter.sharedMesh = Mesh;
                transform.position = data.Coord.ToWorldOrigin(_chunkSize);

                // Меш применён, но видимость решает UpdateVisibility: чанк в заделе рендер не включает.
                _visible = false;
                _meshRenderer.enabled = false;

                Data = data;
                Coord = data.Coord;
                MarkMeshApplied();
            }
        }

        /// <summary>
        /// Включает или выключает рендер чанка. Только MeshRenderer, без gameObject.SetActive:
        /// деактивация объекта дороже и сбрасывает состояние компонентов.
        /// </summary>
        public void SetVisible(bool visible)
        {
            if (_visible == visible) return;
            _visible = visible;
            _meshRenderer.enabled = visible;
            State = visible ? ChunkState.Visible : ChunkState.MeshApplied;
        }

        /// <summary>Сбрасывает состояние и возвращает чанк в пул; отдаёт ChunkData вызывающему для возврата в пул данных.</summary>
        public ChunkData ReleaseTo(ChunkPool pool)
        {
            if (pool == null) throw new ArgumentNullException(nameof(pool));

            ChunkData data = Data;
            Data = null;
            State = ChunkState.Unloaded;
            _visible = false;
            _meshFilter.sharedMesh = null;
            _meshRenderer.enabled = false;
            SetColliderEnabled(false);
            pool.Return(this);
            return data;
        }

        /// <summary>Включает или выключает коллайдер чанка.</summary>
        public void SetColliderEnabled(bool enabled)
        {
            if (_meshCollider == null) return;
            _meshCollider.enabled = enabled && _meshFilter != null && _meshFilter.sharedMesh != null;
        }
    }
}
