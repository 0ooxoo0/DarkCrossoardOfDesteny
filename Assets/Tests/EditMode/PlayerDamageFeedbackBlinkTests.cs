using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Мигание урон-фидбека: кувырок не мигает, а blink не трогает выключенные рендереры.
/// </summary>
public class PlayerDamageFeedbackBlinkTests
{
    private const string PlayerPrefabPath = "Assets/Player.prefab";

    private GameObject playerInstance;
    private PlayerDamageFeedback feedback;
    private PlayerHealth health;
    private MeshRenderer cubeRenderer;
    private SkinnedMeshRenderer characterRenderer;

    [SetUp]
    public void SetUp()
    {
        GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        Assert.That(prefab, Is.Not.Null, "Не найден префаб игрока: " + PlayerPrefabPath);

        playerInstance = Object.Instantiate(prefab);
        playerInstance.name = "PlayerDamageFeedbackBlinkTests_Player";

        feedback = playerInstance.GetComponent<PlayerDamageFeedback>();
        health = playerInstance.GetComponent<PlayerHealth>();
        Assert.That(feedback, Is.Not.Null, "На префабе игрока нет PlayerDamageFeedback.");
        Assert.That(health, Is.Not.Null, "На префабе игрока нет PlayerHealth.");

        cubeRenderer = FindRendererByName<MeshRenderer>(playerInstance.transform, "Cube");
        characterRenderer = playerInstance.GetComponentInChildren<SkinnedMeshRenderer>(true);
        Assert.That(cubeRenderer, Is.Not.Null, "В префабе игрока не найден MeshRenderer объекта Cube.");
        Assert.That(characterRenderer, Is.Not.Null, "В префабе игрока не найден SkinnedMeshRenderer персонажа.");
        Assert.That(cubeRenderer.enabled, Is.False, "Предусловие: рендерер Cube должен быть выключен в префабе.");

        health.EnsureInitialized();
        feedback.EnsureInitialized();
    }

    [TearDown]
    public void TearDown()
    {
        if (playerInstance != null)
            Object.DestroyImmediate(playerInstance);
    }

    [Test]
    public void Damage_DoesNotStartFullscreenFlash()
    {
        health.TakeDamage(new DamageInfo(5f, playerInstance, playerInstance.transform.position));
        feedback.TickForTests(0.05f);

        Assert.That(feedback.IsFlashActiveForTests, Is.False,
            "Урон по игроку не должен запускать полноэкранную вспышку.");
        Assert.That(feedback.FlashAlphaForTests, Is.LessThanOrEqualTo(0.06f),
            "Альфа полноэкранной заливки должна быть нулевой/минимальной.");
    }

    [Test]
    public void Blink_DoesNotEnableRenderersDisabledAtStart()
    {
        feedback.StartBlink(0.3f);
        feedback.TickForTests(0.1f);
        feedback.TickForTests(0.1f);
        feedback.StopBlink();

        Assert.That(cubeRenderer.enabled, Is.False,
            "Blink не должен включать рендереры, которые были выключены на старте (Cube — хитбокс кулака).");
        Assert.That(characterRenderer.enabled, Is.True,
            "После StopBlink видимые рендереры персонажа должны остаться включёнными.");
    }

    [Test]
    public void Invulnerability_DoesNotStartBlink()
    {
        health.SetInvulnerable(1f);
        feedback.TickForTests(0.1f);
        feedback.TickForTests(0.1f);

        Assert.That(feedback.IsBlinkActiveForTests, Is.False,
            "Неуязвимость (в т.ч. кувырок) сама по себе не должна запускать мигание модели.");
        Assert.That(cubeRenderer.enabled, Is.False,
            "Рендерер Cube не должен включаться от i-frames.");
    }

    [Test]
    public void StartBlink_TogglesVisibleRenderersAndRestores()
    {
        Assert.That(characterRenderer.enabled, Is.True, "Предусловие: рендерер персонажа включён.");

        feedback.StartBlink(1f);
        feedback.TickForTests(0.2f);

        Assert.That(characterRenderer.enabled, Is.False,
            "Во время blink видимый рендерер персонажа должен переключиться в выключенное состояние.");

        feedback.StopBlink();

        Assert.That(characterRenderer.enabled, Is.True,
            "После StopBlink рендерер персонажа должен вернуться в исходное включённое состояние.");
        Assert.That(cubeRenderer.enabled, Is.False,
            "StopBlink не должен включать Cube, который был выключен на старте.");
    }

    private static T FindRendererByName<T>(Transform root, string name) where T : Renderer
    {
        T[] renderers = root.GetComponentsInChildren<T>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].gameObject.name == name)
                return renderers[i];
        }

        return null;
    }
}
