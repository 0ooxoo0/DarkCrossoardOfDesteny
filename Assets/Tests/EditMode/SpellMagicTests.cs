using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Магия от руки: SpellMuzzle у кисти, вылет снаряда из spec.SpawnPoint,
/// огонь в руке (нормализация костра и вкл/выкл по прицелу/касту).
/// </summary>
public class SpellMagicTests
{
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }

        created.Clear();
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    private static AbilityData CreateMagicAbility()
    {
        var ability = ScriptableObject.CreateInstance<AbilityData>();
        ability.name = "SpellHandTestAbility";
        ability.type = AbilityType.Magic;
        ability.delivery = AbilityDelivery.Projectile;
        ability.magicRange = 20f;
        ability.magicRadius = 1.5f;
        ability.magicSpawnDistance = 1.5f;
        ability.speed = 20f;
        ability.lifetime = 2f;
        return ability;
    }

    [Test]
    public void SpellHandAnchor_CreatesMuzzleAtRightHandBone_AndAbilitySpecUsesIt()
    {
        var host = Track(new GameObject("SpellHandAnchorProbe"));
        host.transform.position = new Vector3(1f, 0f, 2f);

        var hand = new GameObject("R_wrist_joint");
        hand.transform.SetParent(host.transform, false);
        hand.transform.localPosition = new Vector3(0.3f, 1.2f, 0.1f);
        hand.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);

        SpellHandAnchor anchor = host.AddComponent<SpellHandAnchor>();
        anchor.Initialize(hand.transform);

        Assert.That(anchor.HasHand, Is.True, "SpellHandAnchor обязан найти/принять кисть.");
        Assert.That(anchor.Muzzle, Is.Not.Null, "SpellMuzzle должен быть создан под кистью.");
        Assert.That(anchor.Muzzle.parent, Is.EqualTo(hand.transform));
        Vector3 offset = anchor.Muzzle.localPosition;
        Assert.That(offset.x, Is.EqualTo(0.06f).Within(0.001f));
        Assert.That(offset.y, Is.EqualTo(0.02f).Within(0.001f));
        Assert.That(offset.z, Is.EqualTo(0.06f).Within(0.001f));

        AbilitySystem abilities = host.AddComponent<AbilitySystem>();
        AbilityData ability = Track(CreateMagicAbility());

        Vector3 muzzle = abilities.ResolveMuzzle(ability);
        Assert.That(Vector3.Distance(muzzle, hand.transform.position), Is.LessThanOrEqualTo(0.35f),
            "Точка вылета магии должна быть у кисти правой руки.");

        MagicSpellSpec spec = abilities.BuildSpellSpec(ability, new Vector3(5f, 1f, 8f));
        Assert.That(Vector3.Distance(spec.SpawnPoint, muzzle), Is.LessThan(0.001f),
            "BuildSpellSpec.SpawnPoint обязан совпадать с точкой вылета от руки.");
    }

    [Test]
    public void SpellHandAnchor_WithoutHand_UsesLegacyMuzzleFallback()
    {
        var host = Track(new GameObject("SpellHandFallbackProbe"));
        host.transform.position = Vector3.zero;
        host.transform.rotation = Quaternion.identity;

        AbilitySystem abilities = host.AddComponent<AbilitySystem>();
        AbilityData ability = Track(CreateMagicAbility());
        ability.magicSpawnDistance = 1.5f;

        Vector3 muzzle = abilities.ResolveMuzzle(ability);
        Assert.That(muzzle.z, Is.EqualTo(1.5f).Within(0.05f),
            "Без руки должен остаться старый вылет впереди персонажа.");
        Assert.That(muzzle.y, Is.EqualTo(1.2f).Within(0.05f));
    }

    [Test]
    public void MagicProjectile_LaunchesFromSpecSpawnPoint()
    {
        var projectileHost = Track(new GameObject("ProjectileSpawnProbe"));
        projectileHost.transform.position = new Vector3(5f, 5f, 5f);
        MagicProjectile projectile = projectileHost.AddComponent<MagicProjectile>();

        var spec = new MagicSpellSpec
        {
            Delivery = AbilityDelivery.Projectile,
            SpawnPoint = new Vector3(1.2f, 1.4f, 2.3f),
            AimPoint = new Vector3(1.2f, 1.4f, 12.3f),
            Speed = 10f,
            Radius = 1f,
            Lifetime = 1f,
            Layers = ~0,
            CollisionLayers = ~0
        };

        projectile.Launch(spec, false);

        Assert.That(Vector3.Distance(projectileHost.transform.position, spec.SpawnPoint), Is.LessThan(0.001f),
            "Снаряд обязан стартовать из spec.SpawnPoint, а не из позиции инстанса.");
    }

    [Test]
    public void SpellHandVfx_NormalizesBlueFirePrefab_ForHandUse()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Magic/Fire/Blue Fire.prefab");
        Assert.That(prefab, Is.Not.Null, "Не найден Blue Fire.prefab.");

        GameObject instance = Track(Object.Instantiate(prefab));
        SpellHandVfx.ConfigureInstance(instance);

        Assert.That(instance.transform.localScale.x, Is.InRange(0.07f, 0.10f),
            "Огонь в руке должен быть маленьким (0.07–0.10), а не костром.");
        Assert.That(instance.transform.localPosition, Is.EqualTo(Vector3.zero));

        string[] disabled = { "Smoke", "DistortionSmoke", "BackgroundFire" };
        for (int i = 0; i < disabled.Length; i++)
        {
            Transform child = FindDeep(instance.transform, disabled[i]);
            Assert.That(child, Is.Not.Null, "В Blue Fire нет ожидаемого узла " + disabled[i]);
            Assert.That(child.gameObject.activeSelf, Is.False,
                "Тяжёлый узел " + disabled[i] + " не должен гореть в руке.");
        }

        int activeSystems = 0;
        foreach (ParticleSystem system in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (!system.gameObject.activeInHierarchy) continue;
            activeSystems++;
            ParticleSystem.MainModule main = system.main;
            Assert.That(main.maxParticles, Is.LessThanOrEqualTo(80),
                "maxParticles огня в руке должен быть ограничен 60–80.");
            Assert.That(main.playOnAwake, Is.False, "playOnAwake должен быть выключен.");
            Assert.That(main.loop, Is.False, "loop должен быть выключен.");
        }

        Assert.That(activeSystems, Is.GreaterThan(0), "В руке должен остаться хотя бы один активный PS огня.");
    }

    [Test]
    public void SpellHandVfx_EmitsOnlyWhileAimingOrCasting_AndIsBlockedWhenDeadOrPaused()
    {
        Assert.That(SpellHandVfx.ShouldEmit(false, false, false), Is.False);
        Assert.That(SpellHandVfx.ShouldEmit(true, false, false), Is.True);
        Assert.That(SpellHandVfx.ShouldEmit(false, true, false), Is.True);
        Assert.That(SpellHandVfx.ShouldEmit(true, true, true), Is.False,
            "В блокировке (смерть/медитация/панель) огонь обязан гаснуть.");

        GameObject blueFire = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Magic/Fire/Blue Fire.prefab");
        Assert.That(blueFire, Is.Not.Null);

        var host = Track(new GameObject("SpellHandVfxProbe"));
        var hand = new GameObject("R_wrist_joint");
        hand.transform.SetParent(host.transform, false);
        hand.transform.localPosition = new Vector3(0.25f, 1.15f, 0f);

        SpellHandAnchor anchor = host.AddComponent<SpellHandAnchor>();
        anchor.Initialize(hand.transform);
        SpellHandVfx vfx = host.AddComponent<SpellHandVfx>();
        vfx.Initialize(anchor, blueFire);

        vfx.TickForTests(0.1f, false, false);
        Assert.That(vfx.IsEmitting, Is.False);
        Assert.That(vfx.Instance, Is.Null, "Вне прицела/каста огонь не должен даже создаваться.");

        vfx.TickForTests(0.1f, true, false);
        Assert.That(vfx.IsEmitting, Is.True, "В прицеле огонь в руке обязан гореть.");
        Assert.That(vfx.Instance, Is.Not.Null);
        Assert.That(vfx.Instance.transform.parent, Is.EqualTo(anchor.Muzzle));
        Assert.That(vfx.Instance.transform.localScale.x, Is.InRange(0.07f, 0.10f));

        GameObject firstInstance = vfx.Instance;
        vfx.TickForTests(0.1f, false, false);
        Assert.That(vfx.IsEmitting, Is.False, "После выхода из прицела огонь гаснет.");
        Assert.That(vfx.Instance, Is.SameAs(firstInstance), "Инстанс огня переиспользуется, а не создаётся каждый раз.");

        vfx.NotifyCast(0.5f);
        vfx.TickForTests(0.1f, false, false);
        Assert.That(vfx.IsEmitting, Is.True, "Коротко после каста огонь ещё виден.");
        vfx.TickForTests(0.6f, false, false);
        Assert.That(vfx.IsEmitting, Is.False, "Окно каста истекло — огонь гаснет.");

        vfx.NotifyCast(0.5f);
        vfx.TickForTests(0.1f, true, true);
        Assert.That(vfx.IsEmitting, Is.False, "Блокировка гасит огонь даже в прицеле.");
    }

    [Test]
    public void PlayerPrefab_HasSpellHandVfxWithBlueFire()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player.prefab");
        Assert.That(prefab, Is.Not.Null);

        SpellHandVfx vfx = prefab.GetComponent<SpellHandVfx>();
        Assert.That(vfx, Is.Not.Null, "На игроке должен быть SpellHandVfx для огня в руке.");

        var serialized = new SerializedObject(vfx);
        SerializedProperty prefabProperty = serialized.FindProperty("handFirePrefab");
        Assert.That(prefabProperty, Is.Not.Null);
        GameObject handFire = prefabProperty.objectReferenceValue as GameObject;
        Assert.That(handFire, Is.Not.Null, "Не задан префаб огня в руке.");
        Assert.That(AssetDatabase.GetAssetPath(handFire), Is.EqualTo("Assets/Magic/Fire/Blue Fire.prefab"));
    }

    [Test]
    public void SpellAbilities_CastAnimationPointsToValidSpellCastClip()
    {
        string[] names = { "Fireball", "MagicBurst", "PoisonCloud", "FireTornado" };
        for (int i = 0; i < names.Length; i++)
        {
            AbilityData ability = AssetDatabase.LoadAssetAtPath<AbilityData>(
                "Assets/Combat/Abilities/" + names[i] + ".asset");
            Assert.That(ability, Is.Not.Null, "Не найден ассет " + names[i]);
            Assert.That(ability.castAnimation, Is.Not.Null,
                names[i] + ": castAnimation обязан ссылаться на реальный клип SpellCast.");
            Assert.That(ability.castAnimation.name, Is.EqualTo("SpellCast"),
                names[i] + ": castAnimation должен быть клипом SpellCast.");
            string clipPath = AssetDatabase.GetAssetPath(ability.castAnimation);
            Assert.That(clipPath, Does.EndWith("SpellCast.fbx"),
                names[i] + ": клип каста должен браться из SpellCast.fbx.");
        }

        foreach (string guid in AssetDatabase.FindAssets("t:AbilityData", new[] { "Assets/Combat/Abilities" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            AbilityData ability = AssetDatabase.LoadAssetAtPath<AbilityData>(path);
            if (ability == null || ability.castAnimation == null) continue;
            Assert.That(ability.castAnimation.length, Is.GreaterThan(0f),
                path + ": битая ссылка castAnimation (клип без длины).");
            Assert.That(ability.castAnimation.name, Is.Not.Empty);
        }
    }

    [Test]
    public void PlayerCombatController_HasCastLayersWithLocalHumanoidClips()
    {
        UnityEditor.Animations.AnimatorController controller =
            AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(
                "Assets/Animations/Combat/PlayerCombat.controller");
        Assert.That(controller, Is.Not.Null);

        int castAim = FindLayer(controller, SpellCastAnimator.CastAimLayerName);
        int cast = FindLayer(controller, SpellCastAnimator.CastLayerName);
        Assert.That(castAim, Is.GreaterThanOrEqualTo(0), "В PlayerCombat.controller нет слоя CastAim.");
        Assert.That(cast, Is.GreaterThanOrEqualTo(0), "В PlayerCombat.controller нет слоя Cast.");
        Assert.That(controller.layers[castAim].defaultWeight, Is.EqualTo(0f).Within(0.0001f),
            "Слой CastAim должен стартовать с весом 0.");
        Assert.That(controller.layers[cast].defaultWeight, Is.EqualTo(0f).Within(0.0001f),
            "Слой Cast должен стартовать с весом 0.");
        Assert.That(controller.layers[castAim].avatarMask, Is.Not.Null,
            "У слоя CastAim обязана быть маска верхней части тела.");
        Assert.That(controller.layers[cast].avatarMask, Is.Not.Null,
            "У слоя Cast обязана быть маска верхней части тела.");

        var aimState = controller.layers[castAim].stateMachine.defaultState;
        var castState = controller.layers[cast].stateMachine.defaultState;
        Assert.That(aimState, Is.Not.Null);
        Assert.That(castState, Is.Not.Null);
        Assert.That(aimState.motion, Is.Not.Null, "Состояние CastingLoop без клипа.");
        Assert.That(castState.motion, Is.Not.Null, "Состояние SpellCast без клипа.");
        Assert.That(aimState.motion.name, Is.EqualTo("CastingLoop"));
        Assert.That(castState.motion.name, Is.EqualTo("SpellCast"));
        Assert.That(AssetDatabase.GetAssetPath(aimState.motion), Does.EndWith("CastingLoop.fbx"));
        Assert.That(AssetDatabase.GetAssetPath(castState.motion), Does.EndWith("SpellCast.fbx"));
    }

    [Test]
    public void SpellCastAnimator_StepsWeightsAndReusesController()
    {
        Assert.That(SpellCastAnimator.StepWeight(0f, 1f, 8f, 0.05f), Is.EqualTo(0.4f).Within(0.001f));
        Assert.That(SpellCastAnimator.StepWeight(0.95f, 1f, 8f, 0.05f), Is.EqualTo(1f).Within(0.001f));
        Assert.That(SpellCastAnimator.StepWeight(0.3f, 1f, 8f, 0.05f), Is.EqualTo(0.7f).Within(0.001f));

        RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
            "Assets/Animations/Combat/PlayerCombat.controller");
        AbilityData fireball = AssetDatabase.LoadAssetAtPath<AbilityData>("Assets/Combat/Abilities/Fireball.asset");
        Assert.That(controller, Is.Not.Null);
        Assert.That(fireball, Is.Not.Null);
        AnimationClip spellCast = fireball.castAnimation;
        Assert.That(spellCast, Is.Not.Null, "Клип SpellCast не импортирован.");

        var host = Track(new GameObject("SpellCastAnimatorProbe"));
        Animator animator = host.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        SpellCastAnimator castAnimator = host.AddComponent<SpellCastAnimator>();

        castAnimator.EnsureInitialized();
        Assert.That(castAnimator.HasCastLayers, Is.True,
            "SpellCastAnimator обязан найти слои CastAim/Cast в PlayerCombat.controller.");
        Assert.That(castAnimator.CastAimLayerIndex, Is.GreaterThanOrEqualTo(0));
        Assert.That(castAnimator.CastLayerIndex, Is.GreaterThanOrEqualTo(castAnimator.CastAimLayerIndex));
        Assert.That(animator.runtimeAnimatorController, Is.SameAs(controller),
            "SpellCastAnimator не должен подменять runtimeAnimatorController.");

        castAnimator.TickForTests(0.05f, true, false);
        Assert.That(castAnimator.AimWeight, Is.EqualTo(0.4f).Within(0.001f),
            "Вес CastAim растёт плавно (8/с) при прицеле.");
        for (int i = 0; i < 20; i++) castAnimator.TickForTests(0.05f, true, false);
        Assert.That(castAnimator.AimWeight, Is.EqualTo(1f).Within(0.001f));

        for (int i = 0; i < 20; i++) castAnimator.TickForTests(0.05f, false, false);
        Assert.That(castAnimator.AimWeight, Is.EqualTo(0f).Within(0.001f),
            "После выхода из прицела вес CastAim плавно возвращается к 0.");

        Assert.That(castAnimator.CanPlay(spellCast), Is.True);
        Assert.That(castAnimator.PlayCast(spellCast), Is.True);
        Assert.That(castAnimator.IsCastPlaying, Is.True);
        Assert.That(castAnimator.CastWeight, Is.EqualTo(1f).Within(0.001f));
        Assert.That(animator.runtimeAnimatorController, Is.SameAs(controller),
            "Каст не создаёт новый контроллер и не заменяет базовый.");

        castAnimator.TickForTests(0.05f, false, true);
        Assert.That(castAnimator.CastWeight, Is.LessThan(1f),
            "В блокировке (пауза/смерть) вес каста спадает.");

        castAnimator.PlayCast(null);
        for (int i = 0; i < 200; i++) castAnimator.TickForTests(0.05f, false, false);
        Assert.That(castAnimator.IsCastPlaying, Is.False, "Одноразовый каст обязан завершаться.");
        Assert.That(castAnimator.CastWeight, Is.EqualTo(0f).Within(0.001f));
        Assert.That(animator.runtimeAnimatorController, Is.SameAs(controller),
            "После каста контроллер остаётся прежним (без override-утечек).");
    }

    [Test]
    public void SpellCastAnimator_WithoutCastLayers_GracefullyFallsBack()
    {
        var host = Track(new GameObject("SpellCastAnimatorNoLayers"));
        host.AddComponent<Animator>();
        SpellCastAnimator castAnimator = host.AddComponent<SpellCastAnimator>();

        castAnimator.EnsureInitialized();
        Assert.That(castAnimator.HasCastLayers, Is.False);
        Assert.That(castAnimator.PlayCast(null), Is.False);
        Assert.That(castAnimator.CanPlay(null), Is.False);
        Assert.DoesNotThrow(() => castAnimator.TickForTests(0.1f, true, false));
    }

    private static int FindLayer(UnityEditor.Animations.AnimatorController controller, string name)
    {
        for (int i = 0; i < controller.layers.Length; i++)
        {
            if (controller.layers[i].name == name) return i;
        }

        return -1;
    }

    private static Transform FindDeep(Transform root, string name)
    {
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name == name) return all[i];
        }

        return null;
    }
}
