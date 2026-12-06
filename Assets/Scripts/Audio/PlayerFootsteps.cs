using UnityEngine;

/// <summary>
/// Шаги, прыжок, приземление и кувырок. Состояния читаются у PlayerController,
/// поэтому геймплейный код не меняется: только наблюдение за его флагами.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerController))]
public class PlayerFootsteps : MonoBehaviour
{
    [SerializeField, Min(0.05f)] private float walkInterval = 0.45f;
    [SerializeField, Min(0.05f)] private float runInterval = 0.32f;
    [SerializeField, Min(0f)] private float runSpeedThreshold = 4f;

    private PlayerController controller;
    private Vector3 lastPosition;
    private float nextStep;
    private bool wasJumping;
    private bool wasDodging;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
        lastPosition = transform.position;
    }

    private void Update()
    {
        AudioService service = AudioService.Instance;
        if (service == null || controller == null) return;

        ObserveTransitions(service);
        TickFootsteps(service);
    }

    private void ObserveTransitions(AudioService service)
    {
        bool jumping = controller.IsJumping;
        bool dodging = controller.IsDodging;

        if (jumping && !wasJumping) service.Play("movement.jump");
        if (!jumping && wasJumping) service.Play("movement.land");
        if (dodging && !wasDodging) service.Play("movement.dodge");

        wasJumping = jumping;
        wasDodging = dodging;
    }

    private void TickFootsteps(AudioService service)
    {
        // Скорость по фактическому смещению: подходит и для BaseMove, и для подхода к луту,
        // и не зависит от NavMeshAgent, которого у игрока больше нет.
        Vector3 delta = transform.position - lastPosition;
        lastPosition = transform.position;

        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        float speed = delta.magnitude / dt;
        if (speed > 40f) speed = 0f;

        if (speed < 0.6f)
        {
            nextStep = 0f;
            return;
        }

        if (controller.IsJumping || controller.IsDodging) return;
        if (Time.unscaledTime < nextStep) return;

        nextStep = Time.unscaledTime + (speed > runSpeedThreshold ? runInterval : walkInterval);
        service.Play(ResolveSurfaceId(), Random.Range(0.5f, 0.7f));
    }

    private string ResolveSurfaceId()
    {
        Vector3 origin = transform.position + Vector3.up * 0.2f;
        if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 0.6f, ~0, QueryTriggerInteraction.Ignore))
            return "footstep.generic";

        string materialName = hit.collider.sharedMaterial != null ? hit.collider.sharedMaterial.name : string.Empty;
        string tag = hit.collider.tag;

        if (Contains(materialName, "sand") || Contains(tag, "sand")) return "footstep.sand";
        if (Contains(materialName, "stone") || Contains(materialName, "rock") || Contains(tag, "stone")) return "footstep.stone";
        return "footstep.generic";
    }

    private static bool Contains(string value, string token)
    {
        return !string.IsNullOrEmpty(value) && value.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }
}