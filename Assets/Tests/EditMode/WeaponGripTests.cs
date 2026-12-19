using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Хват меча и хитбокс по лезвию: калибровка Sword.asset, чистая математика
/// WeaponGripMath (поза модели/хитбокса), создание меча в правой руке и смена оружия.
/// </summary>
public class WeaponGripTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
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

    [Test]
    public void SwordAsset_GripCalibration_PlacesHitboxAlongBlade()
    {
        WeaponData sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Sword.asset");
        Assert.That(sword, Is.Not.Null);

        Assert.That(sword.useGripCalibration, Is.True, "Меч обязан использовать калибровку хвата.");
        Assert.That(sword.bladeLength, Is.GreaterThan(0.8f));
        Assert.That(sword.bladeRadius, Is.GreaterThan(0.02f));
        Assert.That(sword.gripPointLocal.sqrMagnitude, Is.GreaterThan(0.001f),
            "Точка хвата в модели должна быть задана (не в нуле/пивоте).");

        Vector3 bladeAxis = WeaponGripMath.ResolveBladeAxis(sword);
        Assert.That(Vector3.Angle(bladeAxis, Vector3.up), Is.LessThan(0.5f),
            "У SM_Wep_Sword_01 длинная ось модели — +Y, ось лезвия должна совпадать.");

        Vector3 center = WeaponGripMath.ComputeBladeCenterLocal(sword);
        Vector3 tip = WeaponGripMath.ComputeBladeTipLocal(sword);
        Vector3 size = WeaponGripMath.ComputeHitboxSize(sword);

        Assert.That(size.z, Is.EqualTo(sword.bladeLength).Within(0.001f),
            "Длина хитбокса обязана совпадать с длиной клинка.");
        Assert.That(size.x, Is.EqualTo(sword.bladeRadius * 2f).Within(0.001f));
        Assert.That(size.y, Is.EqualTo(sword.bladeRadius * 2f).Within(0.001f));

        Vector3 fromBaseToCenter = center - sword.bladeBaseLocal;
        Assert.That(Vector3.Dot(fromBaseToCenter.normalized, bladeAxis), Is.GreaterThan(0.999f),
            "Центр хитбокса должен лежать вдоль оси лезвия от гарды.");
        Assert.That(fromBaseToCenter.magnitude, Is.EqualTo(sword.bladeLength * 0.5f).Within(0.001f));
        Assert.That(Vector3.Distance(tip, sword.bladeBaseLocal), Is.EqualTo(sword.bladeLength).Within(0.001f));

        Quaternion hitboxRotation = WeaponGripMath.ComputeHitboxLocalRotation(sword);
        Assert.That(Vector3.Angle(hitboxRotation * Vector3.forward, bladeAxis), Is.LessThan(0.5f),
            "Локальная ось Z коробки хитбокса должна смотреть вдоль лезвия.");
    }

    [Test]
    public void WeaponGripMath_EstimateFromBounds_FindsBladeAxisAndGrip()
    {
        // Габариты SM_Wep_Sword_01 (по мешу/выпуклому коллайдеру): рукоять ближе к pivot, острие вверху.
        var bounds = new Bounds(new Vector3(0f, 0.48f, 0f), new Vector3(0.47f, 1.68f, 0.1f));
        WeaponGripMath.EstimateFromBounds(bounds, out Vector3 axis, out Vector3 grip,
            out Vector3 bladeBase, out float length);

        Assert.That(Vector3.Angle(axis, Vector3.up), Is.LessThan(0.5f));
        Assert.That(length, Is.InRange(0.9f, 1.4f), "Оценка длины клинка по bounds должна быть правдоподобной.");
        Assert.That(grip.y, Is.LessThan(bladeBase.y), "Точка хвата должна быть ближе к рукояти, чем начало клинка.");
        Assert.That(bladeBase.y, Is.LessThan(bounds.max.y));
        Assert.That(Mathf.Abs(grip.x), Is.LessThan(0.01f));
    }

    [Test]
    public void WeaponGripMath_ComputeModelPose_PutsHandleInHand_AndBladeAlongHandDirection()
    {
        WeaponData sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Sword.asset");
        Assert.That(sword, Is.Not.Null);

        Vector3 handBlade = new Vector3(0f, 0.2f, 1f).normalized;
        Vector3 handGuard = Vector3.right;
        WeaponGripMath.ComputeModelPose(sword, handBlade, handGuard,
            out Vector3 localPosition, out Quaternion localRotation, out Vector3 localScale);

        Assert.That(localScale, Is.EqualTo(Vector3.one));
        Vector3 bladeInHand = localRotation * WeaponGripMath.ResolveBladeAxis(sword);
        Vector3 guardInHand = localRotation * WeaponGripMath.ResolveGuardAxis(sword, WeaponGripMath.ResolveBladeAxis(sword));
        Assert.That(Vector3.Angle(bladeInHand, handBlade), Is.LessThan(0.5f),
            "Лезвие должно смотреть вдоль кисти.");
        Assert.That(Vector3.Angle(guardInHand, handGuard), Is.LessThan(0.5f),
            "Гарда должна идти по линии костяшек.");

        // Точка хвата модели после позы попадает ровно в origin кисти (+ gripLocalPosition).
        Vector3 gripInHandSpace = localPosition + localRotation * sword.gripPointLocal;
        Assert.That(Vector3.Distance(gripInHandSpace, sword.gripLocalPosition), Is.LessThan(0.001f),
            "Рукоять (gripPointLocal) должна ложиться в ладонь.");
    }

    [Test]
    public void WeaponManager_CreateSword_AlignsModelAndHitbox_InRightHand()
    {
        WeaponData sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Sword.asset");
        WeaponData fists = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Fists.asset");
        Assert.That(sword, Is.Not.Null);
        Assert.That(fists, Is.Not.Null);

        var host = Track(new GameObject("WeaponGripProbe"));
        var hand = new GameObject("R_wrist_joint");
        hand.transform.SetParent(host.transform, false);
        hand.transform.localPosition = new Vector3(0.3f, 1.2f, 0.1f);
        hand.transform.localRotation = Quaternion.identity;

        WeaponManager manager = host.AddComponent<WeaponManager>();
        SetField(manager, "rightHand", hand.transform);

        manager.EquipWeapon(sword);

        GameObject model = manager.WeaponModelInstance;
        Assert.That(model, Is.Not.Null, "CreateSword обязан создать модель меча в правой руке.");
        Assert.That(model.transform.parent, Is.EqualTo(hand.transform));
        Assert.That(model.transform.localScale.x, Is.GreaterThan(0.2f));

        Vector3 bladeWorld = model.transform.TransformDirection(WeaponGripMath.ResolveBladeAxis(sword));
        Assert.That(Vector3.Angle(bladeWorld, hand.transform.forward), Is.LessThan(1f),
            "Лезвие меча должно смотреть вперёд по кисти, а не вбок/вниз.");

        Vector3 gripWorld = model.transform.TransformPoint(sword.gripPointLocal);
        Assert.That(Vector3.Distance(gripWorld, hand.transform.position), Is.LessThan(0.02f),
            "Рукоять должна находиться в ладони (кисти).");

        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            Assert.That(collider.enabled, Is.False,
                "До начала удара коллайдеры модели/хитбокса выключены.");

        CombatHitbox hitbox = manager.SwordHitbox;
        Assert.That(hitbox, Is.Not.Null, "Хитбокс меча обязан быть создан.");
        BoxCollider box = hitbox.GetComponent<BoxCollider>();
        Assert.That(box, Is.Not.Null);
        Assert.That(box.size.z, Is.EqualTo(sword.bladeLength).Within(0.01f),
            "Длина хитбокса должна совпадать с длиной клинка.");
        Assert.That(box.size.x, Is.EqualTo(sword.bladeRadius * 2f).Within(0.01f));

        Vector3 expectedCenter = model.transform.TransformPoint(WeaponGripMath.ComputeBladeCenterLocal(sword));
        Assert.That(Vector3.Distance(hitbox.transform.position, expectedCenter), Is.LessThan(0.001f),
            "Хитбокс должен быть отцентрирован по лезвию.");
        Assert.That(Vector3.Angle(hitbox.transform.forward, bladeWorld), Is.LessThan(0.5f),
            "Хитбокс должен быть ориентирован вдоль лезвия.");

        // Смена оружия меч ↔ кулаки не ломается и пересоздаёт хитбокс при возврате меча.
        Assert.DoesNotThrow(() => manager.EquipWeapon(fists));
        Assert.That(manager.WeaponModelInstance, Is.Null);
        Assert.That(manager.CurrentWeapon.type, Is.EqualTo(WeaponType.Fists));

        manager.EquipWeapon(sword);
        Assert.That(manager.WeaponModelInstance, Is.Not.Null, "Повторная экипировка меча должна создать модель.");
        Assert.That(manager.SwordHitbox, Is.Not.Null);
        Vector3 secondBlade = manager.WeaponModelInstance.transform.TransformDirection(
            WeaponGripMath.ResolveBladeAxis(sword));
        Assert.That(Vector3.Angle(secondBlade, hand.transform.forward), Is.LessThan(1f));
    }

    [Test]
    public void WeaponGripMath_ComputeModelPoseForHand_WithRotatedHandAndParent_KeepsWorldBlade()
    {
        WeaponData sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Sword.asset");
        Assert.That(sword, Is.Not.Null);

        var parent = Track(new GameObject("GripParentProbe"));
        parent.transform.localRotation = Quaternion.Euler(12f, 38f, -9f);
        var hand = new GameObject("RotatedHandProbe");
        hand.transform.SetParent(parent.transform, false);
        hand.transform.localPosition = new Vector3(0.25f, 1.35f, -0.1f);
        hand.transform.localRotation = Quaternion.Euler(35f, 70f, -25f);

        // Мировое направление лезвия = линия кисть → костяшка (MiddleProximal - RightHand),
        // гарда — линия костяшек. Задаём их в мире, как это делает Humanoid-риг.
        Vector3 handWorld = hand.transform.position;
        Vector3 knuckleWorld = handWorld + (parent.transform.rotation * Quaternion.Euler(15f, -50f, 20f)) * Vector3.up * 0.09f;
        Vector3 worldBlade = (knuckleWorld - handWorld).normalized;
        Vector3 worldGuard = Vector3.Cross(worldBlade, parent.transform.up).normalized;
        Assert.That(worldBlade.sqrMagnitude, Is.GreaterThan(0.9f));

        WeaponGripMath.ComputeModelPoseForHand(sword, hand.transform, worldBlade, worldGuard,
            out Vector3 localPosition, out Quaternion localRotation, out Vector3 localScale);
        var model = new GameObject("RotatedSwordModelProbe");
        model.transform.SetParent(hand.transform, false);
        model.transform.localPosition = localPosition;
        model.transform.localRotation = localRotation;
        model.transform.localScale = localScale;

        Vector3 bladeWorld = model.transform.TransformDirection(WeaponGripMath.ResolveBladeAxis(sword));
        Vector3 guardWorld = model.transform.TransformDirection(
            WeaponGripMath.ResolveGuardAxis(sword, WeaponGripMath.ResolveBladeAxis(sword)));
        Assert.That(Vector3.Angle(bladeWorld, worldBlade), Is.LessThan(0.5f),
            "Мировая ось лезвия должна совпадать с линией кисть → костяшка при повёрнутой кисти и родителе.");
        Assert.That(Vector3.Angle(guardWorld, worldGuard), Is.LessThan(0.5f),
            "Гарда должна идти по линии костяшек в мире.");
        Vector3 gripWorld = model.transform.TransformPoint(sword.gripPointLocal);
        Assert.That(Vector3.Distance(gripWorld, handWorld), Is.LessThan(0.001f),
            "Рукоять остаётся в ладони (origin кисти) при любом повороте кисти/родителя.");
    }

    [Test]
    public void WeaponManager_CreateSword_RotatedHandAndParent_WorldBladeAndHitboxFollowHand()
    {
        WeaponData sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Sword.asset");
        WeaponData fists = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Fists.asset");
        Assert.That(sword, Is.Not.Null);
        Assert.That(fists, Is.Not.Null);

        var host = Track(new GameObject("RotatedWeaponGripProbe"));
        host.transform.localRotation = Quaternion.Euler(-8f, 24f, 6f);
        var hand = new GameObject("R_wrist_joint");
        hand.transform.SetParent(host.transform, false);
        hand.transform.localPosition = new Vector3(0.3f, 1.2f, 0.1f);
        hand.transform.localRotation = Quaternion.Euler(35f, 70f, -25f);

        WeaponManager manager = host.AddComponent<WeaponManager>();
        SetField(manager, "rightHand", hand.transform);

        manager.EquipWeapon(sword);
        GameObject model = manager.WeaponModelInstance;
        Assert.That(model, Is.Not.Null);
        Assert.That(model.transform.parent, Is.EqualTo(hand.transform));

        Vector3 expectedBlade = hand.transform.forward.normalized;
        Vector3 bladeWorld = model.transform.TransformDirection(WeaponGripMath.ResolveBladeAxis(sword));
        Assert.That(Vector3.Angle(bladeWorld, expectedBlade), Is.LessThan(1f),
            "Без Animator fallback-лезвие должно идти вдоль мировой forward-оси повёрнутой кисти.");
        Vector3 gripWorld = model.transform.TransformPoint(sword.gripPointLocal);
        Assert.That(Vector3.Distance(gripWorld, hand.transform.position), Is.LessThan(0.02f),
            "Рукоять должна находиться в ладони кисти с нетривиальным поворотом.");

        CombatHitbox hitbox = manager.SwordHitbox;
        Assert.That(hitbox, Is.Not.Null);
        Vector3 expectedCenter = model.transform.TransformPoint(WeaponGripMath.ComputeBladeCenterLocal(sword));
        Assert.That(Vector3.Distance(hitbox.transform.position, expectedCenter), Is.LessThan(0.001f));
        Assert.That(Vector3.Angle(hitbox.transform.forward, bladeWorld), Is.LessThan(0.5f),
            "Хитбокс должен совпадать с лезвием и при повёрнутой кисти.");

        // Смена оружия на кулаки и обратно с повёрнутой кистью не ломает модель.
        Assert.DoesNotThrow(() => manager.EquipWeapon(fists));
        Assert.That(manager.WeaponModelInstance, Is.Null);
        manager.EquipWeapon(sword);
        Assert.That(manager.WeaponModelInstance, Is.Not.Null);
        Vector3 secondBlade = manager.WeaponModelInstance.transform.TransformDirection(
            WeaponGripMath.ResolveBladeAxis(sword));
        Assert.That(Vector3.Angle(secondBlade, expectedBlade), Is.LessThan(1f));
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, Private);
        Assert.That(field, Is.Not.Null, "Не найдено поле " + name);
        field.SetValue(target, value);
    }
}
