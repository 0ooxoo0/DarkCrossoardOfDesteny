using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Держит камеру над землёй и растворяет логическую группу препятствия
/// (секцию стены, крипту, створку), которая закрывает героя.
/// Вешается на CameraContainer.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public class CameraOcclusionDissolve : MonoBehaviour
{
    private const string OccluderLayerName = "CameraOccluder";

    [Header("References")]
    [SerializeField] private Transform target;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private Material templateMaterial;

    [Header("Occluders")]
    [SerializeField] private LayerMask occluderMask;
    [Tooltip("Дополнительный подъём точки маски над целью. У CameraTarget уже есть высота, поэтому 0.")]
    [SerializeField] private float anchorHeight = 0f;
    [SerializeField] private float sphereRadius = 0.25f;
    [Tooltip("Сколько групп препятствий обрабатывать одновременно.")]
    [SerializeField] private int maxOccluders = 8;
    [Tooltip("Максимум рендереров в одной логической группе (крипта, секция стены, префаб).")]
    [SerializeField] private int maxGroupRenderers = 8;
    [Tooltip("Зазор, в пределах которого соседние части стены/крипты считаются одной группой.")]
    [SerializeField] private float groupNeighborRadius = 0.15f;

    [Header("Ground")]
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private float groundCheckRadius = 0.25f;
    [SerializeField] private float groundNormalThreshold = 0.7f;
    [SerializeField] private float groundClearance = 0.35f;
    [SerializeField] private float minGroundDistance = 1.2f;
    [Tooltip("Скорость сглаживания подтягивания камеры к земле, 1/с. Резкий клэмп после LateUpdate даёт рывок кадра.")]
    [SerializeField, Min(0f)] private float groundClampSmoothSpeed = 16f;

    [Header("Fade")]
    [SerializeField] private float fadeIn = 0.12f;
    [SerializeField] private float fadeOut = 0.25f;
    [SerializeField] private float holdTime = 0.10f;

    [Header("Screen Mask")]
    [SerializeField] private float maskRadius = 0.35f;
    [SerializeField] private float maskSoftness = 0.12f;

    private const int RendererBudget = 16;
    private const int MaxCandidateRenderers = 256;
    private const int MaxCachedColliders = 32;
    private const float RendererCacheLifetime = 5f;

    private static readonly int DissolveAmountId = Shader.PropertyToID("_DissolveAmount");
    private static readonly int HeroScreenId = Shader.PropertyToID("_OcclusionHeroScreen");
    private static readonly int OcclusionRadiusId = Shader.PropertyToID("_OcclusionRadius");
    private static readonly int OcclusionSoftnessId = Shader.PropertyToID("_OcclusionSoftness");
    private static readonly System.Predicate<Renderer> UnusableRendererFilter = IsUnusableRenderer;

    private static bool IsUnusableRenderer(Renderer renderer)
    {
        return !CameraOcclusionGroup.IsUsable(renderer);
    }

    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    private readonly RaycastHit[] occluderHits = new RaycastHit[32];
    private readonly List<Renderer> groupBuffer = new List<Renderer>(16);
    private readonly List<Renderer> candidateScratch = new List<Renderer>(MaxCandidateRenderers);
    private readonly HashSet<Renderer> seen = new HashSet<Renderer>();
    private readonly List<Renderer> keysBuffer = new List<Renderer>(8);
    private readonly List<Collider> cacheKeys = new List<Collider>(MaxCachedColliders);
    private readonly Dictionary<Renderer, OccluderState> active =
        new Dictionary<Renderer, OccluderState>();
    private readonly Dictionary<Collider, ColliderRenderers> rendererCache =
        new Dictionary<Collider, ColliderRenderers>();

    private sealed class ColliderRenderers
    {
        public readonly List<Renderer> Renderers = new List<Renderer>(32);
        public float RefreshedAt;
    }

    private BazeCharacterRotation manualRotation;
    private Camera targetCamera;
    private int _fallbackGroundMask;
    private bool groundClampActive;
    private float smoothedGroundDistance;

    private sealed class OccluderState
    {
        public Renderer Renderer;
        public Material[] Original;
        public Material[] Fade;
        public float Amount;
        public float LastSeen;
    }

    private void Awake()
    {
        manualRotation = GetComponent<BazeCharacterRotation>();

        if (target == null && manualRotation != null) target = manualRotation.Target;
        if (target == null) target = transform.parent;

        if (cameraTransform != null) targetCamera = cameraTransform.GetComponent<Camera>();
        if (targetCamera == null)
        {
            targetCamera = GetComponentInChildren<Camera>();
            if (targetCamera != null) cameraTransform = targetCamera.transform;
        }

        if (occluderMask.value == 0) occluderMask = LayerMask.GetMask(OccluderLayerName);
        if (_fallbackGroundMask == 0) _fallbackGroundMask = LayerMask.GetMask("Default", OccluderLayerName);

        if (templateMaterial == null)
        {
            Debug.LogWarning("CameraOcclusionDissolve: не назначен templateMaterial", this);
        }
        else if (!templateMaterial.HasProperty(DissolveAmountId))
        {
            Debug.LogWarning(
                "CameraOcclusionDissolve: в templateMaterial нет _DissolveAmount — эффект отключён",
                this);
            templateMaterial = null;
        }

        maxOccluders = Mathf.Max(1, maxOccluders);
        maxGroupRenderers = Mathf.Max(1, maxGroupRenderers);
        // Зазор больше 0.5 м начинает склеивать соседние надгробия и кусты в одну группу.
        groupNeighborRadius = groupNeighborRadius > 0.5f
            ? 0.15f
            : Mathf.Max(0f, groupNeighborRadius);
    }

    private void LateUpdate()
    {
        if (target == null || cameraTransform == null || targetCamera == null || templateMaterial == null) return;

        // В авто-орбите ручное вращение выключено — не мешаем камере Game Creator.
        if (manualRotation != null && !manualRotation.enabled)
        {
            groundClampActive = false;
            manualRotation.ClearExternalDistanceLimit();
            if (active.Count > 0) RestoreAll();
            return;
        }

        Vector3 anchor = target.position + Vector3.up * anchorHeight;
        ApplyGroundClamp(anchor);
        UpdateScreenMask(anchor);
        CollectOccluders(anchor);
        UpdateFades();
    }

    private void ApplyGroundClamp(Vector3 anchor)
    {
        // Если камерой управляет Baze, проверяем полную (не ужатую прошлым клэмпом)
        // орбитальную позицию: иначе на следующем кадре луч шёл бы до уже подтянутой
        // камеры, не видел препятствия и клэмп отпускался бы рывком.
        Vector3 referenceCamera = manualRotation != null
            ? manualRotation.UnclampedCameraPosition
            : cameraTransform.position;

        Vector3 toCamera = referenceCamera - anchor;
        float distance = toCamera.magnitude;
        if (distance < 0.01f)
        {
            if (manualRotation != null) manualRotation.ClearExternalDistanceLimit();
            return;
        }

        int mask = groundMask.value == 0 ? _fallbackGroundMask : groundMask.value;
        LayerMask effectiveGroundMask = groundMask.value == 0 ? _fallbackGroundMask : groundMask.value;
        int count = Physics.SphereCastNonAlloc(
            anchor,
            groundCheckRadius,
            toCamera / distance,
            groundHits,
            distance,
            mask,
            QueryTriggerInteraction.Ignore);

        float nearest = distance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.collider == null) continue;
            if (IsChildOfTarget(hit.collider.transform)) continue;

            // Нулевая дистанция — сфера стартует внутри коллайдера (дерево/камень
            // рядом с игроком). Это не поверхность земли впереди, прижимать к ней
            // камеру нельзя: иначе она рывком опускается и дрожит на каждом шаге.
            if (hit.distance <= 0.001f) continue;

            bool isTerrain = hit.collider is TerrainCollider;

            // Слои Default/CameraOccluder общие для земли, стволов, камней и стен.
            // Опорой камеры считается только верхняя (обращённая вверх) поверхность:
            // вертикальные грани препятствий не должны подтягивать камеру вниз.
            if (!isTerrain && hit.normal.y < groundNormalThreshold) continue;

            if (!CameraOcclusionMath.IsGround(
                    isTerrain,
                    hit.collider.gameObject.layer,
                    hit.normal,
                    effectiveGroundMask,
                    groundNormalThreshold))
            {
                continue;
            }

            if (hit.distance < nearest) nearest = hit.distance;
        }

        if (nearest >= distance - 0.001f)
        {
            groundClampActive = false;
            if (manualRotation != null) manualRotation.ClearExternalDistanceLimit();
            return;
        }

        float safeDistance = CameraOcclusionMath.GroundSafeDistance(
            distance,
            nearest,
            groundClearance,
            minGroundDistance);

        // Плавно подтягиваем камеру к безопасной дистанции, а не переписываем
        // позицию скачком после сглаживания BazeCharacterRotation.
        float dt = Time.deltaTime;
        float blend = groundClampSmoothSpeed > 0f && dt > 0f
            ? 1f - Mathf.Exp(-groundClampSmoothSpeed * dt)
            : 1f;

        if (!groundClampActive)
        {
            groundClampActive = true;
            smoothedGroundDistance = distance;
        }

        smoothedGroundDistance = Mathf.Lerp(smoothedGroundDistance, safeDistance, blend);
        if (smoothedGroundDistance > distance) smoothedGroundDistance = distance;

        Vector3 clampedPosition = anchor + (toCamera / distance) * smoothedGroundDistance;

        if (manualRotation != null)
        {
            manualRotation.ApplyExternalDistanceLimit(anchor, smoothedGroundDistance);
            // Позицию подтягиваем в этом же кадре, но поворот не переписываем:
            // LookRotation пересчитает Baze на следующем кадре уже с учётом лимита.
            manualRotation.ApplyClampedCameraPosition(clampedPosition, true);
        }
        else
        {
            cameraTransform.position = clampedPosition;
        }
    }

    private void UpdateScreenMask(Vector3 anchor)
    {
        Vector3 screenPoint = targetCamera.WorldToScreenPoint(anchor);
        bool inFront = CameraOcclusionMath.IsInFront(screenPoint);
        Vector2 uv = CameraOcclusionMath.ScreenUV(screenPoint, Screen.width, Screen.height);
        float heroDistance = Vector3.Distance(cameraTransform.position, anchor);

        Shader.SetGlobalVector(
            HeroScreenId,
            new Vector4(uv.x, uv.y, heroDistance, inFront ? 1f : 0f));
        Shader.SetGlobalFloat(OcclusionRadiusId, maskRadius);
        Shader.SetGlobalFloat(OcclusionSoftnessId, maskSoftness);
    }

    private void CollectOccluders(Vector3 anchor)
    {
        seen.Clear();

        Vector3 direction = anchor - cameraTransform.position;
        float distance = direction.magnitude;
        if (distance < 0.01f) return;
        direction /= distance;

        int count = Physics.SphereCastNonAlloc(
            cameraTransform.position,
            sphereRadius,
            direction,
            occluderHits,
            distance,
            occluderMask,
            QueryTriggerInteraction.Ignore);

        int groups = 0;
        int budget = Mathf.Min(maxOccluders * maxGroupRenderers, RendererBudget);

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = occluderHits[i];
            if (hit.collider == null) continue;
            if (hit.collider is TerrainCollider) continue;
            if (IsChildOfTarget(hit.collider.transform)) continue;

            List<Renderer> candidates = GetColliderRenderers(hit.collider);
            if (candidates == null || candidates.Count == 0) continue;

            int added = CameraOcclusionGroup.Collect(
                hit.collider.transform,
                candidates,
                hit.point,
                cameraTransform.position,
                direction,
                distance,
                sphereRadius,
                groupNeighborRadius,
                maxGroupRenderers,
                budget,
                target != null ? target.root : null,
                groupBuffer);

            for (int g = 0; g < added; g++)
            {
                Renderer renderer = groupBuffer[g];
                if (renderer == null) continue;

                if (seen.Add(renderer)) EnsureState(renderer);

                OccluderState state;
                if (active.TryGetValue(renderer, out state)) state.LastSeen = Time.time;
            }

            groups++;
            if (groups >= maxOccluders || seen.Count >= budget) break;
        }
    }

    private void UpdateFades()
    {
        keysBuffer.Clear();
        keysBuffer.AddRange(active.Keys);

        float deltaTime = Time.deltaTime;

        for (int i = 0; i < keysBuffer.Count; i++)
        {
            Renderer renderer = keysBuffer[i];
            OccluderState state;
            if (!active.TryGetValue(renderer, out state)) continue;

            if (state.Renderer == null)
            {
                Restore(state);
                active.Remove(renderer);
                continue;
            }

            bool isSeen = seen.Contains(state.Renderer);
            bool expired = Time.time - state.LastSeen > holdTime;

            if (isSeen)
            {
                state.Amount = Mathf.MoveTowards(
                    state.Amount, 1f, deltaTime / Mathf.Max(0.0001f, fadeIn));
            }
            else if (expired)
            {
                state.Amount = Mathf.MoveTowards(
                    state.Amount, 0f, deltaTime / Mathf.Max(0.0001f, fadeOut));
            }

            if (state.Fade != null)
            {
                for (int m = 0; m < state.Fade.Length; m++)
                {
                    if (state.Fade[m] != null) state.Fade[m].SetFloat(DissolveAmountId, state.Amount);
                }
            }

            if (!isSeen && expired && state.Amount <= 0.0001f)
            {
                Restore(state);
                active.Remove(renderer);
            }
        }
    }

    private void EnsureState(Renderer renderer)
    {
        if (active.ContainsKey(renderer)) return;

        Material[] originals = renderer.sharedMaterials;
        if (originals == null || originals.Length == 0) return;

        Material[] fade = new Material[originals.Length];
        for (int i = 0; i < originals.Length; i++)
        {
            fade[i] = new Material(templateMaterial);
            CameraOcclusionMaterialUtil.CopyBaseLook(originals[i], fade[i]);
            fade[i].SetFloat(DissolveAmountId, 0f);
        }

        renderer.sharedMaterials = fade;

        active[renderer] = new OccluderState
        {
            Renderer = renderer,
            Original = originals,
            Fade = fade,
            Amount = 0f,
            LastSeen = Time.time
        };
    }

    private List<Renderer> GetColliderRenderers(Collider collider)
    {
        ColliderRenderers entry;
        if (!rendererCache.TryGetValue(collider, out entry))
        {
            if (rendererCache.Count >= MaxCachedColliders) PruneRendererCache();

            entry = new ColliderRenderers { RefreshedAt = float.NegativeInfinity };
            rendererCache[collider] = entry;
        }

        if (Time.time - entry.RefreshedAt > RendererCacheLifetime)
        {
            Transform source = ChooseCandidateRoot(collider.transform);
            entry.Renderers.Clear();
            source.GetComponentsInChildren(false, entry.Renderers);
            entry.Renderers.RemoveAll(UnusableRendererFilter);
            entry.RefreshedAt = Time.time;
        }

        return entry.Renderers;
    }

    /// <summary>
    /// Коллайдер может стоять на одной детали (после сборки POI-коллайдеров —
    /// на каждом меше). Тогда берём ближайший разумный родительский узел,
    /// чтобы в кандидаты попали соседние секции стены и части крипты.
    /// </summary>
    private Transform ChooseCandidateRoot(Transform colliderTransform)
    {
        Transform best = colliderTransform;
        int count = CountRenderers(best);

        // Крупное поддерево (старый общий MeshCollider) уже является контейнером.
        if (count > maxGroupRenderers) return best;

        Transform parent = best.parent;
        if (parent == null) return best;

        int parentCount = CountRenderers(parent);
        if (parentCount > 0 && parentCount <= MaxCandidateRenderers) best = parent;
        else if (count == 0) best = parent;

        Transform cursor = parent.parent;
        while (cursor != null)
        {
            if (CountRenderers(cursor) > MaxCandidateRenderers) break;
            best = cursor;
            cursor = cursor.parent;
        }

        return best;
    }

    private int CountRenderers(Transform root)
    {
        candidateScratch.Clear();
        root.GetComponentsInChildren(false, candidateScratch);
        return candidateScratch.Count;
    }

    private void PruneRendererCache()
    {
        cacheKeys.Clear();
        cacheKeys.AddRange(rendererCache.Keys);

        for (int i = 0; i < cacheKeys.Count; i++)
        {
            Collider collider = cacheKeys[i];
            ColliderRenderers entry;
            bool expired = !rendererCache.TryGetValue(collider, out entry) ||
                           Time.time - entry.RefreshedAt > RendererCacheLifetime * 4f;

            if (collider == null || expired) rendererCache.Remove(collider);
        }

        // Страховка от разрастания кэша на стриминге мира.
        if (rendererCache.Count >= MaxCachedColliders) rendererCache.Clear();
    }

    private bool IsChildOfTarget(Transform candidate)
    {
        if (candidate == null || target == null) return false;

        // Цель может быть дочерней точкой (CameraTarget), поэтому исключаем весь корень героя.
        Transform root = target.root;
        return candidate == root || candidate.IsChildOf(root);
    }

    private void RestoreAll()
    {
        foreach (OccluderState state in active.Values)
        {
            Restore(state);
        }

        active.Clear();
    }

    private void Restore(OccluderState state)
    {
        if (state.Renderer != null) state.Renderer.sharedMaterials = state.Original;

        if (state.Fade != null)
        {
            for (int i = 0; i < state.Fade.Length; i++)
            {
                DestroyMaterial(state.Fade[i]);
            }
        }
    }

    private static void DestroyMaterial(Material material)
    {
        if (material == null) return;

        if (Application.isPlaying) Object.Destroy(material);
        else Object.DestroyImmediate(material);
    }

    private void OnDisable()
    {
        if (manualRotation != null) manualRotation.ClearExternalDistanceLimit();
        groundClampActive = false;
        RestoreAll();
    }

    private void OnDestroy() => RestoreAll();
}
