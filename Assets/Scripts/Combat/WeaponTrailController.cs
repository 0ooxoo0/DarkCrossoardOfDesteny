using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Короткий trail за оружием/кулаками. Не инстанциит префабы Trail 1:1 (у них
/// смещение (4.5, 3.15, 0) и по 2000 частиц), а создаёт один-два собственных
/// TrailRenderer с материалом из Fire/Pink Trail. Для меча точка — кончик клинка
/// (по bounds меша модели), для кулаков — правая (и левая) кисть. emitting
/// включается только в окне атаки и не в блокировке; пересоздаётся при смене оружия.
/// </summary>
[DisallowMultipleComponent]
public class WeaponTrailController : MonoBehaviour
{
    [SerializeField] private WeaponManager weaponManager;
    [SerializeField] private PlayerController playerController;
    [Tooltip("Материал TrailRenderer (из Assets/Magic/Trail/Fire Trail.prefab и др.).")]
    [SerializeField] private Material trailMaterial;
    [SerializeField, Range(0.12f, 0.2f)] private float trailTime = 0.16f;
    [SerializeField, Range(0.05f, 0.08f)] private float trailWidth = 0.07f;
    [SerializeField] private Color trailColor = new Color(1f, 0.55f, 0.2f, 0.9f);
    [SerializeField, Min(0.01f)] private float minVertexDistance = 0.04f;

    private readonly List<GameObject> trailObjects = new List<GameObject>();
    private readonly List<TrailRenderer> trails = new List<TrailRenderer>();
    private Material runtimeMaterial;
    private WeaponData currentWeapon;
    private PlayerHealth health;
    private UiManager uiManager;
    private float nextUiScan;
    private bool subscribed;
    private bool emitting;

    public bool IsEmitting => emitting;
    public int TrailCount => trails.Count;
    public Material ActiveMaterial => trailMaterial != null ? trailMaterial : runtimeMaterial;
    internal IReadOnlyList<TrailRenderer> TrailRenderers => trails;

    /// <summary>Чистая логика: trail горит только в окне атаки и вне блокировки.</summary>
    public static bool ShouldEmit(bool inAttackWindow, bool blocked)
    {
        return inAttackWindow && !blocked;
    }

    private void Awake()
    {
        ResolveReferences();
        RefreshForWeapon(weaponManager != null ? weaponManager.CurrentWeapon : null);
    }

    private void Start()
    {
        ResolveReferences();
        if (weaponManager != null && weaponManager.CurrentWeapon != currentWeapon)
            RefreshForWeapon(weaponManager.CurrentWeapon);
    }

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void OnDisable()
    {
        SetEmitting(false);
    }

    private void OnDestroy()
    {
        Unsubscribe();
        ClearTrails();
        if (runtimeMaterial != null)
        {
            if (Application.isPlaying) Destroy(runtimeMaterial);
            else DestroyImmediate(runtimeMaterial);
            runtimeMaterial = null;
        }
    }

    /// <summary>Ручная инициализация для тестов и рантайм-сборки без Awake.</summary>
    public void Initialize(WeaponManager manager, PlayerController controller = null, Material material = null)
    {
        Unsubscribe();
        weaponManager = manager;
        if (controller != null) playerController = controller;
        if (material != null) trailMaterial = material;
        ResolveReferences();
        RefreshForWeapon(weaponManager != null ? weaponManager.CurrentWeapon : null);
    }

    private void Update()
    {
        ResolveReferences();

        bool inAttackWindow = weaponManager != null &&
            (weaponManager.IsHitboxActive || (playerController != null && playerController.IsAttacking));
        bool blocked = IsBlocked();
        SetEmitting(ShouldEmit(inAttackWindow, blocked));
    }

    internal void UpdateEmittingForTests(bool inAttackWindow, bool blocked)
    {
        SetEmitting(ShouldEmit(inAttackWindow, blocked));
    }

    public void RefreshForWeapon(WeaponData weapon)
    {
        currentWeapon = weapon;
        ClearTrails();
        SetEmitting(false);
        if (weaponManager == null) weaponManager = GetComponent<WeaponManager>();

        Transform hand = ResolveRightHand();
        if (weapon != null && weapon.type == WeaponType.Sword)
        {
            Transform model = weaponManager != null && weaponManager.WeaponModelInstance != null
                ? weaponManager.WeaponModelInstance.transform
                : null;
            if (model != null)
            {
                Vector3 tipLocal = weapon.useGripCalibration
                    ? WeaponGripMath.ComputeBladeTipLocal(weapon)
                    : ResolveModelTipLocal(model);
                AddTrail("SwordTrail", model, tipLocal);
            }
            else if (hand != null)
            {
                AddTrail("SwordTrailHand", hand, Vector3.zero);
            }

            return;
        }

        if (hand != null) AddTrail("FistTrail_R", hand, Vector3.zero);
        Transform leftHand = ResolveLeftHand();
        if (leftHand != null && leftHand != hand) AddTrail("FistTrail_L", leftHand, Vector3.zero);
    }

    private void HandleWeaponEquipped(WeaponData weapon)
    {
        RefreshForWeapon(weapon);
    }

    private void ResolveReferences()
    {
        if (weaponManager == null) weaponManager = GetComponent<WeaponManager>();
        if (playerController == null) playerController = GetComponent<PlayerController>();
        if (health == null) health = GetComponent<PlayerHealth>();

        if (uiManager == null && Time.unscaledTime >= nextUiScan)
        {
            nextUiScan = Time.unscaledTime + 1f;
            uiManager = FindFirstObjectByType<UiManager>();
        }

        Subscribe();
    }

    private void Subscribe()
    {
        if (subscribed || weaponManager == null) return;
        weaponManager.OnWeaponEquipped += HandleWeaponEquipped;
        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed) return;
        if (weaponManager != null) weaponManager.OnWeaponEquipped -= HandleWeaponEquipped;
        subscribed = false;
    }

    private bool IsBlocked()
    {
        if (Time.timeScale <= 0f) return true;
        if (health != null && health.IsDead) return true;
        if (playerController != null && playerController.IsMeditationLocked) return true;
        if (uiManager != null && uiManager.IsOpen) return true;
        if (CultivationUIRoot.Instance != null && CultivationUIRoot.Instance.IsInputBlocked) return true;
        return false;
    }

    private void SetEmitting(bool value)
    {
        if (emitting == value) return;
        emitting = value;

        for (int i = 0; i < trails.Count; i++)
        {
            TrailRenderer trail = trails[i];
            if (trail == null) continue;
            trail.emitting = value;
            if (!value) trail.Clear();
        }
    }

    private void AddTrail(string trailName, Transform parent, Vector3 localPosition)
    {
        if (parent == null) return;

        Material material = ResolveMaterial();
        GameObject go = new GameObject(trailName);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = Quaternion.identity;

        TrailRenderer trail = go.AddComponent<TrailRenderer>();
        trail.time = Mathf.Clamp(trailTime, 0.12f, 0.2f);
        trail.widthMultiplier = Mathf.Clamp(trailWidth, 0.05f, 0.08f);
        trail.minVertexDistance = Mathf.Max(0.01f, minVertexDistance);
        trail.autodestruct = false;
        trail.emitting = false;
        trail.alignment = LineAlignment.View;
        trail.textureMode = LineTextureMode.Stretch;
        trail.numCapVertices = 2;
        trail.numCornerVertices = 2;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.generateLightingData = false;
        if (material != null) trail.material = material;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.15f));

        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(trailColor, 0f),
                new GradientColorKey(trailColor, 1f)
            },
            new[]
            {
                new GradientAlphaKey(Mathf.Clamp01(trailColor.a), 0f),
                new GradientAlphaKey(Mathf.Clamp01(trailColor.a * 0.75f), 0.4f),
                new GradientAlphaKey(0f, 1f)
            });
        trail.colorGradient = gradient;

        trailObjects.Add(go);
        trails.Add(trail);
    }

    private Material ResolveMaterial()
    {
        if (trailMaterial != null) return trailMaterial;
        if (runtimeMaterial != null) return runtimeMaterial;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader != null)
        {
            runtimeMaterial = new Material(shader)
            {
                name = "WeaponTrailRuntime",
                hideFlags = HideFlags.DontSave
            };
        }
        else
        {
            Material builtin = Resources.GetBuiltinResource<Material>("Default-Line.mat");
            if (builtin != null)
            {
                runtimeMaterial = new Material(builtin)
                {
                    name = "WeaponTrailRuntime",
                    hideFlags = HideFlags.DontSave
                };
            }
        }

        return runtimeMaterial;
    }

    private void ClearTrails()
    {
        SetEmitting(false);
        for (int i = 0; i < trailObjects.Count; i++)
        {
            GameObject go = trailObjects[i];
            if (go == null) continue;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        trailObjects.Clear();
        trails.Clear();
    }

    private Transform ResolveRightHand()
    {
        if (weaponManager != null && weaponManager.RightHand != null) return weaponManager.RightHand;

        Animator animator = weaponManager != null ? weaponManager.Animator : GetComponent<Animator>();
        if (animator == null) animator = GetComponent<Animator>();
        if (animator != null && animator.avatar != null && animator.avatar.isHuman)
        {
            Transform bone = animator.GetBoneTransform(HumanBodyBones.RightHand);
            if (bone != null) return bone;
        }

        return FindBoneByName("R_wrist_joint", "RightHand", "rightHand");
    }

    private Transform ResolveLeftHand()
    {
        Animator animator = weaponManager != null ? weaponManager.Animator : null;
        if (animator == null) animator = GetComponent<Animator>();
        if (animator != null && animator.avatar != null && animator.avatar.isHuman)
        {
            Transform bone = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (bone != null) return bone;
        }

        return FindBoneByName("L_wrist_joint", "LeftHand", "leftHand");
    }

    private Transform FindBoneByName(params string[] names)
    {
        Transform[] all = GetComponentsInChildren<Transform>(true);
        for (int n = 0; n < names.Length; n++)
        {
            for (int i = 0; i < all.Length; i++)
            {
                Transform candidate = all[i];
                if (candidate == null || candidate == transform) continue;
                if (string.Equals(candidate.name, names[n], System.StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
        }

        return null;
    }

    /// <summary>Кончик клинка в локальных координатах модели: дальний от pivot конец bounds мешей.</summary>
    private static Vector3 ResolveModelTipLocal(Transform model)
    {
        if (model == null) return Vector3.zero;

        MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>(true);
        bool hasBounds = false;
        Bounds bounds = default;

        for (int f = 0; f < filters.Length; f++)
        {
            MeshFilter filter = filters[f];
            if (filter == null || filter.sharedMesh == null) continue;

            Bounds meshBounds = filter.sharedMesh.bounds;
            Transform meshTransform = filter.transform;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = new Vector3(
                    (corner & 1) == 0 ? meshBounds.min.x : meshBounds.max.x,
                    (corner & 2) == 0 ? meshBounds.min.y : meshBounds.max.y,
                    (corner & 4) == 0 ? meshBounds.min.z : meshBounds.max.z);
                Vector3 modelLocal = model.InverseTransformPoint(meshTransform.TransformPoint(point));
                if (!hasBounds)
                {
                    bounds = new Bounds(modelLocal, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(modelLocal);
                }
            }
        }

        if (!hasBounds) return Vector3.zero;

        Vector3 size = bounds.size;
        Vector3 center = bounds.center;
        int axis = 0;
        if (size.y >= size.x && size.y >= size.z) axis = 1;
        else if (size.z >= size.x && size.z >= size.y) axis = 2;

        float maxEnd = center[axis] + size[axis] * 0.5f;
        float minEnd = center[axis] - size[axis] * 0.5f;
        float tipCoordinate = Mathf.Abs(maxEnd) >= Mathf.Abs(minEnd) ? maxEnd : minEnd;

        Vector3 tip = center;
        tip[axis] = tipCoordinate;
        return tip;
    }
}
