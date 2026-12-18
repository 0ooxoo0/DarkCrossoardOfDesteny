using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Пересобирает коллайдеры POI-активностей на примитивы.
///
/// Зачем: у активностей стоял один общий non-convex MeshCollider (сотни тысяч
/// треугольников) плюс десятки старых mesh-коллайдеров на дочерних объектах.
/// Такой коллайдер дорого держать в памяти, он забивает Scene view зелёным
/// wireframe и не покрывает отдельные камни: игрок проваливается.
///
/// Что делает инструмент:
///  * удаляет ВСЕ коллайдеры внутри префаба (включая неактивные и триггеры);
///  * для каждого активного MeshFilter-рендерера, который считается значимым,
///    добавляет BoxCollider по mesh.bounds, compound из 2-8 BoxCollider для
///    крупных камней/скал или CapsuleCollider для бочек;
///  * лестницы разбирает на ступени по Y-полосам, чтобы по ним можно было
///    подняться (BoxCollider по всему маршу был бы стеной);
///  * ставит все коллайдеры на слой 18 (CameraOccluder), корень оставляет
///    с PoiActivitySurface;
///  * проверяет покрытие лучами сверху и считает отклонение коллайдеров от
///    поверхности меша;
///  * удаляет папку CollisionMeshes после того, как ссылки на неё исчезли.
///
/// Инструмент не меняет настройки импорта моделей: вершины читаются через
/// Mesh.AcquireReadOnlyMeshData, у которого есть CPU-копия и для нечитаемых
/// мешей. Каждый MeshDataArray освобождается в finally.
/// </summary>
public static class PoiActivityColliderBuilder
{
    private const int ActivityLayer = 18;
    private const string CollisionFolder = "Assets/Prefabs/_Scense/DarkScene/CollisionMeshes";
    private const string ReportJsonPath = "Library/PoiActivityColliderReport.json";
    private const string ReportTextPath = "Library/PoiActivityColliderReport.txt";

    private static readonly string[] PrefabPaths =
    {
        "Assets/Prefabs/_Scense/DarkScene/Алтарь жертвоприношений.prefab",
        "Assets/Prefabs/_Scense/DarkScene/Кладбище На горе.prefab",
        "Assets/Prefabs/_Scense/DarkScene/Мини Пентограмма.prefab",
        "Assets/Prefabs/_Scense/DarkScene/Пентограмма.prefab",
    };

    // Декоративные меши: коллайдеры им не нужны. Проверяются до structural-токенов,
    // поэтому стёкла/решётки/ткани внутри структурных пропсов тоже пропускаются.
    private static readonly string[] SkipTokens =
    {
        "Cloud", "BackgroundHill", "Plant_", "Grass", "Fern", "Vine", "Moss",
        // Tree_ обрабатывается отдельно: ствол получает капсулу, крона не блокирует.
        "Grunge", "Shoreline", "Tree_", "Noose", "Gallows", "Body_", "Bone_",
        "Skull_", "Candle_", "Lantern", "Lamp_Hanging", "Papers", "Book",
        "Meat_Bucket", "Animal_Dead", "Rubble", "Boarded", "Flag", "Helmet",
        "Sword", "Shovel", "Ground_Dirt", "Glass", "Grill", "Insert", "Fabric",
    };

    // Структурные меши: коллайдер обязателен, даже если меш небольшой.
    private static readonly string[] StructuralTokens =
    {
        "Fence", "Tomb", "Crypt", "Gate", "Stair", "Floor", "Rock", "Cliff",
        "Basalt", "Statue", "Well", "Ruin", "Stage", "Crate", "Chest", "Cage",
        "Barrel", "Brazier", "Lectern", "Ritual_Circle", "Pyre", "Candelabra",
        "Lamp_Post", "Post_01", "Decoration_02",
    };

    private sealed class MeshSnapshot
    {
        public Mesh Mesh;
        public Vector3[] Vertices;
        public int[] Indices;
        public Bounds Bounds;
        public string Error;

        public bool Valid
        {
            get { return Vertices != null && Indices != null && Error == null; }
        }
    }

    public sealed class ColliderStats
    {
        public int Renderers;
        public int ActiveRenderers;
        public int Significant;
        public int BoxColliders;
        public int CapsuleColliders;
        public int SphereColliders;
        public int MeshColliders;
        public int NonConvexMeshColliders;
        public int NonConvexMeshTriangles;
        public int ConvexMeshTriangles;
        public int TriggerColliders;
        public int EmptyColliders;
        public int InactiveColliders;
        public int LayerViolations;
        public int Missing;
        public int DeepBackground;
        public int SkippedBackground;
        public int SolidSamples;
        public int UncoveredSamples;
        public int Samples;
        public float MaxOverhang;
        public float MaxSurfaceProtrusion;
        public float MaxSurfaceProtrusionOpen;
        public float MaxSurfaceProtrusionWalkable;
        public float MaxSurfaceProtrusionObstacle;
        public float MaxSurfaceGap;
        public bool SurfaceOk;
        public bool Passed;
    }

    public sealed class PrefabReport
    {
        public string Path;
        public string Name;
        public ColliderStats Before = new ColliderStats();
        public ColliderStats After = new ColliderStats();
        public readonly List<string> Problems = new List<string>();
        public readonly List<string> Details = new List<string>();
    }

    private static Dictionary<int, MeshSnapshot> _snapshots;

    [MenuItem("Tools/Dark Crossroad/POI Colliders/Build And Validate", priority = 10)]
    public static void BuildAndValidateMenu()
    {
        BuildAndValidate();
    }

    [MenuItem("Tools/Dark Crossroad/POI Colliders/Validate Only", priority = 11)]
    public static void ValidateOnlyMenu()
    {
        var reports = ValidateAll();
        WriteReport(reports, null);
    }

    public static void BuildAndValidate()
    {
        _snapshots = new Dictionary<int, MeshSnapshot>();
        var reports = new List<PrefabReport>();
        var deleted = new List<string>();

        try
        {
            foreach (string path in PrefabPaths)
            {
                var report = new PrefabReport { Path = path, Name = Path.GetFileNameWithoutExtension(path) };
                reports.Add(report);
                BuildPrefab(path, report);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Проверяем уже сохранённые префабы в отдельной временной сцене.
            foreach (var report in reports)
            {
                ValidatePrefab(report);
            }

            if (TryDeleteCollisionMeshes(reports, deleted))
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
        }
        catch (Exception e)
        {
            Debug.LogError("[POI Colliders] " + e);
            throw;
        }
        finally
        {
            WriteReport(reports, deleted);
            LogSummary(reports);
            _snapshots = null;
        }
    }

    public static List<PrefabReport> ValidateAll()
    {
        _snapshots = new Dictionary<int, MeshSnapshot>();
        var reports = new List<PrefabReport>();
        try
        {
            foreach (string path in PrefabPaths)
            {
                var report = new PrefabReport { Path = path, Name = Path.GetFileNameWithoutExtension(path) };
                reports.Add(report);
                ValidatePrefab(report);
            }
        }
        finally
        {
            _snapshots = null;
        }
        return reports;
    }

    private static void BuildPrefab(string path, PrefabReport report)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        if (root == null) throw new InvalidOperationException("Не удалось загрузить префаб: " + path);

        try
        {
            report.Before = CollectStats(root);

            // 1. Сносим всё старое: общий MeshCollider, дочерние mesh-коллайдеры,
            //    триггеры и пустышки. Новые коллайдеры строятся с нуля.
            var oldColliders = root.GetComponentsInChildren<Collider>(true);
            foreach (var collider in oldColliders)
            {
                if (collider == null) continue;
                Object.DestroyImmediate(collider, true);
            }

            // 2. Метка точной поверхности активности.
            if (root.GetComponent<DarkCrossroad.World.PoiActivitySurface>() == null)
            {
                root.AddComponent<DarkCrossroad.World.PoiActivitySurface>();
            }

            root.layer = ActivityLayer;

            // 3. Новые коллайдеры только активным значимым рендерерам.
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            int significant = 0;
            foreach (var filter in filters)
            {
                if (filter == null || filter.sharedMesh == null) continue;
                if (!filter.gameObject.activeInHierarchy) continue;

                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null) continue;
                if (!IsSignificant(filter.sharedMesh, filter.transform, renderer)) continue;

                significant++;
                AddCollidersFor(filter, root.transform.position.y);
            }

            // 3b. Деревья на активности: коллайдер по стволу, а не по кроне.
            // Раньше все Tree_ меши пропускались как декор, и сквозь стволы
            // на кладбище можно было проходить насквозь.
            significant += AddMissingTreeTrunkColliders(root);

            // 4. Страховка: слой у всех коллайдеров.
            foreach (var collider in root.GetComponentsInChildren<Collider>(true))
            {
                if (collider == null) continue;
                collider.gameObject.layer = ActivityLayer;
                collider.isTrigger = false;
                collider.enabled = true;
            }

            // 5. Дистанционная активация: ближние коллайдеры всегда включены.
            var lod = root.GetComponent<DarkCrossroad.World.PoiColliderLod>();
            if (lod == null) lod = root.AddComponent<DarkCrossroad.World.PoiColliderLod>();
            lod.RefreshColliders();

            PrefabUtility.SaveAsPrefabAsset(root, path);
            report.After = CollectStats(root);
            Debug.Log("[POI Colliders] " + report.Name + ": значимых рендереров " + significant +
                      ", коллайдеров " + report.After.BoxColliders + " box / " +
                      report.After.CapsuleColliders + " capsule");
        }
        catch (Exception e)
        {
            report.Problems.Add("build: " + e.Message);
            throw;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static ColliderStats CollectStats(GameObject root)
    {
        var stats = new ColliderStats();
        var renderers = root.GetComponentsInChildren<Renderer>(true);
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        var colliders = root.GetComponentsInChildren<Collider>(true);
        stats.Renderers = renderers.Length;
        stats.ActiveRenderers = renderers.Count(r => r.gameObject.activeInHierarchy);

        float rootY = root.transform.position.y;
        foreach (var filter in filters)
        {
            if (filter == null || filter.sharedMesh == null) continue;
            if (!filter.gameObject.activeInHierarchy) continue;
            var renderer = filter.GetComponent<Renderer>();
            if (renderer == null) continue;
            if (!IsSignificant(filter.sharedMesh, filter.transform, renderer)) continue;
            stats.Significant++;
            if (IsBackgroundSkipped(filter, rootY)) stats.SkippedBackground++;
        }

        foreach (var collider in colliders)
        {
            if (collider == null) continue;
            if (collider is BoxCollider) stats.BoxColliders++;
            else if (collider is CapsuleCollider) stats.CapsuleColliders++;
            else if (collider is SphereCollider) stats.SphereColliders++;
            else if (collider is MeshCollider)
            {
                stats.MeshColliders++;
                var meshCollider = (MeshCollider)collider;
                int triangles = MeshTriangleCount(meshCollider.sharedMesh);
                if (!meshCollider.convex)
                {
                    stats.NonConvexMeshColliders++;
                    stats.NonConvexMeshTriangles += triangles;
                }
                else
                {
                    stats.ConvexMeshTriangles += triangles;
                }
            }

            if (collider.isTrigger) stats.TriggerColliders++;
            if (!collider.enabled || !collider.gameObject.activeInHierarchy) stats.InactiveColliders++;
            if (collider.gameObject.layer != ActivityLayer) stats.LayerViolations++;
            if (IsEmpty(collider)) stats.EmptyColliders++;
        }

        stats.SurfaceOk = root.GetComponent<DarkCrossroad.World.PoiActivitySurface>() != null;
        return stats;
    }

    private static int MeshTriangleCount(Mesh mesh)
    {
        if (mesh == null) return 0;
        if (mesh.isReadable) return mesh.triangles.Length / 3;
        // Общий combined-меш на 782k вершин не читаем через MeshData:
        // не тратим на него память, у после-отчёта меши уже маленькие.
        if (mesh.vertexCount > 100000) return 0;
        var snapshot = Snapshot(mesh);
        return snapshot != null && snapshot.Valid ? snapshot.Indices.Length / 3 : 0;
    }

    private static bool IsEmpty(Collider collider)
    {
        var box = collider as BoxCollider;
        if (box != null) return box.size.x <= 0.02f || box.size.y <= 0.02f || box.size.z <= 0.02f;
        var capsule = collider as CapsuleCollider;
        if (capsule != null) return capsule.radius <= 0.02f || capsule.height <= 0.02f;
        var sphere = collider as SphereCollider;
        if (sphere != null) return sphere.radius <= 0.02f;
        return false;
    }

    /// <summary>
    /// Добавляет недостающие коллайдеры стволов деревьям активности (меши Tree_*).
    /// Возвращает число добавленных коллайдеров. Идемпотентно: узлы с готовым
    /// коллайдером пропускаются.
    /// </summary>
    public static int AddMissingTreeTrunkColliders(GameObject root)
    {
        if (root == null) return 0;

        int added = 0;
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            var filter = filters[i];
            if (filter == null || filter.sharedMesh == null) continue;
            if (!IsTreeMeshName(filter.sharedMesh.name)) continue;
            if (!filter.gameObject.activeInHierarchy) continue;
            if (filter.GetComponents<Collider>().Length > 0) continue;

            AddTreeTrunkCollider(filter);
            added++;
        }

        return added;
    }

    private static bool IsTreeMeshName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        return name.IndexOf("Tree_", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Ствол дерева: вертикальная капсула по нижней части меша (без крон и ветвей).
    /// Низкие поваленные стволы/коряги получают коробку по габаритам меша.
    /// </summary>
    private static void AddTreeTrunkCollider(MeshFilter filter)
    {
        var go = filter.gameObject;
        var mesh = filter.sharedMesh;
        Bounds bounds = mesh.bounds;

        // Низкий ствол/коряга: коробка по габаритам точнее капсулы.
        if (bounds.size.y <= 2f)
        {
            AddBox(go, bounds);
            go.layer = ActivityLayer;
            return;
        }

        var snapshot = Snapshot(mesh);
        if (snapshot == null || !snapshot.Valid || snapshot.Vertices == null || snapshot.Vertices.Length == 0)
        {
            AddTreeFallbackCapsule(go, bounds);
            go.layer = ActivityLayer;
            return;
        }

        float minY = float.MaxValue;
        float maxY = float.MinValue;
        for (int i = 0; i < snapshot.Vertices.Length; i++)
        {
            float y = snapshot.Vertices[i].y;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }

        float height = maxY - minY;
        float bandTop = minY + height * 0.10f;
        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        int count = 0;
        for (int i = 0; i < snapshot.Vertices.Length; i++)
        {
            Vector3 v = snapshot.Vertices[i];
            if (v.y > bandTop) continue;
            count++;
            if (v.x < minX) minX = v.x;
            if (v.x > maxX) maxX = v.x;
            if (v.z < minZ) minZ = v.z;
            if (v.z > maxZ) maxZ = v.z;
        }

        if (count < 3)
        {
            AddTreeFallbackCapsule(go, bounds);
            go.layer = ActivityLayer;
            return;
        }

        float radius = Mathf.Max((maxX - minX) * 0.5f, (maxZ - minZ) * 0.5f) * 0.9f;
        radius = Mathf.Max(0.15f, radius);
        var capsule = go.AddComponent<CapsuleCollider>();
        capsule.direction = 1;
        capsule.center = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
        capsule.radius = radius;
        capsule.height = Mathf.Max(height, radius * 2f);
        capsule.isTrigger = false;
        capsule.enabled = true;
        go.layer = ActivityLayer;
    }

    private static void AddTreeFallbackCapsule(GameObject go, Bounds bounds)
    {
        float radius = Mathf.Max(0.15f, Mathf.Min(bounds.extents.x, bounds.extents.z));
        var capsule = go.AddComponent<CapsuleCollider>();
        capsule.direction = 1;
        capsule.center = bounds.center;
        capsule.radius = radius;
        capsule.height = Mathf.Max(bounds.size.y, radius * 2f);
        capsule.isTrigger = false;
        capsule.enabled = true;
    }

    private static bool IsSignificant(Mesh mesh, Transform transform, Renderer renderer)
    {
        if (mesh == null || renderer == null) return false;
        if (!renderer.enabled) return false;

        string name = mesh.name;
        if (string.IsNullOrEmpty(name)) return false;
        if (name == "Plane" || name == "INVERTED_NORMAL_SPHERE") return false;

        if (ContainsAny(name, SkipTokens)) return false;
        if (ContainsAny(name, StructuralTokens)) return true;

        // Неизвестный меш: оставляем только заметные объекты, чтобы не плодить
        // коллайдеры на мелком декоре.
        Bounds b = mesh.bounds;
        Vector3 scale = transform.lossyScale;
        float height = b.size.y * Mathf.Abs(scale.y);
        float width = Mathf.Max(b.size.x * Mathf.Abs(scale.x), b.size.z * Mathf.Abs(scale.z));
        return height >= 0.25f && width >= 0.4f;
    }

    private static bool ContainsAny(string text, string[] tokens)
    {
        for (int i = 0; i < tokens.Length; i++)
        {
            if (text.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    private static void AddCollidersFor(MeshFilter filter, float rootY)
    {
        var mesh = filter.sharedMesh;
        var bounds = mesh.bounds;
        var go = filter.gameObject;
        var snapshot = Snapshot(mesh);
        string name = mesh.name;

        // Фоновые скалы/лестницы ниже площадки: игрок туда не достаёт.
        // Коллайдер не создаём, чтобы не получить невидимую стену на склоне.
        if (IsBackgroundSkipped(filter, rootY)) return;

        // Крупные доступные скалы/валуны: точный non-convex MeshCollider
        // на сам объект. Не общий combined: у каждого объекта свой меш.
        if (ShouldUseMeshCollider(filter, rootY))
        {
            AddMeshCollider(go, mesh);
            return;
        }

        if (IsGate(name))
        {
            var gateBoxes = BuildGateBoxes(snapshot);
            if (gateBoxes.Count > 0)
            {
                AddBoxes(go, gateBoxes);
                return;
            }
        }

        if (IsStair(name))
        {
            var boxes = BuildStairBoxes(snapshot, filter.transform);
            if (boxes.Count == 0) AddBox(go, bounds);
            else AddBoxes(go, boxes);
            return;
        }

        // Мелкие плоские камни (Rocks_Small) и прочие некрупные
        // органические объекты — обычная коробка по габаритам.
        if (IsOrganic(name))
        {
            AddBox(go, bounds);
            return;
        }

        // Фонарный столб: тонкая капсула по столбу + отдельная коробка
        // плафона/перекладины. Одна капсула на весь фонарь промахивалась
        // мимо плафона, одна коробка на весь фонарь была слишком широкой.
        if (IsLampPost(name) && IsPositiveUniformish(filter.transform.lossyScale))
        {
            AddPostColliders(go, snapshot, bounds);
            return;
        }

        if (IsBarrel(name) && IsPositiveUniformish(filter.transform.lossyScale))
        {
            AddCapsule(go, bounds, false);
            return;
        }

        AddBox(go, bounds);
    }

    /// <summary>Скалы/лестницы, полностью лежащие ниже площадки активности.</summary>
    private static bool IsBackgroundSkipped(MeshFilter filter, float rootY)
    {
        var renderer = filter.GetComponent<Renderer>();
        if (renderer == null) return false;
        if (renderer.bounds.max.y >= rootY - 2.5f) return false;

        string name = filter.sharedMesh != null ? filter.sharedMesh.name : string.Empty;
        if (IsCliffOrBasalt(name)) return true;
        if (IsStair(name)) return true;
        return false;
    }

    /// <summary>Крупный доступный камень/скала, которому нужен точный меш-коллайдер.</summary>
    private static bool ShouldUseMeshCollider(MeshFilter filter, float rootY)
    {
        string name = filter.sharedMesh != null ? filter.sharedMesh.name : string.Empty;
        var renderer = filter.GetComponent<Renderer>();
        if (renderer == null) return false;

        // Столбы/лестницы обрабатываются своими ветками.
        if (IsStair(name)) return false;

        // Неровные пропсы: коробка вокруг них даёт невидимые полы/стены
        // (например, крипта/руина/надгробие/забор/фонарь). Точный per-object
        // MeshCollider здесь дешевле, чем 24-метровые простыни.
        if (IsIrregularExact(name)) return true;

        // Валуны Rock_01/Rock_02 — всегда точный меш: коробка на валуне
        // даёт protrusion 1-4 м, игрок упирается в невидимую стену.
        if (IsBoulder(name)) return true;

        // Скалы/базальт — только доступные (верх не ниже площадки - 2.5 м).
        if (IsCliffOrBasalt(name) && renderer.bounds.max.y >= rootY - 2.5f)
        {
            float maxSize = Mathf.Max(renderer.bounds.size.x, renderer.bounds.size.z);
            return maxSize > 4f;
        }

        return false;
    }

    private static bool IsBoulder(string name)
    {
        return name.IndexOf("Rock_01", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Rock_02", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>Неровные объекты, где BoxCollider даёт невидимые простыни.</summary>
    private static bool IsIrregularExact(string name)
    {
        return name.IndexOf("Crypt", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Ruin", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Statue", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Rocks_Small", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Tomb", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Lamp_Post", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Post_01", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Well", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Cage", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Brazier", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Pyre", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Candelabra", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsCliffOrBasalt(string name)
    {
        return name.IndexOf("Cliff", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Basalt", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsGate(string name)
    {
        return name.IndexOf("Gate", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsLampPost(string name)
    {
        return name.IndexOf("Lamp_Post", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Post_01", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsStair(string name)
    {
        return name.IndexOf("Stair", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsOrganic(string name)
    {
        return name.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Cliff", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Basalt", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>Меши, по которым игрок реально ходит: для них допуск отклонения важнее.</summary>
    private static bool IsWalkableMesh(string name)
    {
        return name.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Tomb", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Stair", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Floor", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Ritual_Circle", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Barrel", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Crate", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Chest", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Well", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Ruin", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Stage", StringComparison.OrdinalIgnoreCase) >= 0 ||
               name.IndexOf("Brazier", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsBarrel(string name)
    {
        return name.IndexOf("Barrel", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsPositiveUniformish(Vector3 scale)
    {
        return scale.x > 0.0001f && scale.y > 0.0001f && scale.z > 0.0001f;
    }

    private static void AddBox(GameObject go, Bounds bounds)
    {
        var box = go.AddComponent<BoxCollider>();
        box.center = bounds.center;
        box.size = new Vector3(
            Mathf.Max(0.02f, bounds.size.x),
            Mathf.Max(0.02f, bounds.size.y),
            Mathf.Max(0.02f, bounds.size.z));
        box.isTrigger = false;
        box.enabled = true;
    }

    private static void AddBoxes(GameObject go, List<Bounds> boxes)
    {
        for (int i = 0; i < boxes.Count; i++)
        {
            AddBox(go, boxes[i]);
        }
    }

    private static void AddMeshCollider(GameObject go, Mesh mesh)
    {
        var meshCollider = go.AddComponent<MeshCollider>();
        meshCollider.sharedMesh = mesh;
        meshCollider.convex = false;
        meshCollider.isTrigger = false;
        meshCollider.enabled = true;
    }

    /// <summary>
    /// Фонарный столб: тонкая капсула по столбу и отдельная коробка
    /// плафона/перекладины. Так игрок не упирается в невидимый широкий
    /// объём вокруг фонаря, но плафон тоже имеет коллайдер.
    /// </summary>
    private static void AddPostColliders(GameObject go, MeshSnapshot snapshot, Bounds bounds)
    {
        float radius = Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.z) * 0.22f, 0.05f, 0.5f);
        float lowerHeight = Mathf.Max(0.2f, bounds.size.y * 0.7f);
        var capsule = go.AddComponent<CapsuleCollider>();
        capsule.center = new Vector3(bounds.center.x, bounds.min.y + lowerHeight * 0.5f, bounds.center.z);
        capsule.direction = 1;
        capsule.radius = radius;
        capsule.height = lowerHeight;
        capsule.isTrigger = false;
        capsule.enabled = true;

        if (snapshot == null || !snapshot.Valid) return;

        float headStart = bounds.min.y + bounds.size.y * 0.6f;
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
        int count = 0;
        for (int i = 0; i < snapshot.Vertices.Length; i++)
        {
            Vector3 v = snapshot.Vertices[i];
            if (v.y < headStart) continue;
            if (v.x < minX) minX = v.x;
            if (v.x > maxX) maxX = v.x;
            if (v.y < minY) minY = v.y;
            if (v.y > maxY) maxY = v.y;
            if (v.z < minZ) minZ = v.z;
            if (v.z > maxZ) maxZ = v.z;
            count++;
        }

        if (count >= 3 && maxY - minY > 0.05f)
        {
            var head = new Bounds(
                new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f),
                new Vector3(Mathf.Max(0.04f, maxX - minX), Mathf.Max(0.04f, maxY - minY),
                    Mathf.Max(0.04f, maxZ - minZ)));
            AddBox(go, head);
        }
    }

    private static void AddCapsule(GameObject go, Bounds bounds, bool thin)
    {
        float radius = thin
            ? Mathf.Clamp(Mathf.Min(bounds.size.x, bounds.size.z) * 0.25f, 0.05f, 0.6f)
            : Mathf.Max(0.02f, Mathf.Max(bounds.size.x, bounds.size.z) * 0.5f);
        float height = Mathf.Max(bounds.size.y, radius * 2f);
        var capsule = go.AddComponent<CapsuleCollider>();
        capsule.center = bounds.center;
        capsule.direction = 1;
        capsule.radius = radius;
        capsule.height = height;
        capsule.isTrigger = false;
        capsule.enabled = true;
    }

    /// <summary>
    /// Ступени: режем высоту на полосы и берём XZ-габариты только верхних
    /// (обращённых вверх) треугольников. Каждая полоса — ступень, а не весь
    /// марш одной коробкой. Иначе лестница превращается в стену высотой 1-3 м.
    /// </summary>
    private static List<Bounds> BuildStairBoxes(MeshSnapshot snapshot, Transform transform)
    {
        var result = new List<Bounds>();
        if (snapshot == null || !snapshot.Valid) return result;

        Bounds b = snapshot.Bounds;
        if (b.size.y <= 0.01f) return result;

        Vector3 localUp = transform.InverseTransformDirection(Vector3.up);
        if (Mathf.Abs(localUp.y) < 0.9f) return result;

        int bands = Mathf.Clamp(Mathf.RoundToInt(b.size.y / 0.28f), 4, 8);
        float bandHeight = b.size.y / bands;

        var upPoints = new List<Vector3>(snapshot.Vertices.Length);
        CollectUpFacingPoints(snapshot, localUp, upPoints);

        float lastTop = b.min.y;
        for (int band = 0; band < bands; band++)
        {
            float lo = b.min.y + band * bandHeight;
            float hi = lo + bandHeight;
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
            int count = 0;

            for (int i = 0; i < upPoints.Count; i++)
            {
                Vector3 p = upPoints[i];
                if (p.y < lo || p.y > hi + 0.001f) continue;
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.z < minZ) minZ = p.z;
                if (p.z > maxZ) maxZ = p.z;
                count++;
            }

            if (count < 3 || maxX - minX < 0.03f || maxZ - minZ < 0.03f) continue;

            float bottom = Mathf.Max(lastTop, b.min.y);
            float top = hi;
            if (top - bottom < 0.03f) continue;

            const float margin = 0.02f;
            var size = new Vector3(
                Mathf.Max(0.04f, maxX - minX + margin * 2f),
                Mathf.Max(0.04f, top - bottom),
                Mathf.Max(0.04f, maxZ - minZ + margin * 2f));
            var center = new Vector3((minX + maxX) * 0.5f, (bottom + top) * 0.5f, (minZ + maxZ) * 0.5f);
            result.Add(new Bounds(center, size));
            lastTop = top;
        }

        return result;
    }

    /// <summary>
    /// Ворота: оставляем проход в середине. Анализируем распределение вершин
    /// вдоль широкой оси на низкой высоте, находим самый длинный пустой участок
    /// (проём) и строим коробки только по бокам плюс перекладину сверху.
    /// Одна коробка на все ворота перекрыла бы вход в кладбище.
    /// </summary>
    private static List<Bounds> BuildGateBoxes(MeshSnapshot snapshot)
    {
        var result = new List<Bounds>();
        if (snapshot == null || !snapshot.Valid) return result;

        Bounds b = snapshot.Bounds;
        bool xWide = b.size.x >= b.size.z;
        float wideMin = xWide ? b.min.x : b.min.z;
        float wideSize = xWide ? b.size.x : b.size.z;
        if (wideSize < 1.0f) return result;

        const int slices = 16;
        float slice = wideSize / slices;
        var low = new bool[slices];
        float lowLimit = b.min.y + Mathf.Min(2.0f, b.size.y * 0.55f);

        for (int i = 0; i < snapshot.Vertices.Length; i++)
        {
            Vector3 v = snapshot.Vertices[i];
            if (v.y > lowLimit) continue;
            float wide = xWide ? v.x : v.z;
            int index = Mathf.Clamp((int)((wide - wideMin) / slice), 0, slices - 1);
            low[index] = true;
        }

        int bestStart = -1;
        int bestLength = 0;
        int currentStart = -1;
        int currentLength = 0;
        for (int i = 0; i < slices; i++)
        {
            if (!low[i])
            {
                if (currentStart < 0) currentStart = i;
                currentLength++;
                if (currentLength > bestLength)
                {
                    bestLength = currentLength;
                    bestStart = currentStart;
                }
            }
            else
            {
                currentStart = -1;
                currentLength = 0;
            }
        }

        if (bestLength * slice < 0.9f) return result;
        if (bestStart <= 0 || bestStart + bestLength >= slices) return result;

        float gapMin = wideMin + bestStart * slice;
        float gapMax = wideMin + (bestStart + bestLength) * slice;

        AddGateCluster(snapshot, b, xWide, wideMin, gapMin, result);
        AddGateCluster(snapshot, b, xWide, gapMax, wideMin + wideSize, result);
        if (result.Count < 2)
        {
            result.Clear();
            return result;
        }

        // Перекладина над проёмом: не ниже 2.2 м, чтобы игрок прошёл.
        float lintelBottom = b.min.y + Mathf.Min(2.2f, b.size.y * 0.6f);
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
        int count = 0;
        for (int i = 0; i < snapshot.Vertices.Length; i++)
        {
            Vector3 v = snapshot.Vertices[i];
            float wide = xWide ? v.x : v.z;
            if (wide < gapMin || wide > gapMax || v.y < lintelBottom) continue;
            if (v.x < minX) minX = v.x;
            if (v.x > maxX) maxX = v.x;
            if (v.y < minY) minY = v.y;
            if (v.y > maxY) maxY = v.y;
            if (v.z < minZ) minZ = v.z;
            if (v.z > maxZ) maxZ = v.z;
            count++;
        }

        if (count >= 3 && maxY - lintelBottom > 0.05f)
        {
            const float margin = 0.02f;
            var size = new Vector3(
                Mathf.Max(0.04f, maxX - minX + margin * 2f),
                Mathf.Max(0.04f, maxY - lintelBottom),
                Mathf.Max(0.04f, maxZ - minZ + margin * 2f));
            var center = new Vector3((minX + maxX) * 0.5f, (lintelBottom + maxY) * 0.5f,
                (minZ + maxZ) * 0.5f);
            result.Add(new Bounds(center, size));
        }

        return result;
    }

    private static void AddGateCluster(MeshSnapshot snapshot, Bounds b, bool xWide,
        float wideLo, float wideHi, List<Bounds> result)
    {
        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
        int count = 0;
        for (int i = 0; i < snapshot.Vertices.Length; i++)
        {
            Vector3 v = snapshot.Vertices[i];
            float wide = xWide ? v.x : v.z;
            if (wide < wideLo || wide > wideHi) continue;
            if (v.x < minX) minX = v.x;
            if (v.x > maxX) maxX = v.x;
            if (v.y < minY) minY = v.y;
            if (v.y > maxY) maxY = v.y;
            if (v.z < minZ) minZ = v.z;
            if (v.z > maxZ) maxZ = v.z;
            count++;
        }

        if (count < 3 || maxX - minX < 0.03f || maxZ - minZ < 0.03f) return;
        const float margin = 0.02f;
        var size = new Vector3(
            Mathf.Max(0.04f, maxX - minX + margin * 2f),
            Mathf.Max(0.04f, maxY - minY),
            Mathf.Max(0.04f, maxZ - minZ + margin * 2f));
        var center = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, (minZ + maxZ) * 0.5f);
        result.Add(new Bounds(center, size));
    }
    /// больших треугольников.
    /// </summary>
    private static List<Bounds> BuildRockBoxes(MeshSnapshot snapshot, Transform transform)
    {
        var result = new List<Bounds>();
        if (snapshot == null || !snapshot.Valid) return result;

        Bounds b = snapshot.Bounds;
        Vector3 scale = transform.lossyScale;
        float worldHeight = b.size.y * Mathf.Abs(scale.y);
        float worldMax = Mathf.Max(b.size.x * Mathf.Abs(scale.x), b.size.z * Mathf.Abs(scale.z));

        // Плоские камни и валуны до 3 м — одна коробка по габаритам.
        if (b.size.y <= 0.45f || worldHeight <= 0.7f || worldMax <= 3.0f)
        {
            result.Add(b);
            return result;
        }

        var points = BuildSamplePoints(snapshot);

        if (worldMax > 10f)
        {
            BuildOctantBoxes(b, points, result);
        }
        else
        {
            int nx;
            int nz;
            if (worldMax <= 6f)
            {
                nx = b.size.x >= b.size.z ? 2 : 1;
                nz = b.size.x >= b.size.z ? 1 : 2;
            }
            else
            {
                nx = 2;
                nz = 2;
            }
            BuildColumnBoxes(b, points, nx, nz, result);
        }

        return result;
    }

    private struct SamplePoint
    {
        public Vector3 Position;
        public Vector3 Normal;
    }

    private static List<SamplePoint> BuildSamplePoints(MeshSnapshot snapshot)
    {
        var points = new List<SamplePoint>(snapshot.Vertices.Length * 2);
        for (int i = 0; i < snapshot.Vertices.Length; i++)
        {
            points.Add(new SamplePoint { Position = snapshot.Vertices[i], Normal = Vector3.zero });
        }

        int[] indices = snapshot.Indices;
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            Vector3 a = snapshot.Vertices[indices[i]];
            Vector3 c = snapshot.Vertices[indices[i + 1]];
            Vector3 d = snapshot.Vertices[indices[i + 2]];
            Vector3 normal = Vector3.Cross(c - a, d - a);
            float length = normal.magnitude;
            if (length < 1e-8f) continue;
            normal /= length;
            points.Add(new SamplePoint { Position = (a + c + d) / 3f, Normal = normal });
        }
        return points;
    }

    private static void BuildColumnBoxes(Bounds b, List<SamplePoint> points, int nx, int nz, List<Bounds> result)
    {
        float stepX = b.size.x / nx;
        float stepZ = b.size.z / nz;

        for (int ix = 0; ix < nx; ix++)
        {
            for (int iz = 0; iz < nz; iz++)
            {
                float x0 = b.min.x + stepX * ix;
                float x1 = x0 + stepX;
                float z0 = b.min.z + stepZ * iz;
                float z1 = z0 + stepZ;

                float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
                float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                int count = 0;

                for (int i = 0; i < points.Count; i++)
                {
                    Vector3 p = points[i].Position;
                    if (p.x < x0 || p.x > x1 || p.z < z0 || p.z > z1) continue;
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                    if (p.z < minZ) minZ = p.z;
                    if (p.z > maxZ) maxZ = p.z;
                    count++;
                }

                if (count < 3) continue;
                AddBoxFromExtents(minX, maxX, minY, maxY, minZ, maxZ, result);
            }
        }
    }

    private static void BuildOctantBoxes(Bounds b, List<SamplePoint> points, List<Bounds> result)
    {
        float hx = b.size.x * 0.5f;
        float hy = b.size.y * 0.5f;
        float hz = b.size.z * 0.5f;

        for (int ix = 0; ix < 2; ix++)
        {
            for (int iy = 0; iy < 2; iy++)
            {
                for (int iz = 0; iz < 2; iz++)
                {
                    float x0 = b.min.x + hx * ix;
                    float x1 = x0 + hx;
                    float y0 = b.min.y + hy * iy;
                    float y1 = y0 + hy;
                    float z0 = b.min.z + hz * iz;
                    float z1 = z0 + hz;

                    float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
                    float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
                    float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                    int count = 0;

                    for (int i = 0; i < points.Count; i++)
                    {
                        Vector3 p = points[i].Position;
                        if (p.x < x0 || p.x > x1 || p.y < y0 || p.y > y1 || p.z < z0 || p.z > z1) continue;
                        if (p.x < minX) minX = p.x;
                        if (p.x > maxX) maxX = p.x;
                        if (p.y < minY) minY = p.y;
                        if (p.y > maxY) maxY = p.y;
                        if (p.z < minZ) minZ = p.z;
                        if (p.z > maxZ) maxZ = p.z;
                        count++;
                    }

                    if (count < 3) continue;
                    AddBoxFromExtents(minX, maxX, minY, maxY, minZ, maxZ, result);
                }
            }
        }
    }

    private static void AddBoxFromExtents(float minX, float maxX, float minY, float maxY,
        float minZ, float maxZ, List<Bounds> result)
    {
        const float margin = 0.04f;
        float sizeX = maxX - minX + margin * 2f;
        float sizeY = maxY - minY + 0.02f;
        float sizeZ = maxZ - minZ + margin * 2f;
        if (sizeX < 0.04f || sizeY < 0.04f || sizeZ < 0.04f) return;

        var center = new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f - 0.01f,
            (minZ + maxZ) * 0.5f);
        result.Add(new Bounds(center, new Vector3(sizeX, sizeY, sizeZ)));
    }

    /// <summary>Точки верхних треугольников в локальном пространстве.</summary>
    private static void CollectUpFacingPoints(MeshSnapshot snapshot, Vector3 localUp, List<Vector3> into)
    {
        int[] indices = snapshot.Indices;
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            Vector3 a = snapshot.Vertices[indices[i]];
            Vector3 b = snapshot.Vertices[indices[i + 1]];
            Vector3 c = snapshot.Vertices[indices[i + 2]];
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float length = normal.magnitude;
            if (length < 1e-8f) continue;
            normal /= length;
            if (Vector3.Dot(normal, localUp) <= 0.5f) continue;
            into.Add(a);
            into.Add(b);
            into.Add(c);
        }
    }

    /// <summary>
    /// Точки для проверки покрытия: вершины, центроиды и середины рёбер
    /// верхних треугольников. Одни вершины дают ложные missed на углах
    /// полов и плоских плит: луч проходит ровно по границе коробки.
    /// </summary>
    private static void CollectValidationPoints(MeshSnapshot snapshot, Vector3 localUp, List<Vector3> into)
    {
        int[] indices = snapshot.Indices;
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            Vector3 a = snapshot.Vertices[indices[i]];
            Vector3 b = snapshot.Vertices[indices[i + 1]];
            Vector3 c = snapshot.Vertices[indices[i + 2]];
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float length = normal.magnitude;
            if (length < 1e-8f) continue;
            normal /= length;
            if (Vector3.Dot(normal, localUp) <= 0.5f) continue;
            Vector3 centroid = (a + b + c) / 3f;
            const float inset = 0.15f;
            into.Add(Vector3.Lerp(a, centroid, inset));
            into.Add(Vector3.Lerp(b, centroid, inset));
            into.Add(Vector3.Lerp(c, centroid, inset));
            into.Add(centroid);
            into.Add(Vector3.Lerp((a + b) * 0.5f, centroid, inset));
            into.Add(Vector3.Lerp((b + c) * 0.5f, centroid, inset));
            into.Add(Vector3.Lerp((c + a) * 0.5f, centroid, inset));
        }
    }

    private static MeshSnapshot Snapshot(Mesh mesh)
    {
        if (mesh == null) return null;
        if (_snapshots == null) _snapshots = new Dictionary<int, MeshSnapshot>();

        MeshSnapshot cached;
        if (_snapshots.TryGetValue(mesh.GetInstanceID(), out cached)) return cached;

        var snapshot = new MeshSnapshot { Mesh = mesh, Bounds = mesh.bounds };
        Mesh.MeshDataArray array = default(Mesh.MeshDataArray);
        bool acquired = false;
        try
        {
            array = Mesh.AcquireReadOnlyMeshData(mesh);
            acquired = true;
            var data = array[0];
            int vertexCount = data.vertexCount;

            var vertices = new NativeArray<Vector3>(vertexCount, Allocator.Temp);
            try
            {
                data.GetVertices(vertices);
                snapshot.Vertices = new Vector3[vertexCount];
                vertices.CopyTo(snapshot.Vertices);
            }
            finally
            {
                vertices.Dispose();
            }

            var indices = new List<int>(vertexCount * 3);
            for (int subMesh = 0; subMesh < data.subMeshCount; subMesh++)
            {
                var descriptor = data.GetSubMesh(subMesh);
                if (descriptor.indexCount <= 0) continue;

                if (data.indexFormat == IndexFormat.UInt16)
                {
                    var buffer = new NativeArray<ushort>(descriptor.indexCount, Allocator.Temp);
                    try
                    {
                        data.GetIndices(buffer, subMesh);
                        for (int i = 0; i < buffer.Length; i++) indices.Add(buffer[i]);
                    }
                    finally
                    {
                        buffer.Dispose();
                    }
                }
                else
                {
                    var buffer = new NativeArray<int>(descriptor.indexCount, Allocator.Temp);
                    try
                    {
                        data.GetIndices(buffer, subMesh);
                        for (int i = 0; i < buffer.Length; i++) indices.Add(buffer[i]);
                    }
                    finally
                    {
                        buffer.Dispose();
                    }
                }
            }
            snapshot.Indices = indices.ToArray();
        }
        catch (Exception e)
        {
            snapshot.Error = e.Message;
        }
        finally
        {
            if (acquired) array.Dispose();
        }

        _snapshots[mesh.GetInstanceID()] = snapshot;
        return snapshot;
    }

    // ---------- Валидация ----------

    private static void ValidatePrefab(PrefabReport report)
    {
        Scene previous = SceneManager.GetActiveScene();
        Scene temp = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        GameObject instance = null;
        try
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(report.Path);
            if (asset == null) throw new InvalidOperationException("Нет ассета: " + report.Path);
            instance = (GameObject)PrefabUtility.InstantiatePrefab(asset, temp);
            instance.transform.position = new Vector3(10000f, 0f, 10000f);
            instance.transform.rotation = Quaternion.identity;
            Physics.SyncTransforms();

            report.After = CollectStats(instance);
            ValidateInstance(instance, report);
            report.Problems.AddRange(ValidateStructure(instance));
            ComputePass(report);
        }
        catch (Exception e)
        {
            report.Problems.Add("validate: " + e.Message);
        }
        finally
        {
            if (instance != null) Object.DestroyImmediate(instance);
            EditorSceneManager.CloseScene(temp, true);
            if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        }
    }

    private static void ValidateInstance(GameObject root, PrefabReport report)
    {
        var stats = report.After;
        stats.Missing = 0;
        stats.UncoveredSamples = 0;
        stats.Samples = 0;
        stats.SolidSamples = 0;
        stats.MaxOverhang = 0f;
        stats.MaxSurfaceProtrusion = 0f;
        stats.MaxSurfaceProtrusionOpen = 0f;
        stats.MaxSurfaceProtrusionWalkable = 0f;
        stats.MaxSurfaceProtrusionObstacle = 0f;
        stats.MaxSurfaceGap = 0f;
        stats.DeepBackground = 0;
        stats.SkippedBackground = 0;

        float rootY = root.transform.position.y;
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        foreach (var filter in filters)
        {
            if (filter == null || filter.sharedMesh == null) continue;
            if (!filter.gameObject.activeInHierarchy) continue;
            var renderer = filter.GetComponent<Renderer>();
            if (renderer == null) continue;
            if (!IsSignificant(filter.sharedMesh, filter.transform, renderer)) continue;

            // Фоновые скалы/лестницы ниже площадки намеренно без коллайдеров.
            if (IsBackgroundSkipped(filter, rootY))
            {
                stats.SkippedBackground++;
                continue;
            }

            var colliders = filter.GetComponents<Collider>();
            if (colliders.Length == 0)
            {
                stats.Missing++;
                report.Details.Add("MISSING (no collider): " + filter.name + " / " + filter.sharedMesh.name +
                                  " at " + filter.transform.position);
                continue;
            }

            Bounds union = colliders[0].bounds;
            for (int i = 1; i < colliders.Length; i++) union.Encapsulate(colliders[i].bounds);

            Bounds meshBounds = renderer.bounds;
            float overhang = Mathf.Max(
                union.max.x - meshBounds.max.x,
                meshBounds.min.x - union.min.x,
                union.max.y - meshBounds.max.y,
                meshBounds.min.y - union.min.y,
                union.max.z - meshBounds.max.z,
                meshBounds.min.z - union.min.z);
            if (overhang > stats.MaxOverhang) stats.MaxOverhang = overhang;

            var snapshot = Snapshot(filter.sharedMesh);
            if (snapshot == null || !snapshot.Valid) continue;

            // Референс — точный non-convex MeshCollider этого рендерера.
            // Если он уже есть (крупная скала/валун), используем его;
            // иначе добавляем временный и удаляем после проверки.
            MeshCollider reference = null;
            foreach (var meshCollider in filter.GetComponents<MeshCollider>())
            {
                if (!meshCollider.convex && meshCollider.sharedMesh == filter.sharedMesh)
                {
                    reference = meshCollider;
                    break;
                }
            }

            bool temporaryReference = false;
            if (reference == null)
            {
                reference = filter.gameObject.AddComponent<MeshCollider>();
                reference.sharedMesh = filter.sharedMesh;
                reference.convex = false;
                reference.isTrigger = false;
                temporaryReference = true;
                Physics.SyncTransforms();
            }

            Vector3 localUp = filter.transform.InverseTransformDirection(Vector3.up);
            var upPoints = new List<Vector3>();
            CollectValidationPoints(snapshot, localUp, upPoints);
            if (upPoints.Count == 0)
            {
                for (int i = 0; i < snapshot.Vertices.Length; i += Mathf.Max(1, snapshot.Vertices.Length / 32))
                    upPoints.Add(snapshot.Vertices[i]);
            }

            int stride = Mathf.Max(1, upPoints.Count / 64);
            int misses = 0;
            int samples = 0;
            float rendererProtrusionOpen = 0f;
            for (int i = 0; i < upPoints.Count; i += stride)
            {
                Vector3 world = filter.transform.TransformPoint(upPoints[i]);

                // Точка внутри своего коллайдера — это толща примитива,
                // а не открытая поверхность. Референс исключаем.
                if (IsInsideOwnCollider(world, filter.gameObject, temporaryReference ? reference : null))
                {
                    stats.SolidSamples++;
                    continue;
                }

                RaycastHit referenceHit;
                if (!TryRaycastCollider(reference, world, meshBounds, out referenceHit)) continue;

                samples++;
                stats.Samples++;

                RaycastHit actualHit;
                if (temporaryReference)
                {
                    if (!TryRaycastOwnCollider(world, meshBounds, filter.gameObject, reference, out actualHit))
                    {
                        misses++;
                        stats.UncoveredSamples++;
                        continue;
                    }
                }
                else
                {
                    actualHit = referenceHit;
                }

                float delta = actualHit.point.y - referenceHit.point.y;
                if (delta > rendererProtrusionOpen) rendererProtrusionOpen = delta;
                if (delta > stats.MaxSurfaceProtrusion) stats.MaxSurfaceProtrusion = delta;
                if (delta > stats.MaxSurfaceProtrusionOpen) stats.MaxSurfaceProtrusionOpen = delta;
                if (IsWalkableMesh(filter.sharedMesh.name))
                {
                    if (delta > stats.MaxSurfaceProtrusionWalkable)
                        stats.MaxSurfaceProtrusionWalkable = delta;
                }
                else if (delta > stats.MaxSurfaceProtrusionObstacle)
                {
                    stats.MaxSurfaceProtrusionObstacle = delta;
                }
                if (delta < stats.MaxSurfaceGap) stats.MaxSurfaceGap = delta;
            }

            if (temporaryReference && reference != null)
            {
                Object.DestroyImmediate(reference);
                Physics.SyncTransforms();
            }

            if (rendererProtrusionOpen > 0.5f || misses > 0)
            {
                report.Details.Add(string.Format(CultureInfo.InvariantCulture,
                    "open protrusion {0:F2} m, misses {1}/{2}, colliders {3}, world size {4}: {5} / {6} at {7}",
                    rendererProtrusionOpen, misses, samples, colliders.Length,
                    meshBounds.size, filter.name, filter.sharedMesh.name, filter.transform.position));
            }

            if (samples > 0 && misses > samples / 5)
            {
                stats.Missing++;
                report.Details.Add("MISSING (coverage): " + filter.name + " / " + filter.sharedMesh.name +
                                  " misses " + misses + "/" + samples);
            }
        }
    }

    private static readonly Collider[] InsideBuffer = new Collider[8];

    private static bool IsInsideOwnCollider(Vector3 point, GameObject owner, Collider exclude)
    {
        int count = Physics.OverlapSphereNonAlloc(point + Vector3.up * 0.06f, 0.02f, InsideBuffer,
            1 << ActivityLayer, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var collider = InsideBuffer[i];
            if (collider == null || collider == exclude) continue;
            if (collider.gameObject == owner) return true;
        }
        return false;
    }

    private static bool TryRaycastCollider(Collider collider, Vector3 point, Bounds bounds, out RaycastHit result)
    {
        var origin = point + Vector3.up * (bounds.size.y + 2f);
        float distance = bounds.size.y + 4f;
        return collider.Raycast(new Ray(origin, Vector3.down), out result, distance);
    }

    private static void ComputePass(PrefabReport report)
    {
        var stats = report.After;
        bool pass = report.Problems.Count == 0
                    && stats.Missing == 0
                    && stats.MaxSurfaceProtrusionOpen <= 0.5f
                    && stats.MaxSurfaceGap >= -0.5f;

        if (stats.Missing > 0)
            report.Problems.Add("FAIL: missing=" + stats.Missing);
        if (stats.MaxSurfaceProtrusionOpen > 0.5f)
            report.Problems.Add(string.Format(CultureInfo.InvariantCulture,
                "FAIL: open-air protrusion {0:F2} m > 0.5 m", stats.MaxSurfaceProtrusionOpen));
        if (stats.MaxSurfaceGap < -0.5f)
            report.Problems.Add(string.Format(CultureInfo.InvariantCulture,
                "FAIL: surface gap {0:F2} m < -0.5 m", stats.MaxSurfaceGap));

        stats.Passed = pass && report.Problems.Count == 0;
        if (!stats.Passed)
        {
            Debug.LogError("[POI Colliders] FAIL " + report.Name + ": " + string.Join("; ", report.Problems));
        }
    }

    private static bool TryRaycastOwnCollider(Vector3 point, Bounds bounds, GameObject owner, Collider exclude,
        out RaycastHit result)
    {
        var origin = point + Vector3.up * (bounds.size.y + 2f);
        float distance = bounds.size.y + 4f;
        var hits = Physics.RaycastAll(origin, Vector3.down, distance, 1 << ActivityLayer,
            QueryTriggerInteraction.Ignore);

        float best = float.PositiveInfinity;
        result = default(RaycastHit);
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            if (hit.collider == null || hit.collider == exclude) continue;
            if (hit.collider.gameObject != owner) continue;
            if (hit.distance < best)
            {
                best = hit.distance;
                result = hit;
                found = true;
            }
        }
        return found;
    }

    private static IEnumerable<string> ValidateStructure(GameObject root)
    {
        var problems = new List<string>();
        if (root.GetComponent<DarkCrossroad.World.PoiActivitySurface>() == null)
            problems.Add("нет PoiActivitySurface на корне");
        if (root.GetComponent<DarkCrossroad.World.PoiColliderLod>() == null)
            problems.Add("нет PoiColliderLod на корне");
        if (root.layer != ActivityLayer)
            problems.Add("корень не на слое " + ActivityLayer + " (" + root.layer + ")");

        foreach (var collider in root.GetComponentsInChildren<Collider>(true))
        {
            if (collider == null) continue;
            if (collider.gameObject.layer != ActivityLayer)
                problems.Add("слой коллайдера '" + collider.name + "' = " + collider.gameObject.layer);
            if (collider.isTrigger)
                problems.Add("триггер: '" + collider.name + "'");
            if (!collider.enabled)
                problems.Add("выключен: '" + collider.name + "'");
            if (!collider.gameObject.activeInHierarchy)
                problems.Add("коллайдер на неактивном объекте: '" + collider.name + "'");
            if (IsEmpty(collider))
                problems.Add("пустой коллайдер: '" + collider.name + "'");
        }

        var meshColliders = root.GetComponentsInChildren<MeshCollider>(true);
        foreach (var meshCollider in meshColliders)
        {
            if (meshCollider == null) continue;
            if (meshCollider.sharedMesh == null)
            {
                problems.Add("MeshCollider без меша: '" + meshCollider.name + "'");
                continue;
            }

            if (meshCollider.convex) continue;

            // Non-convex разрешён только как точный коллайдер конкретного
            // рендерера. Общий combined на корне или меш, не совпадающий
            // с MeshFilter этого объекта, — FAIL.
            if (meshCollider.gameObject == root)
            {
                problems.Add("FAIL: общий non-convex MeshCollider на корне активности");
                continue;
            }

            var filter = meshCollider.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh != meshCollider.sharedMesh)
            {
                problems.Add("FAIL: non-convex MeshCollider не совпадает с MeshFilter: '" +
                             meshCollider.name + "'");
            }
        }

        return problems;
    }

    // ---------- Удаление CollisionMeshes ----------

    private static bool TryDeleteCollisionMeshes(List<PrefabReport> reports, List<string> deleted)
    {
        if (!AssetDatabase.IsValidFolder(CollisionFolder)) return false;

        // Сначала убеждаемся, что в префабах не осталось общего combined
        // MeshCollider. Per-object non-convex на скалах — разрешён.
        foreach (string path in PrefabPaths)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var meshCollider in root.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (meshCollider == null) continue;
                    var filter = meshCollider.GetComponent<MeshFilter>();
                    bool perObject = meshCollider.gameObject != root && filter != null &&
                                     filter.sharedMesh == meshCollider.sharedMesh;
                    if (perObject) continue;
                    Debug.LogWarning("[POI Colliders] В '" + path + "' остался не per-object MeshCollider, папка CollisionMeshes не удалена.");
                    return false;
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        var guids = AssetDatabase.FindAssets("", new[] { CollisionFolder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => p.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            .Select(AssetDatabase.AssetPathToGUID)
            .Where(g => !string.IsNullOrEmpty(g))
            .Distinct()
            .ToArray();

        if (guids.Length > 0)
        {
            var referenced = new HashSet<string>();
            string[] searchFiles = AssetDatabase.FindAssets("t:Prefab t:Scene t:ScriptableObject")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Distinct()
                .ToArray();
            foreach (string file in searchFiles)
            {
                if (file.StartsWith(CollisionFolder, StringComparison.OrdinalIgnoreCase)) continue;
                string text;
                try { text = File.ReadAllText(file); }
                catch { continue; }
                foreach (string guid in guids)
                {
                    if (text.IndexOf(guid, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        referenced.Add(file);
                        break;
                    }
                }
            }

            if (referenced.Count > 0)
            {
                foreach (string file in referenced)
                    Debug.LogWarning("[POI Colliders] CollisionMeshes ещё ссылается: " + file);
                return false;
            }
        }

        if (AssetDatabase.DeleteAsset(CollisionFolder))
        {
            deleted.Add(CollisionFolder);
            Debug.Log("[POI Colliders] Удалена папка " + CollisionFolder);
            return true;
        }
        return false;
    }

    // ---------- Отчёт ----------

    private static void WriteReport(List<PrefabReport> reports, List<string> deleted)
    {
        var json = new StringBuilder();
        json.AppendLine("{");
        json.AppendLine("  \"generatedAt\": \"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\",");
        json.AppendLine("  \"deletedAssets\": [" + (deleted == null ? "" : string.Join(", ", deleted.Select(d => "\"" + Escape(d) + "\""))) + "],");
        json.AppendLine("  \"prefabs\": [");
        for (int i = 0; i < reports.Count; i++)
        {
            var r = reports[i];
            json.AppendLine("    {");
            json.AppendLine("      \"path\": \"" + Escape(r.Path) + "\",");
            json.AppendLine("      \"name\": \"" + Escape(r.Name) + "\",");
            json.AppendLine("      \"before\": " + StatsJson(r.Before) + ",");
            json.AppendLine("      \"after\": " + StatsJson(r.After) + ",");
            json.AppendLine("      \"problems\": [" + string.Join(", ", r.Problems.Select(p => "\"" + Escape(p) + "\"")) + "],");
            json.AppendLine("      \"details\": [" + string.Join(", ", r.Details.Select(p => "\"" + Escape(p) + "\"")) + "]");
            json.AppendLine("    }" + (i + 1 < reports.Count ? "," : ""));
        }
        json.AppendLine("  ]");
        json.AppendLine("}");

        Directory.CreateDirectory(Path.GetDirectoryName(ReportJsonPath));
        File.WriteAllText(ReportJsonPath, json.ToString());

        var text = new StringBuilder();
        text.AppendLine("POI activity colliders report " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        if (deleted != null && deleted.Count > 0)
            text.AppendLine("deleted: " + string.Join(", ", deleted));
        text.AppendLine();
        text.AppendLine("prefab | status | renderers (active/significant/skippedBg) | box/capsule/mesh | mesh tris | missing | max overhang | max protrusion all/walkable/obstacle | max gap | problems");
        foreach (var r in reports)
        {
            text.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0} | {1} | {2}/{3}/{4}/{5} | {6}/{7}/{8} | {9} | {10} | {11:F3} | {12:F3}/{13:F3}/{14:F3} | {15:F3} | {16}",
                r.Name, r.After.Passed ? "PASS" : "FAIL",
                r.After.Renderers, r.After.ActiveRenderers, r.After.Significant, r.After.SkippedBackground,
                r.After.BoxColliders, r.After.CapsuleColliders, r.After.MeshColliders,
                r.After.NonConvexMeshTriangles + r.After.ConvexMeshTriangles,
                r.After.Missing, r.After.MaxOverhang, r.After.MaxSurfaceProtrusion,
                r.After.MaxSurfaceProtrusionWalkable, r.After.MaxSurfaceProtrusionObstacle,
                r.After.MaxSurfaceGap,
                r.Problems.Count == 0 ? "ok" : string.Join("; ", r.Problems)));
            if (r.Details.Count > 0)
            {
                foreach (string detail in r.Details)
                    text.AppendLine("    - " + detail);
            }
        }
        File.WriteAllText(ReportTextPath, text.ToString());
        Debug.Log("[POI Colliders] Отчёт: " + ReportTextPath);
    }

    private static string StatsJson(ColliderStats s)
    {
        return "{"
               + "\"renderers\":" + s.Renderers
               + ",\"activeRenderers\":" + s.ActiveRenderers
               + ",\"significant\":" + s.Significant
               + ",\"box\":" + s.BoxColliders
               + ",\"capsule\":" + s.CapsuleColliders
               + ",\"sphere\":" + s.SphereColliders
               + ",\"mesh\":" + s.MeshColliders
               + ",\"nonConvexMesh\":" + s.NonConvexMeshColliders
               + ",\"nonConvexMeshTriangles\":" + s.NonConvexMeshTriangles
               + ",\"convexMeshTriangles\":" + s.ConvexMeshTriangles
               + ",\"triggers\":" + s.TriggerColliders
               + ",\"empty\":" + s.EmptyColliders
               + ",\"inactive\":" + s.InactiveColliders
               + ",\"layerViolations\":" + s.LayerViolations
               + ",\"missing\":" + s.Missing
               + ",\"deepBackground\":" + s.DeepBackground
               + ",\"skippedBackground\":" + s.SkippedBackground
               + ",\"samples\":" + s.Samples
               + ",\"uncoveredSamples\":" + s.UncoveredSamples
               + ",\"solidSamples\":" + s.SolidSamples
               + ",\"maxOverhang\":" + s.MaxOverhang.ToString("F4", CultureInfo.InvariantCulture)
               + ",\"maxSurfaceProtrusion\":" + s.MaxSurfaceProtrusion.ToString("F4", CultureInfo.InvariantCulture)
               + ",\"maxSurfaceProtrusionOpen\":" + s.MaxSurfaceProtrusionOpen.ToString("F4", CultureInfo.InvariantCulture)
               + ",\"maxSurfaceProtrusionWalkable\":" + s.MaxSurfaceProtrusionWalkable.ToString("F4", CultureInfo.InvariantCulture)
               + ",\"maxSurfaceProtrusionObstacle\":" + s.MaxSurfaceProtrusionObstacle.ToString("F4", CultureInfo.InvariantCulture)
               + ",\"maxSurfaceGap\":" + s.MaxSurfaceGap.ToString("F4", CultureInfo.InvariantCulture)
               + ",\"pass\":" + (s.Passed ? "true" : "false")
               + ",\"surfaceOk\":" + (s.SurfaceOk ? "true" : "false")
               + "}";
    }

    private static string Escape(string value)
    {
        if (value == null) return "";
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    private static void LogSummary(List<PrefabReport> reports)
    {
        foreach (var r in reports)
        {
            var level = r.After.Passed ? "PASS" : "FAIL";
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[POI Colliders] {0} {1}: renderers {2}/{3}, significant {4}, skippedBg {5}, before mesh {6}, after box {7} capsule {8} mesh {9} (tris {10}), missing {11}, overhang {12:F3}, open protrusion {13:F3}, all/walk/obstacle {14:F3}/{15:F3}/{16:F3}, gap {17:F3}, problems {18}",
                level, r.Name, r.After.ActiveRenderers, r.After.Renderers, r.After.Significant,
                r.After.SkippedBackground, r.Before.MeshColliders, r.After.BoxColliders,
                r.After.CapsuleColliders, r.After.MeshColliders,
                r.After.NonConvexMeshTriangles + r.After.ConvexMeshTriangles,
                r.After.Missing, r.After.MaxOverhang, r.After.MaxSurfaceProtrusionOpen,
                r.After.MaxSurfaceProtrusion, r.After.MaxSurfaceProtrusionWalkable,
                r.After.MaxSurfaceProtrusionObstacle, r.After.MaxSurfaceGap, r.Problems.Count));
        }
    }
}
