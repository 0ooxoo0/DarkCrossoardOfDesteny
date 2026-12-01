using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Меши, материалы и параметры рендера для записей таблицы префабов.
    /// Индекс записи здесь совпадает с индексом в таблице расстановки, поэтому джоба
    /// возвращает ровно тот индекс, по которому рендер находит меш.
    /// </summary>
    public class VegetationRegistry : System.IDisposable
    {
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<Draw> _draws = new List<Draw>();
        private readonly HashSet<Material> _warnedMaterials = new HashSet<Material>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private readonly List<Renderer> _rendererBuffer = new List<Renderer>();

        /// <summary>Число зарегистрированных записей префабов.</summary>
        public int PrefabCount => _entries.Count;
        /// <summary>Суммарное число вызовов отрисовки по всем префабам.</summary>
        public int TotalDraws => _draws.Count;
        /// <summary>Сколько материалов получили предупреждение об отсутствии instancing.</summary>
        public int InstancingWarnings { get; private set; }
        /// <summary>Сколько копий материалов создано, чтобы включить instancing без правки ассетов.</summary>
        public int InstancingCopies => _ownedMaterials.Count;

        /// <summary>
        /// Регистрирует префаб: берёт меши и материалы самого детального LOD
        /// и создаёт по одной записи отрисовки на каждый подмеш.
        /// </summary>
        public void Register(GameObject prefab, bool castsShadows, bool receiveShadows)
        {
            Entry entry = default;
            entry.Prefab = prefab;
            entry.FirstDraw = _draws.Count;

            if (prefab == null)
            {
                _entries.Add(entry);
                return;
            }

            CollectRenderers(prefab);
            Bounds localBounds = default;
            bool hasBounds = false;

            for (int i = 0; i < _rendererBuffer.Count; i++)
            {
                Renderer renderer = _rendererBuffer[i];
                Mesh mesh = GetMesh(renderer);
                if (mesh == null) continue;

                // Меш берётся из ассета, копии не создаются: инстансинг рисует общий меш,
                // а матрицы приходят массивом.
                Material[] materials = renderer.sharedMaterials;
                int subMeshes = mesh.subMeshCount;
                for (int s = 0; s < subMeshes; s++)
                {
                    Material material = PickMaterial(materials, s, prefab);
                    if (material == null) continue;

                    Draw draw = default;
                    draw.Mesh = mesh;
                    draw.Submesh = s;
                    draw.Source = material;
                    draw.Material = ResolveInstancing(material, prefab);
                    draw.Params = new RenderParams(draw.Material)
                    {
                        worldBounds = new Bounds(Vector3.zero, Vector3.one),
                        shadowCastingMode = castsShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                        receiveShadows = receiveShadows,
                        layer = prefab.layer,
                    };
                    _draws.Add(draw);
                }

                Bounds rendererBounds = renderer.localBounds;
                if (!hasBounds)
                {
                    localBounds = rendererBounds;
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(rendererBounds);
                }
            }

            entry.DrawCount = _draws.Count - entry.FirstDraw;
            entry.LocalBounds = localBounds;
            _entries.Add(entry);
        }

        /// <summary>
        /// Проверяет ИСХОДНЫЙ material.enableInstancing и пишет по одному предупреждению на материал.
        /// Проверяется оригинал, а не рантайм-копия: пользователь должен видеть, что ассет
        /// не поддерживает инстансинг, даже если система обошла это копией.
        /// Возвращает true, если все материалы поддерживают инстансинг с самого начала.
        /// </summary>
        public bool ValidateInstancing()
        {
            bool allSupported = true;

            for (int i = 0; i < _draws.Count; i++)
            {
                Draw draw = _draws[i];
                Material material = draw.Source;
                if (material == null || material.enableInstancing) continue;

                allSupported = false;
                if (!_warnedMaterials.Add(material)) continue;

                InstancingWarnings++;
                Debug.LogWarning("Материал " + material.name + " не поддерживает instancing (префаб " + NameOfDraw(i) + ")");
            }

            return allSupported;
        }

        /// <summary>
        /// Возвращает материал, пригодный для RenderMeshInstanced.
        /// Материалы проекта лежат в паках `Assets/Assets/` и не редактируются, а
        /// RenderMeshInstanced бросает InvalidOperationException при enableInstancing == false,
        /// поэтому для такого материала создаётся рантайм-копия с включённым флагом.
        /// Оригинал остаётся нетронутым, копия уничтожается в Dispose.
        /// </summary>
        private Material ResolveInstancing(Material material, GameObject prefab)
        {
            if (material.enableInstancing) return material;

            var copy = new Material(material)
            {
                name = material.name + " (instancing)",
                enableInstancing = true,
            };

            if (!copy.enableInstancing)
            {
                // Шейдер без варианта INSTANCING_ON: копия не поможет, рисуем оригиналом.
                Debug.LogWarning("VegetationRegistry: шейдер " + material.shader.name + " не поддерживает instancing (префаб " + prefab.name + "); объект рисуется без инстансинга");
                Object.Destroy(copy);
                return material;
            }

            _ownedMaterials.Add(copy);
            return copy;
        }

        /// <summary>Уничтожает созданные рантайм-копии материалов.</summary>
        public void Dispose()
        {
            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null) Object.Destroy(_ownedMaterials[i]);
            }

            _ownedMaterials.Clear();
        }

        /// <summary>Меш вызова отрисовки.</summary>
        public Mesh GetMesh(int drawIndex) => _draws[drawIndex].Mesh;

        /// <summary>Индекс подмеша вызова отрисовки.</summary>
        public int GetSubmesh(int drawIndex) => _draws[drawIndex].Submesh;

        /// <summary>Кэшированные параметры рендера вызова отрисовки; worldBounds задаёт чанк.</summary>
        public RenderParams GetParams(int drawIndex) => _draws[drawIndex].Params;

        /// <summary>Индекс первого вызова отрисовки записи префаба.</summary>
        public int GetFirstDraw(int prefabIndex) => _entries[prefabIndex].FirstDraw;

        /// <summary>Число вызовов отрисовки у записи префаба.</summary>
        public int GetDrawCount(int prefabIndex) => _entries[prefabIndex].DrawCount;

        /// <summary>Локальные границы префаба самого детального LOD, для worldBounds чанка.</summary>
        public Bounds GetLocalBounds(int prefabIndex) => _entries[prefabIndex].LocalBounds;

        /// <summary>Имя префаба записи, которой принадлежит вызов отрисовки.</summary>
        private string NameOfDraw(int drawIndex)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                if (drawIndex >= entry.FirstDraw) return entry.Prefab != null ? entry.Prefab.name : "<без префаба>";
            }

            return "<без префаба>";
        }

        /// <summary>
        /// Собирает визуальные компоненты самого детального LOD префаба.
        /// Вызывается один раз при регистрации префаба, не в кадре, поэтому GetComponent* здесь допустим.
        /// </summary>
        private void CollectRenderers(GameObject prefab)
        {
            _rendererBuffer.Clear();

            LODGroup lodGroup = prefab.GetComponentInChildren<LODGroup>(true);
            if (lodGroup != null)
            {
                LOD[] lods = lodGroup.GetLODs();
                if (lods.Length > 0 && lods[0].renderers != null)
                {
                    for (int i = 0; i < lods[0].renderers.Length; i++)
                    {
                        Renderer renderer = lods[0].renderers[i];
                        if (renderer != null) _rendererBuffer.Add(renderer);
                    }
                }

                if (_rendererBuffer.Count > 0) return;
            }

            MeshRenderer[] renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) _rendererBuffer.Add(renderers[i]);
            }
        }

        /// <summary>Меш рендерера; у SkinnedMeshRenderer берётся его общий меш, скины не поддерживаются.</summary>
        private static Mesh GetMesh(Renderer renderer)
        {
            if (renderer is MeshRenderer meshRenderer)
            {
                MeshFilter filter = meshRenderer.GetComponent<MeshFilter>();
                return filter != null ? filter.sharedMesh : null;
            }

            if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
            return null;
        }

        /// <summary>
        /// Материал подмеша; если материалов меньше, чем подмешей, берётся последний
        /// и один раз пишется предупреждение — иначе подмеш молча остался бы невидимым.
        /// </summary>
        private static Material PickMaterial(Material[] materials, int submesh, GameObject prefab)
        {
            if (materials == null || materials.Length == 0) return null;
            if (submesh < materials.Length) return materials[submesh];

            Debug.LogWarning("VegetationRegistry: у префаба " + prefab.name + " подмешей больше, чем материалов; подмеш " + submesh + " рисуется последним материалом");
            return materials[materials.Length - 1];
        }

        /// <summary>Запись префаба: границы, диапазон вызовов отрисовки в общем списке.</summary>
        private struct Entry
        {
            /// <summary>Исходный префаб, только для сообщений в консоль.</summary>
            public GameObject Prefab;
            /// <summary>Индекс первого вызова отрисовки в общем списке.</summary>
            public int FirstDraw;
            /// <summary>Число вызовов отрисовки у записи.</summary>
            public int DrawCount;
            /// <summary>Локальные границы меша, для расчёта worldBounds.</summary>
            public Bounds LocalBounds;
        }

        /// <summary>Один вызов отрисовки: меш, подмеш, материал и кэш параметров рендера.</summary>
        private struct Draw
        {
            /// <summary>Меш, общий для всех экземпляров записи.</summary>
            public Mesh Mesh;
            /// <summary>Индекс подмеша в меше.</summary>
            public int Submesh;
            /// <summary>Материал ассета; нужен только для проверки enableInstancing.</summary>
            public Material Source;
            /// <summary>Материал для рендера: ассетный либо рантайм-копия с instancing.</summary>
            public Material Material;
            /// <summary>Параметры рендера; worldBounds подменяется на границы чанка.</summary>
            public RenderParams Params;
        }
    }
}
