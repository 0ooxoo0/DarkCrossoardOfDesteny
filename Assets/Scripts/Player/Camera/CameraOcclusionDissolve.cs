using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Держит камеру над землёй и растворяет только тот кусок препятствия,
/// который закрывает героя. Вешается на CameraContainer.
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
    [SerializeField] private int maxOccluders = 8;

    [Header("Ground")]
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private float groundCheckRadius = 0.25f;
    [SerializeField] private float groundNormalThreshold = 0.7f;
    [SerializeField] private float groundClearance = 0.35f;
    [SerializeField] private float minGroundDistance = 1.2f;

    [Header("Fade")]
    [SerializeField] private float fadeIn = 0.12f;
    [SerializeField] private float fadeOut = 0.25f;
    [SerializeField] private float holdTime = 0.10f;

    [Header("Screen Mask")]
    [SerializeField] private float maskRadius = 0.18f;
    [SerializeField] private float maskSoftness = 0.06f;

    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    private readonly RaycastHit[] occluderHits = new RaycastHit[32];
    private readonly Renderer[] candidateBuffer = new Renderer[16];
    private readonly List<Renderer> childBuffer = new List<Renderer>(16);
    private readonly List<Renderer> seen = new List<Renderer>(8);
    private readonly List<Renderer> keysBuffer = new List<Renderer>(8);
    private readonly Dictionary<Renderer, OccluderState> active =
        new Dictionary<Renderer, OccluderState>();

    private BazeCharacterRotation manualRotation;
    private Camera targetCamera;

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

        if (templateMaterial == null)
        {
            Debug.LogWarning("CameraOcclusionDissolve: не назначен templateMaterial", this);
        }
    }

    private void LateUpdate()
    {
        if (target == null || cameraTransform == null || targetCamera == null || templateMaterial == null) return;

        // В авто-орбите ручное вращение выключено — не мешаем камере Game Creator.
        if (manualRotation != null && !manualRotation.enabled)
        {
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
        Vector3 toCamera = cameraTransform.position - anchor;
        float distance = toCamera.magnitude;
        if (distance < 0.01f) return;

        int mask = groundMask.value == 0 ? ~0 : groundMask.value;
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

            bool isTerrain = hit.collider is TerrainCollider;
            if (!CameraOcclusionMath.IsGround(
                    isTerrain,
                    hit.collider.gameObject.layer,
                    hit.normal,
                    groundMask,
                    groundNormalThreshold))
            {
                continue;
            }

            if (hit.distance < nearest) nearest = hit.distance;
        }

        if (nearest >= distance - 0.001f) return;

        float safeDistance = CameraOcclusionMath.GroundSafeDistance(
            distance,
            nearest,
            groundClearance,
            minGroundDistance);

        cameraTransform.position = anchor + (toCamera / distance) * safeDistance;

        if (manualRotation != null)
        {
            manualRotation.CurrentCameraPosition = cameraTransform.position;
        }
    }

    private void UpdateScreenMask(Vector3 anchor)
    {
        Vector3 screenPoint = targetCamera.WorldToScreenPoint(anchor);
        bool inFront = CameraOcclusionMath.IsInFront(screenPoint);
        Vector2 uv = CameraOcclusionMath.ScreenUV(screenPoint, Screen.width, Screen.height);
        float heroDistance = Vector3.Distance(cameraTransform.position, anchor);

        Shader.SetGlobalVector(
            "_OcclusionHeroScreen",
            new Vector4(uv.x, uv.y, heroDistance, inFront ? 1f : 0f));
        Shader.SetGlobalFloat("_OcclusionRadius", maskRadius);
        Shader.SetGlobalFloat("_OcclusionSoftness", maskSoftness);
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

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = occluderHits[i];
            if (hit.collider == null) continue;
            if (hit.collider is TerrainCollider) continue;
            if (IsChildOfTarget(hit.collider.transform)) continue;

            Renderer renderer = ResolveRenderer(hit);
            if (renderer == null) continue;
            if (seen.Contains(renderer)) continue;

            seen.Add(renderer);
            EnsureState(renderer);

            OccluderState state;
            if (active.TryGetValue(renderer, out state)) state.LastSeen = Time.time;

            if (seen.Count >= maxOccluders) break;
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

            bool isSeen = state.Renderer != null && seen.Contains(state.Renderer);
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
                    if (state.Fade[m] != null) state.Fade[m].SetFloat("_DissolveAmount", state.Amount);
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
            fade[i].SetFloat("_DissolveAmount", 0f);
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

    private Renderer ResolveRenderer(RaycastHit hit)
    {
        int count = 0;
        AddCandidate(hit.collider.GetComponent<Renderer>(), ref count);
        AddCandidate(hit.collider.GetComponentInParent<Renderer>(), ref count);

        childBuffer.Clear();
        hit.collider.GetComponentsInChildren(true, childBuffer);
        for (int i = 0; i < childBuffer.Count; i++)
        {
            AddCandidate(childBuffer[i], ref count);
        }

        for (int i = count; i < candidateBuffer.Length; i++)
        {
            candidateBuffer[i] = null;
        }

        return CameraOcclusionMath.PickClosestRenderer(candidateBuffer, hit.point);
    }

    private void AddCandidate(Renderer renderer, ref int count)
    {
        if (renderer == null || count >= candidateBuffer.Length) return;

        for (int i = 0; i < count; i++)
        {
            if (candidateBuffer[i] == renderer) return;
        }

        candidateBuffer[count] = renderer;
        count++;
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

    private void OnDisable() => RestoreAll();
    private void OnDestroy() => RestoreAll();
}
