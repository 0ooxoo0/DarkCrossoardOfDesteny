using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Камера: отзывчивый поворот без болтанки, старт без полёта из позиции префаба,
/// плечевой сдвиг при прицеливании и плавный прижим к земле без рывка поворота.
/// </summary>
public class CameraRigTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<Object> created = new List<Object>();
    private GameObject rig;
    private GameObject targetGo;
    private GameObject cameraGo;
    private BazeCharacterRotation rotation;
    private MagicAimController aim;

    [SetUp]
    public void SetUp()
    {
        rig = Track(new GameObject("CameraRigProbe"));

        targetGo = Track(new GameObject("CameraRigTarget"));
        targetGo.transform.position = Vector3.zero;
        aim = targetGo.AddComponent<MagicAimController>();

        cameraGo = new GameObject("CameraRigCamera");
        cameraGo.transform.SetParent(rig.transform, false);
        cameraGo.AddComponent<Camera>();

        rotation = rig.AddComponent<BazeCharacterRotation>();
        SetField(rotation, "target", targetGo.transform);
        SetField(rotation, "cameraTransform", cameraGo.transform);
        SetField(rotation, "sensitivity", 3f);
        SetField(rotation, "pivotFollowSpeed", 35f);
        SetField(rotation, "rotationSmoothTime", 0f);
        SetField(rotation, "cameraDistance", 4f);
        SetField(rotation, "minVerticalAngle", -60f);
        SetField(rotation, "maxVerticalAngle", 80f);
        SetField(rotation, "offset", new Vector3(0f, 1.2f, 0f));
        SetField(rotation, "aimShoulderOffset", 0.7f);
        SetField(rotation, "aimBlendSpeed", 10f);
    }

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
    public void Turn90Degrees_PositionUpdatesImmediately_NoLateralLag()
    {
        // Первый шаг инициализирует риг из позиции цели.
        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);
        Vector3 before = cameraGo.transform.position;

        SetField(rotation, "currentHorizontalAngle", 90f);
        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);

        Vector3 expected = CameraRigMath.OrbitPosition(Vector3.zero, 90f, 30f, 4f);
        Assert.That(Vector3.Distance(cameraGo.transform.position, expected), Is.LessThan(0.01f),
            "После поворота на 90° камера обязана уже в этом кадре стоять в идеальной точке орбиты.");
        Assert.That(Vector3.Distance(cameraGo.transform.position, before), Is.GreaterThan(0.1f));

        Vector3 lookDirection = (new Vector3(0f, 1.2f, 0f) - cameraGo.transform.position).normalized;
        Assert.That(Vector3.Dot(cameraGo.transform.forward, lookDirection), Is.GreaterThan(0.999f),
            "Поворот камеры к цели тоже должен быть мгновенным, без Slerp-запаздывания.");
    }

    [Test]
    public void FirstStep_StartsAtOrbitPosition_NotAtPrefabTransform()
    {
        cameraGo.transform.position = new Vector3(120f, 400f, -80f);

        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);

        Vector3 expected = CameraRigMath.OrbitPosition(Vector3.zero, 0f, 30f, 4f);
        Assert.That(Vector3.Distance(cameraGo.transform.position, expected), Is.LessThan(0.01f),
            "Первый кадр не должен лететь к игроку из позиции префаба.");
        Assert.That(rotation.CurrentCameraPosition.y, Is.LessThan(10f));
    }

    [Test]
    public void AimBlend_ShiftsCameraLeft_AndReturnsSmoothly()
    {
        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);

        aim.SetAimingForTests(true);
        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);
        Assert.That(rotation.AimBlend, Is.GreaterThan(0f).And.LessThan(1f),
            "Сдвиг должен нарастать плавно, а не мгновенно.");

        // Даём blend дойти до 1.
        rotation.Step(1f / 60f, 0.5f, 0f, 0f);
        Assert.That(rotation.AimBlend, Is.EqualTo(1f).Within(0.001f));

        // Смотрим в -Z (камера за спиной при horizontal=0): влево — это +X.
        Assert.That(rotation.UnclampedCameraPosition.x, Is.EqualTo(0.7f).Within(0.02f),
            "При прицеливании камера сдвигается влево от персонажа.");
        Assert.That(rotation.UnclampedCameraPosition.z, Is.GreaterThan(3f),
            "Сдвиг параллельный: дистанция/направление к цели не ломаются.");

        aim.SetAimingForTests(false);
        rotation.Step(1f / 60f, 0.05f, 0f, 0f);
        Assert.That(rotation.AimBlend, Is.GreaterThan(0f).And.LessThan(1f),
            "После выхода из прицела сдвиг возвращается плавно.");

        rotation.Step(1f / 60f, 0.5f, 0f, 0f);
        Assert.That(rotation.AimBlend, Is.LessThan(0.001f));
        Assert.That(rotation.UnclampedCameraPosition.x, Is.EqualTo(0f).Within(0.02f));
    }

    [Test]
    public void ShoulderMath_ShiftsAlongMinusRight_AndKeepsParallelLook()
    {
        Vector3 camera = new Vector3(0f, 3.5f, 4f);
        Vector3 look = new Vector3(0f, 1.2f, 0f);
        Vector3 right = CameraRigMath.CameraRight(camera, look);
        Vector3 shift = CameraRigMath.ShoulderShift(camera, look, 0.7f, 1f);

        Assert.That(Vector3.Dot(shift, right), Is.LessThan(-0.69f),
            "Сдвиг обязан идти влево (минус camera.right).");
        Assert.That(shift.magnitude, Is.EqualTo(0.7f).Within(0.001f));

        // Параллельный сдвиг позиции и точки взгляда сохраняет направление взгляда.
        Vector3 dirBefore = (look - camera).normalized;
        Vector3 dirAfter = ((look + shift) - (camera + shift)).normalized;
        Assert.That(Vector3.Dot(dirBefore, dirAfter), Is.GreaterThan(0.9999f));
    }

    [Test]
    public void ExternalDistanceLimit_ClampsSmoothly_AndDoesNotSnapRotation()
    {
        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);
        Vector3 fullPosition = cameraGo.transform.position;
        float fullDistance = fullPosition.magnitude;
        Assert.That(fullDistance, Is.GreaterThan(4f));

        Vector3 clamped = fullPosition * (2f / fullDistance);
        Quaternion before = cameraGo.transform.rotation;
        rotation.ApplyClampedCameraPosition(clamped, true);
        Assert.That(Quaternion.Angle(before, cameraGo.transform.rotation), Is.LessThan(0.001f),
            "Прижим к земле не должен мгновенно переписывать поворот камеры.");

        rotation.ApplyExternalDistanceLimit(Vector3.zero, 2f);
        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);
        Assert.That(cameraGo.transform.position.magnitude, Is.LessThanOrEqualTo(2.01f),
            "Камера должна прижаться к допустимой дистанции от якоря.");

        // Снятие лимита возвращает камеру плавно, без прыжка за кадр.
        rotation.ClearExternalDistanceLimit();
        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);
        float releasedDistance = cameraGo.transform.position.magnitude;
        Assert.That(releasedDistance, Is.GreaterThan(2f), "Камера начала возвращаться.");
        Assert.That(releasedDistance, Is.LessThan(fullDistance - 0.05f),
            "Возврат после снятия прижима должен быть плавным, а не мгновенным.");

        Vector3 lookDir = (new Vector3(0f, 1.2f, 0f) - cameraGo.transform.position).normalized;
        Assert.That(Vector3.Dot(cameraGo.transform.forward, lookDir), Is.GreaterThan(0.999f),
            "После прижима камера всё так же смотрит на точку взгляда.");
    }

    [Test]
    public void FollowObjectView_IsDisabledByManualCamera()
    {
        FollowObjectView follower = rig.AddComponent<FollowObjectView>();
        follower.enabled = true;

        rotation.Step(1f / 60f, 1f / 60f, 0f, 0f);

        Assert.That(follower.enabled, Is.False,
            "Ручная камера обязана отключать legacy-следование FollowObjectView.");
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, Private);
        Assert.That(field, Is.Not.Null, "Не найдено поле " + name);
        field.SetValue(target, value);
    }
}
