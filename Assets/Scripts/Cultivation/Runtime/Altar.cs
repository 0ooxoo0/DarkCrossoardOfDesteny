using DarkCrossroad.World;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Алтарь Дао: пока игрок внутри объёма — разрешена смена Дао (`DaoSystem.SetNearAltar`),
/// по E открывается панель культивации, а `MeditationZone` на этом же объекте даёт ×2 к медитации.
/// Компонент аддитивный: существующие системы не меняет, только вызывает их публичный API.
/// </summary>
[DisallowMultipleComponent]
public class Altar : MonoBehaviour
{
    [Header("Ссылки (необязательно — найдутся сами)")]
    [SerializeField] private DaoSystem dao;
    [SerializeField] private QiComponent qi;

    [Header("Взаимодействие")]
    [SerializeField] private bool openCultivationPanelOnUse = true;
    [Tooltip("Клавиша открытия панели культивации, пока игрок стоит у алтаря.")]
    [SerializeField] private KeyCode useKey = KeyCode.E;

    [Header("Медитация")]
    [Tooltip("Добавить дочернюю зону медитации вокруг алтаря (×2 к скорости и безопасность).")]
    [SerializeField] private bool addMeditationZone = true;
    [Tooltip("Радиус безопасной зоны медитации вокруг алтаря. Должен покрывать стартовую площадку рядом с алтарём.")]
    [SerializeField, Min(1f)] private float meditationSafeZoneRadius = 5.5f;
    [SerializeField, Min(1f)] private float meditationMultiplier = 2f;

    [Header("Индикация (опционально)")]
    [Tooltip("Префаб VFX активации (All In 1 Vfx Toolkit). Пусто — только свет и лог.")]
    [SerializeField] private GameObject activateVfxPrefab;
    [SerializeField] private Light altarLight;

    [Header("Препятствие")]
    [Tooltip("Радиус, в который не пускает движение. 0 — алтарь не блокирует (не рекомендуется).")]
    [SerializeField, Min(0f)] private float obstacleRadius = 1.1f;

    private bool playerInside;
    private int obstacleOwner = -1;
    private StaticObstacleMap obstacleMap;

    public bool PlayerInside => playerInside;
    public DaoSystem Dao => dao;

    private void Awake()
    {
        EnsureTrigger();
        EnsureMeditationZone();
    }

    /// <summary>
    /// Безопасная зона медитации — отдельный дочерний триггер-шар вокруг алтаря,
    /// чтобы покрывать стартовую площадку (игрок появляется в ~4 м от алтаря),
    /// не расширяя при этом радиус взаимодействия E с самим алтарём.
    /// </summary>
    private void EnsureMeditationZone()
    {
        if (!addMeditationZone) return;

        MeditationZone zone = GetComponentInChildren<MeditationZone>(true);
        if (zone == null)
        {
            var zoneGo = new GameObject("Meditation Safe Zone");
            zoneGo.transform.SetParent(transform, false);
            zoneGo.transform.localPosition = new Vector3(0f, 1f, 0f);

            SphereCollider sphere = zoneGo.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = Mathf.Max(1f, meditationSafeZoneRadius);

            zone = zoneGo.AddComponent<MeditationZone>();
        }

        zone.SetMultiplier(meditationMultiplier);
    }

    /// <summary>
    /// Регистрирует алтарь как статическое препятствие. Start, а не Awake: WorldBootstrap
    /// очищает общую карту в своём Awake, и регистрация из Awake была бы стёрта.
    /// </summary>
    private void Start()
    {
        if (obstacleRadius <= 0f) return;

        obstacleMap = StaticObstacleMap.Shared;
        obstacleOwner = obstacleMap.CreateOwner();
        obstacleMap.AddCircle(obstacleOwner, transform.position.x, transform.position.z, obstacleRadius,
            transform.position.y, 2f);
    }

    private void Update()
    {
        if (!playerInside) return;
        if (!openCultivationPanelOnUse) return;
        if (!CultivationInput.Pressed(InputActionIds.Interact, Key.E, useKey)) return;

        CultivationUIRoot ui = CultivationUIRoot.Instance;
        if (ui == null || ui.CultivationPanel == null)
        {
            Debug.Log("[Altar] Панель культивации ещё не собрана (CultivationBootstrap не отработал).");
            return;
        }

        // Если в этом же кадре уже открылась другая панель (например, печь алхимии),
        // не открываем поверх неё вторую.
        if (ui.IsInputBlocked) return;

        ui.CultivationPanel.Open();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsPlayer(other)) return;

        playerInside = true;
        ResolveReferences(other);
        ApplyAltarState(true);
    }

    private void OnTriggerExit(Collider other)
    {
        if (!IsPlayer(other)) return;

        playerInside = false;
        ApplyAltarState(false);
    }

    private void OnDisable()
    {
        if (!playerInside) return;
        playerInside = false;
        ApplyAltarState(false);
    }

    private void OnDestroy()
    {
        if (dao != null) dao.SetNearAltar(false);

        if (obstacleMap != null && obstacleOwner >= 0)
        {
            obstacleMap.ReleaseOwner(obstacleOwner);
            obstacleOwner = -1;
            obstacleMap = null;
        }
    }

    /// <summary>Внешние системы (телепорт, катсцена) могут включить/выключить близость вручную.</summary>
    public void SetPlayerInside(bool value)
    {
        playerInside = value;
        ApplyAltarState(value);
    }

    private void ApplyAltarState(bool active)
    {
        if (dao != null) dao.SetNearAltar(active);
        if (altarLight != null) altarLight.enabled = active;

        if (!active) return;

        if (activateVfxPrefab != null)
        {
            GameObject vfx = Instantiate(activateVfxPrefab, transform.position + Vector3.up, Quaternion.identity);
            Destroy(vfx, 4f);
        }

        Debug.Log("[Altar] Смена Дао разрешена. E — панель культивации, B — медитация (×" +
                  meditationMultiplier.ToString("0.#") + ").");
    }

    private void ResolveReferences(Collider other)
    {
        if (dao == null) dao = other.GetComponentInParent<DaoSystem>();
        if (dao == null) dao = FindFirstObjectByType<DaoSystem>();
        if (qi == null) qi = other.GetComponentInParent<QiComponent>();
    }

    private void EnsureTrigger()
    {
        Collider trigger = GetComponent<Collider>();
        if (trigger == null) trigger = gameObject.AddComponent<BoxCollider>();
        if (!trigger.isTrigger) trigger.isTrigger = true;

        // У игрока NavMeshAgent без Rigidbody — без кинематического тела OnTriggerEnter не сработает.
        if (GetComponent<Rigidbody>() == null)
        {
            Rigidbody body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }
    }

    private static bool IsPlayer(Collider other)
    {
        if (other == null) return false;
        return other.GetComponentInParent<PlayerController>() != null;
    }
}
