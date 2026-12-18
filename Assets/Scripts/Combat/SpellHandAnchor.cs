using UnityEngine;

/// <summary>
/// Точка вылета магии от правой руки. Находит кость правой кисти Humanoid-рига
/// (fallback по именам костей) и создаёт дочерний SpellMuzzle у ладони.
/// Если руки нет, вызывающий код использует старый фолбэк впереди персонажа.
/// </summary>
[DisallowMultipleComponent]
public class SpellHandAnchor : MonoBehaviour
{
    private static readonly string[] FallbackBoneNames =
    {
        "R_wrist_joint", "RightHand", "rightHand", "R_hand", "RightLowerArm", "R_elbow_joint"
    };

    [Tooltip("Локальное смещение точки вылета от кисти: ладонь/кончики пальцев.")]
    [SerializeField] private Vector3 muzzleLocalOffset = new Vector3(0.06f, 0.02f, 0.06f);
    [SerializeField] private float muzzleLocalScale = 1f;

    private Transform hand;
    private Transform muzzle;
    private Animator animator;
    private bool initialized;

    public Transform Hand => hand;
    public Transform Muzzle => muzzle;
    public bool HasHand => hand != null && muzzle != null;
    public Vector3 MuzzleLocalOffset => muzzleLocalOffset;

    private void Awake()
    {
        EnsureInitialized();
    }

    /// <summary>Идемпотентная инициализация: нужна и в рантайме, и в EditMode-тестах.</summary>
    public void EnsureInitialized(Animator animatorOverride = null)
    {
        if (initialized && muzzle != null && muzzle.parent == hand) return;
        InitializeInternal(animatorOverride, null);
    }

    /// <summary>Явная инициализация с заданной кистью (для тестов и нестандартных ригов).</summary>
    public void Initialize(Transform handOverride = null, Animator animatorOverride = null)
    {
        InitializeInternal(animatorOverride, handOverride);
    }

    /// <summary>
    /// Позиция точки вылета. Возвращает false, если рука не найдена —
    /// тогда вызывающий использует старый muzzle впереди персонажа.
    /// </summary>
    public bool TryGetMuzzlePosition(out Vector3 position)
    {
        EnsureInitialized();
        if (muzzle != null)
        {
            position = muzzle.position;
            return true;
        }

        if (hand != null)
        {
            position = hand.TransformPoint(muzzleLocalOffset);
            return true;
        }

        position = transform.position;
        return false;
    }

    /// <summary>Направление каста: взгляд корня персонажа, а не локальной оси кисти.</summary>
    public Vector3 ResolveForward()
    {
        Transform root = transform.root != null ? transform.root : transform;
        Vector3 forward = root.forward;
        return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
    }

    private void InitializeInternal(Animator animatorOverride, Transform handOverride)
    {
        animator = animatorOverride != null ? animatorOverride : GetComponentInParent<Animator>();
        if (animator == null) animator = GetComponentInChildren<Animator>(true);

        hand = handOverride != null ? handOverride : ResolveHandBone(animator);
        if (hand == null)
        {
            muzzle = null;
            initialized = true;
            return;
        }

        CreateMuzzle();
        initialized = true;
    }

    private Transform ResolveHandBone(Animator source)
    {
        if (source != null && source.avatar != null && source.avatar.isHuman)
        {
            Transform bone = source.GetBoneTransform(HumanBodyBones.RightHand);
            if (bone == null) bone = source.GetBoneTransform(HumanBodyBones.RightLowerArm);
            if (bone != null) return bone;
        }

        Transform[] all = GetComponentsInChildren<Transform>(true);
        for (int nameIndex = 0; nameIndex < FallbackBoneNames.Length; nameIndex++)
        {
            string wanted = FallbackBoneNames[nameIndex];
            for (int i = 0; i < all.Length; i++)
            {
                Transform candidate = all[i];
                if (candidate == null || candidate == transform) continue;
                if (string.Equals(candidate.name, wanted, System.StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
        }

        return null;
    }

    private void CreateMuzzle()
    {
        if (muzzle != null && muzzle.parent == hand) return;
        if (muzzle != null) SafeDestroy(muzzle.gameObject);

        Transform existing = hand.Find("SpellMuzzle");
        if (existing != null)
        {
            muzzle = existing;
        }
        else
        {
            GameObject go = new GameObject("SpellMuzzle");
            go.transform.SetParent(hand, false);
            muzzle = go.transform;
        }

        muzzle.localPosition = muzzleLocalOffset;
        muzzle.localRotation = Quaternion.identity;
        muzzle.localScale = Vector3.one * Mathf.Max(0.01f, muzzleLocalScale);
    }

    private static void SafeDestroy(GameObject target)
    {
        if (target == null) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
