using UnityEngine;

/// <summary>
/// Звук получения урона, смерти и возрождения игрока. Подписывается на
/// события PlayerHealth; смерть дополнительно даёт музыкальный стингер.
/// </summary>
[DisallowMultipleComponent]
public class PlayerAudioFeedback : MonoBehaviour
{
    private const float HurtCooldown = 0.15f;

    private PlayerHealth health;
    private float lastHurt = -10f;
    private int lastDeathFrame = -1;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
    }

    private void OnEnable()
    {
        if (health == null) return;
        health.OnDamaged += HandleDamaged;
        health.OnDied += HandleDied;
        health.OnRespawned += HandleRespawned;
    }

    private void OnDisable()
    {
        if (health == null) return;
        health.OnDamaged -= HandleDamaged;
        health.OnDied -= HandleDied;
        health.OnRespawned -= HandleRespawned;
    }

    private void HandleDamaged(DamageInfo info)
    {
        if (Time.unscaledTime - lastHurt < HurtCooldown) return;
        lastHurt = Time.unscaledTime;
        AudioService.EnsureExists().Play("combat.hurt.player");
    }

    private void HandleDied()
    {
        // CombatAudio уже мог сыграть смерть в этом же кадре — не дублируем.
        if (Time.frameCount == lastDeathFrame) return;
        lastDeathFrame = Time.frameCount;

        AudioService.EnsureExists().Play("combat.death.player");
        if (MusicDirector.Instance != null) MusicDirector.Instance.PlayStinger("music.death");
    }

    private void HandleRespawned()
    {
        AudioService.EnsureExists().Play("ui.respawn");
    }
}