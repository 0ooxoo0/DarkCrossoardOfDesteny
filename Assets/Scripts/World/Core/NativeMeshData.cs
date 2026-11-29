using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Вершинный формат террейна и дорог: позиция, нормаль, цвет, UV.
    /// ПОРЯДОК ПОЛЕЙ ОБЯЗАН БЫТЬ ИМЕННО ТАКИМ: MeshData раскладывает атрибуты в порядке
    /// значений enum <see cref="VertexAttribute"/> (Position, Normal, Tangent, Color, TexCoord0),
    /// а не в порядке переданных дескрипторов. Проверено на живом Unity: дескрипторы,
    /// объявленные в обратном порядке, всё равно дают смещения 0 / 12 / 24 / 28.
    /// Перестановка полей молча ломает UV и цвета, поэтому менять порядок нельзя.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Vertex
    {
        /// <summary>Позиция вершины в локальных координатах чанка; смещение 0.</summary>
        public float3 Position;
        /// <summary>Нормаль грани, посчитанная вручную; смещение 12.</summary>
        public float3 Normal;
        /// <summary>Цвет вершины из весов биомов; смещение 24.</summary>
        public Color32 Color;
        /// <summary>UV в мировых координатах; смещение 28.</summary>
        public float2 Uv;
    }

    /// <summary>
    /// Владелец нативных буферов меша: выделяет <see cref="Mesh.MeshData"/> в фоне,
    /// отдаёт типизированные представления и освобождает память.
    /// Все атрибуты лежат в одном потоке (stream 0), поэтому цвета — часть <see cref="Vertex"/>.
    /// </summary>
    public sealed class NativeMeshData : IDisposable
    {
        /// <summary>Размер одной вершины в байтах: float3 + float3 + Color32 + float2.</summary>
        public const int VertexStride = 36;

        /// <summary>Наибольшее число индексов, помещающееся в UInt16.</summary>
        public const int MaxUInt16Indices = 65535;

        /// <summary>
        /// Паттерн последовательных индексов 0..N-1, общий для всех чанков одного размера.
        /// При faceted-генерации вершины не шарятся, поэтому паттерн зависит только от размера чанка,
        /// и пересчитывать его на каждый чанк незачем — он копируется в буфер.
        /// </summary>
        private static ushort[] _sequentialUInt16;

        /// <summary>
        /// Возвращает общий паттерн последовательных индексов для meshVertexCount вершин.
        /// При vertexCount > 65535 вернуть UInt16-паттерн нельзя — тогда возвращается null,
        /// и вызывающий заполняет индексы напрямую как int.
        /// </summary>
        public static ushort[] GetSequentialUInt16Indices(int meshVertexCount)
        {
            if (meshVertexCount > MaxUInt16Indices) return null;
            ushort[] pattern = _sequentialUInt16;
            if (pattern != null && pattern.Length == meshVertexCount) return pattern;

            pattern = new ushort[meshVertexCount];
            for (int i = 0; i < meshVertexCount; i++) pattern[i] = (ushort)i;
            _sequentialUInt16 = pattern;
            return pattern;
        }

        /// <summary>
        /// Схема вершинного буфера, одинаковая для террейна и дорог.
        /// Порядок дескрипторов не важен (Unity сортирует их по enum сам), но для читаемости
        /// он совпадает с порядком полей <see cref="Vertex"/>.
        /// </summary>
        private static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3, 0),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4, 0),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2, 0),
        };

        /// <summary>Дескрипторы вершинных атрибутов для MeshData.</summary>
        public static VertexAttributeDescriptor[] VertexLayout => Layout;

        /// <summary>Хендл аллокации MeshData, потребляется ApplyAndDisposeWritableMeshData.</summary>
        public Mesh.MeshDataArray Handles { get; private set; }
        /// <summary>Данные меша для заполнения из фонового потока.</summary>
        public Mesh.MeshData Data { get; private set; }
        /// <summary>Вершины меша, запись только из потока-владельца.</summary>
        public NativeArray<Vertex> Vertices { get; private set; }
        /// <summary>Формат индексного буфера, выбранный под число индексов.</summary>
        public IndexFormat IndexFormat { get; private set; }
        /// <summary>Число вершин в буфере.</summary>
        public int VertexCount { get; private set; }
        /// <summary>Число индексов в буфере.</summary>
        public int IndexCount { get; private set; }

        private bool _handlesAlive;

        private NativeMeshData() { }

        /// <summary>
        /// Выделяет нативные буферы под меш с заданным числом вершин и индексов.
        /// ВЫЗЫВАТЬ ТОЛЬКО ИЗ MAIN THREAD: Mesh.AllocateWritableMeshData из фонового потока
        /// бросает "CreateNewMeshDatas can only be called from the main thread" (проверено на живом Unity).
        /// Сама аллокация стоит около 0.003 мс, а заполнение вершин можно и нужно делать в фоне.
        /// </summary>
        public static NativeMeshData Allocate(int vertexCount, int indexCount)
        {
            if (vertexCount <= 0) throw new ArgumentOutOfRangeException(nameof(vertexCount));
            if (indexCount <= 0) throw new ArgumentOutOfRangeException(nameof(indexCount));

            var result = new NativeMeshData
            {
                Handles = Mesh.AllocateWritableMeshData(1),
                VertexCount = vertexCount,
                IndexCount = indexCount,
                _handlesAlive = true,
            };

            result.Data = result.Handles[0];
            // MeshData — структура-обёртка над указателем, поэтому её нельзя менять через свойство:
            // правки идут в локальную копию, а нативные вызовы внутри работают по тому же указателю.
            Mesh.MeshData data = result.Data;
            // Сабмеш объявляется до SetSubMesh: у свежего MeshData их ноль, и вызов упал бы
            // с "Invalid submesh index - got 0, should be [0,0)".
            data.subMeshCount = 1;
            data.SetVertexBufferParams(vertexCount, Layout);
            // UInt16 вдвое экономит память (49 КБ вместо 98 КБ на чанк при 24 576 индексах).
            // Террейн 64×64 в лимит 65 535 укладывается; больший чанк автоматически уходит на UInt32.
            result.IndexFormat = indexCount <= MaxUInt16Indices ? IndexFormat.UInt16 : IndexFormat.UInt32;
            data.SetIndexBufferParams(indexCount, result.IndexFormat);
            result.Data = data;
            result.Vertices = data.GetVertexData<Vertex>(0);
            return result;
        }

        /// <summary>Объявляет единственный сабмеш с треугольниками на весь буфер индексов.</summary>
        public void SetSingleSubMesh()
        {
            // Границы сабмеша не задаются: Unity пересчитывает их из вершин при применении,
            // а итоговые bounds меша выставляет Chunk.ApplyChunkData из ChunkData.Bounds.
            var desc = new SubMeshDescriptor(0, IndexCount, MeshTopology.Triangles)
            {
                baseVertex = 0,
                firstVertex = 0,
                vertexCount = VertexCount,
            };
            Data.SetSubMesh(0, desc, MeshUpdateFlags.Default);
        }

        /// <summary>
        /// Заполняет индексный буфер паттерном 0..N-1; вызывается из фонового потока.
        /// Формат берётся из <see cref="IndexFormat"/>: UInt16 экономит память на чанках
        /// обычного размера, UInt32 страхует чанки крупнее 65 535 вершин.
        /// </summary>
        public void FillSequentialIndices()
        {
            if (IndexFormat == IndexFormat.UInt16)
            {
                ushort[] pattern = GetSequentialUInt16Indices(IndexCount);
                if (pattern != null)
                {
                    Data.GetIndexData<ushort>().CopyFrom(pattern);
                    return;
                }
            }

            NativeArray<int> indices = Data.GetIndexData<int>();
            for (int i = 0; i < indices.Length; i++) indices[i] = i;
        }

        /// <summary>
        /// Применяет буферы к мешу и потребляет аллокацию; вызывать только в main thread.
        /// После вызова <see cref="Dispose"/> безопасен и ничего не делает.
        /// </summary>
        public void ApplyTo(Mesh mesh)
        {
            if (mesh == null) throw new ArgumentNullException(nameof(mesh));
            if (!_handlesAlive) throw new InvalidOperationException("Буферы уже применены или освобождены");

            _handlesAlive = false;
            // DontRecalculateBounds: bounds уже посчитаны в ChunkData.Bounds, и RecalculateBounds
            // на 24 576 вершинах — лишний проход по всей геометрии в main thread.
            Mesh.ApplyAndDisposeWritableMeshData(Handles, mesh, MeshUpdateFlags.DontRecalculateBounds);
            Handles = default;
            Data = default;
            Vertices = default;
        }

        /// <summary>Освобождает нативную аллокацию, если она ещё не была потреблена применением меша.</summary>
        public void Dispose()
        {
            if (!_handlesAlive) return;

            _handlesAlive = false;
            Handles.Dispose();
            Handles = default;
            Data = default;
            Vertices = default;
        }
    }
}
