using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Прицел магии: кольцо зоны только при опоре, точка прицела без земли не
/// подменяется землёй под кастером, cancelKey = Escape и Esc в прицеле
/// не открывает паузу.
/// </summary>
public class MagicAimPolicyTests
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
    public void RingVisibility_ShowsRingOnlyWithRealGroundSupport()
    {
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Crosshair, true, 0.3f), Is.True);
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Crosshair, true, 1.2f), Is.False,
            "Для Crosshair кольцо только если точка взрыва у земли (|ΔY| ≤ 0.9 м).");
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Crosshair, false, 0f), Is.False,
            "При отсутствии опоры кольцо не рисуется.");
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Arc, true, 0.89f), Is.True);
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Arc, true, 1.0f), Is.False);
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Arc, false, 0f), Is.False);
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.GroundArea, true, 5f), Is.True,
            "Для GroundArea достаточно найденной опоры в радиусе зоны.");
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.GroundArea, false, 0f), Is.False,
            "В небе/над пропастью наземная зона не рисуется.");
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.None, true, 0f), Is.False);

        // C6-09: цель (манекен/враг) на 1.2 м над землёй — кольцо под ногами цели.
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Crosshair, true, 1.2f, true), Is.True,
            "Кольцо под целью на высоте 1.2 м должно показываться на земле.");
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Arc, true, 1.3f, true), Is.True);
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Crosshair, true, 1.2f, false), Is.False,
            "Без цели высокая точка в воздухе по-прежнему без кольца.");
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Crosshair, true, 3.5f, true), Is.False,
            "Слишком высоко над землёй цель не проецирует кольцо.");
        Assert.That(MagicAimPreviewPolicy.IsGroundSupportComplete(12, 12), Is.True);
        Assert.That(MagicAimPreviewPolicy.IsGroundSupportComplete(11, 12), Is.False,
            "При отсутствии опоры хотя бы под одним сегментом радиуса кольцо скрывается.");
        Assert.That(MagicAimPreviewPolicy.IsGroundSupportComplete(4, 0), Is.False);
    }

    [Test]
    public void RingGroundSupport_SnapsUnderRaisedTarget_AndRequiresFullRadiusSupport()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var plane = Track(GameObject.CreatePrimitive(PrimitiveType.Plane));
        plane.transform.position = Vector3.zero;
        plane.transform.localScale = Vector3.one; // 10×10 м
        Physics.SyncTransforms();

        // Точка попадания в цель на высоте 1.2 м проецируется на землю под ней.
        Vector3 impact = new Vector3(0f, 1.2f, 0f);
        bool snapped = AimResolver.TrySnapToGround(impact, 6f, ~0, null, out Vector3 groundPoint);
        Assert.That(snapped, Is.True);
        Assert.That(groundPoint.y, Is.EqualTo(0f).Within(0.05f));
        Assert.That(MagicAimPreviewPolicy.RingVisibility(MagicAimMode.Crosshair, true,
            Mathf.Abs(groundPoint.y - impact.y), true), Is.True);

        // Полная опора по радиусу: в центре плоскости — да, у края (часть окружности вне плоскости) — нет.
        var previewHost = Track(new GameObject("RingSupportProbe"));
        var preview = previewHost.AddComponent<MagicAimPreview>();
        Assert.That(preview, Is.Not.Null);
        bool centerSupport = (bool)Invoke(preview, "HasGroundSupport",
            new Vector3(0f, 0f, 0f), 1f, (LayerMask)~0, new Vector3(0f, 0f, 0f));
        Assert.That(centerSupport, Is.True, "На ровной земле вся окружность радиуса имеет опору.");
        bool edgeSupport = (bool)Invoke(preview, "HasGroundSupport",
            new Vector3(4.8f, 0f, 0f), 1f, (LayerMask)~0, new Vector3(0f, 0f, 0f));
        Assert.That(edgeSupport, Is.False, "У края обрыва кольцо не должно висеть в воздухе.");
    }

    [Test]
    public void PlayerPrefab_MagicAimCancelKey_IsEscape_AndNoneNormalizesToEscape()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player.prefab");
        Assert.That(prefab, Is.Not.Null);
        MagicAimController prefabController = prefab.GetComponent<MagicAimController>();
        Assert.That(prefabController, Is.Not.Null);

        var serialized = new SerializedObject(prefabController);
        SerializedProperty cancelKey = serialized.FindProperty("cancelKey");
        Assert.That(cancelKey, Is.Not.Null);
        Assert.That(cancelKey.intValue, Is.EqualTo((int)Key.Escape),
            "cancelKey в Player.prefab обязан быть Key.Escape (а не RightWindows/None).");

        var host = Track(new GameObject("CancelKeyNormalizeProbe"));
        MagicAimController controller = host.AddComponent<MagicAimController>();
        SetField(controller, "cancelKey", Key.None);
        Invoke(controller, "Awake");
        Assert.That(controller.CancelKeyForTests, Is.EqualTo(Key.Escape),
            "Awake обязан чинить нулевой/некорректный cancelKey на Escape.");
    }

    [Test]
    public void MagicAimController_CancelAim_HasPriorityOverPauseMenu()
    {
        var aimHost = Track(new GameObject("AimCancelProbe"));
        MagicAimController aim = aimHost.AddComponent<MagicAimController>();

        Assert.That(aim.TryCancelAim(), Is.False, "Неактивный прицел отменять нечего.");
        aim.SetAimingForTests(true);
        Assert.That(aim.IsAiming, Is.True);
        Assert.That(aim.TryCancelAim(), Is.True);
        Assert.That(aim.IsAiming, Is.False);
        Assert.That(aim.TryCancelAim(), Is.False);

        // Esc в прицеле: GameMenuController отменяет прицел и не открывает паузу.
        aim.SetAimingForTests(true);
        var menuHost = Track(new GameObject("MenuProbe"));
        GameMenuController menu = menuHost.AddComponent<GameMenuController>();
        menu.ToggleMenu();

        Assert.That(aim.IsAiming, Is.False,
            "Esc при активном прицеле обязан закрыть прицел, а не открывать паузу.");
    }

    [Test]
    public void ResolveAimPoint_WithoutGround_DoesNotDropToCasterGround()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var host = Track(new GameObject("AimPointSkyProbe"));
        host.transform.position = Vector3.zero;
        host.transform.rotation = Quaternion.LookRotation(Vector3.up);

        AbilitySystem abilities = host.AddComponent<AbilitySystem>();
        AbilityData zone = Track(ScriptableObject.CreateInstance<AbilityData>());
        zone.delivery = AbilityDelivery.Zone;
        zone.magicRange = 10f;
        zone.type = AbilityType.Magic;

        Vector3 zonePoint = abilities.ResolveAimPoint(zone);
        Assert.That(zonePoint.y, Is.GreaterThan(2f),
            "Без опоры точка Zone не должна подменяться землёй под кастером (y=0).");

        AbilityData arc = Track(ScriptableObject.CreateInstance<AbilityData>());
        arc.delivery = AbilityDelivery.Arc;
        arc.magicRange = 10f;
        arc.type = AbilityType.Magic;

        Vector3 arcPoint = abilities.ResolveAimPoint(arc);
        Assert.That(arcPoint.y, Is.GreaterThan(2f),
            "Без опоры точка Arc остаётся на луче в воздухе.");
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, Private);
        Assert.That(field, Is.Not.Null, "Не найдено поле " + name);
        field.SetValue(target, value);
    }

    private static object Invoke(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, Private);
        Assert.That(method, Is.Not.Null, "Не найден метод " + methodName);
        return method.Invoke(target, arguments);
    }
}
