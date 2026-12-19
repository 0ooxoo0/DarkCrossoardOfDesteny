using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Поза медитации «лотос»: чистая математика направлений/углов/посадки/дыхания,
/// реальное применение позы на синтетическом скелете, плавный вес,
/// восстановление base-позы и скрытие/возврат оружия.
/// </summary>
public class MeditationPoseTests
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

    private static Transform MakeBone(string name, Transform parent, Vector3 localPosition)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPosition;
        go.transform.localRotation = Quaternion.identity;
        return go.transform;
    }

    private Transform BuildSkeleton(Transform root)
    {
        Transform hips = MakeBone("pelvis_joint", root, new Vector3(0f, 0.95f, 0f));
        Transform spine = MakeBone("waist_joint", hips, new Vector3(0f, 0.12f, 0f));
        Transform chest = MakeBone("chest_joint", spine, new Vector3(0f, 0.15f, 0f));
        Transform neck = MakeBone("neck_joint", chest, new Vector3(0f, 0.18f, 0f));
        MakeBone("head_joint", neck, new Vector3(0f, 0.12f, 0f));

        Transform leftThigh = MakeBone("L_thigh_joint", hips, new Vector3(-0.10f, -0.03f, 0f));
        Transform rightThigh = MakeBone("R_thigh_joint", hips, new Vector3(0.10f, -0.03f, 0f));
        Transform leftKnee = MakeBone("L_knee_joint", leftThigh, new Vector3(0f, -0.42f, 0f));
        Transform rightKnee = MakeBone("R_knee_joint", rightThigh, new Vector3(0f, -0.42f, 0f));
        Transform leftAnkle = MakeBone("L_ankle_joint", leftKnee, new Vector3(0f, -0.42f, 0f));
        Transform rightAnkle = MakeBone("R_ankle_joint", rightKnee, new Vector3(0f, -0.42f, 0f));
        MakeBone("L_toes_joint", leftAnkle, new Vector3(0f, -0.04f, 0.15f));
        MakeBone("R_toes_joint", rightAnkle, new Vector3(0f, -0.04f, 0.15f));

        Transform leftShoulder = MakeBone("L_shoulder_joint", chest, new Vector3(-0.20f, 0.05f, 0f));
        Transform rightShoulder = MakeBone("R_shoulder_joint", chest, new Vector3(0.20f, 0.05f, 0f));
        Transform leftElbow = MakeBone("L_elbow_joint", leftShoulder, new Vector3(-0.02f, -0.28f, 0f));
        Transform rightElbow = MakeBone("R_elbow_joint", rightShoulder, new Vector3(0.02f, -0.28f, 0f));
        MakeBone("L_wrist_joint", leftElbow, new Vector3(0f, -0.26f, 0f));
        MakeBone("R_wrist_joint", rightElbow, new Vector3(0f, -0.26f, 0f));
        return hips;
    }

    [Test]
    public void LotusLegDirections_CrossShinsAndBendKnees_WithoutYawSpiral()
    {
        Vector3 leftThigh = MeditationPoseMath.ThighDirection(true);
        Vector3 rightThigh = MeditationPoseMath.ThighDirection(false);
        Vector3 leftShin = MeditationPoseMath.ShinDirection(true);
        Vector3 rightShin = MeditationPoseMath.ShinDirection(false);

        Assert.That(leftThigh.x, Is.LessThan(-0.5f), "Левое бедро разведено наружу (влево).");
        Assert.That(rightThigh.x, Is.GreaterThan(0.5f), "Правое бедро разведено наружу (вправо).");
        Assert.That(leftThigh.z, Is.GreaterThan(0.3f), "Бёдра выведены вперёд.");
        Assert.That(leftShin.x, Is.GreaterThan(0.5f), "Левая голень идёт внутрь к центру/правому бедру.");
        Assert.That(rightShin.x, Is.LessThan(-0.5f), "Правая голень идёт внутрь к центру/левому бедру.");

        float leftKnee = MeditationPoseMath.KneeAngleDegrees(leftThigh, leftShin);
        float rightKnee = MeditationPoseMath.KneeAngleDegrees(rightThigh, rightShin);
        Assert.That(leftKnee, Is.InRange(110f, 145f), "Колено согнуто как в лотосе.");
        Assert.That(rightKnee, Is.InRange(110f, 145f));
        Assert.That(leftKnee, Is.EqualTo(rightKnee).Within(0.01f));

        float leftElbow = MeditationPoseMath.ElbowAngleDegrees(
            MeditationPoseMath.UpperArmDirection(true), MeditationPoseMath.LowerArmDirection(true));
        Assert.That(leftElbow, Is.InRange(45f, 80f), "Локоть согнут умеренно (~55–70°).");
    }

    [Test]
    public void BreathAndWeight_AreSmoothAndBounded()
    {
        Assert.That(MeditationPoseMath.ComputeBreathAngle(0f), Is.EqualTo(0f).Within(0.0001f));
        float quarter = 1f / (4f * MeditationPoseMath.BreathFrequencyHz);
        Assert.That(MeditationPoseMath.ComputeBreathAngle(quarter), Is.EqualTo(1f).Within(0.001f));
        Assert.That(MeditationPoseMath.ComputeBreathAngle(quarter * 3f), Is.EqualTo(-1f).Within(0.001f));
        for (float t = 0f; t < 6f; t += 0.37f)
            Assert.That(Mathf.Abs(MeditationPoseMath.ComputeBreathAngle(t)), Is.LessThanOrEqualTo(1.0001f));

        // 0→1 за ~0.3 c, без скачков и перелёта.
        float weight = 0f;
        float previous = 0f;
        float dt = 1f / 60f;
        for (int i = 0; i < 18; i++)
        {
            weight = MeditationPoseMath.AdvanceWeight(weight, 1f, dt, MeditationPoseMath.BlendInSpeed);
            Assert.That(weight, Is.GreaterThanOrEqualTo(previous));
            Assert.That(weight, Is.LessThanOrEqualTo(1f));
            previous = weight;
        }
        Assert.That(weight, Is.EqualTo(1f).Within(0.001f), "Вход плавный ~0.3 с.");

        // 1→0 за ~0.25 c.
        for (int i = 0; i < 18; i++)
            weight = MeditationPoseMath.AdvanceWeight(weight, 0f, dt, MeditationPoseMath.BlendOutSpeed);
        Assert.That(weight, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void SeatDrop_PutsLowestBoneAtGroundClearance_AndDoesNotSinkHips()
    {
        Assert.That(MeditationPoseMath.ComputeSeatDrop(0.5f, 0f), Is.EqualTo(-0.5f + 0.035f).Within(0.0001f));
        Assert.That(MeditationPoseMath.ComputeSeatDrop(0.7f, 2f), Is.EqualTo(2f + 0.035f - 0.7f).Within(0.0001f));

        float clamped = MeditationPoseMath.ClampSeatDropForHipHeight(-0.9f, 1.0f, 0f);
        Assert.That(1.0f + clamped, Is.EqualTo(MeditationPoseMath.HipMinHeightAboveGround).Within(0.0001f),
            "Таз не должен проваливаться ниже минимальной высоты над землёй.");
    }

    [Test]
    public void SyntheticSkeleton_LotusPose_SeatsOnGround_RestoresBase()
    {
        var host = Track(new GameObject("LotusPoseProbe"));
        Transform hips = BuildSkeleton(host.transform);
        var controller = host.AddComponent<MeditationController>();

        controller.ResolveAndCapturePoseForTests();
        Assert.That(controller.PoseBonesResolvedForTests, Is.True, "Fallback-кости найдены без Animator.");
        Assert.That(controller.PoseBaseCapturedForTests, Is.True);

        Transform leftThigh = controller.GetPoseJointForTests(MeditationController.JointLeftUpperLeg);
        Transform leftKnee = controller.GetPoseJointForTests(MeditationController.JointLeftLowerLeg);
        Transform leftFoot = controller.GetPoseJointForTests(MeditationController.JointLeftFoot);
        Transform rightThigh = controller.GetPoseJointForTests(MeditationController.JointRightUpperLeg);
        Transform rightKnee = controller.GetPoseJointForTests(MeditationController.JointRightLowerLeg);
        Transform rightFoot = controller.GetPoseJointForTests(MeditationController.JointRightFoot);
        Transform leftShoulder = controller.GetPoseJointForTests(MeditationController.JointLeftUpperArm);
        Transform leftElbow = controller.GetPoseJointForTests(MeditationController.JointLeftLowerArm);
        Transform leftHand = controller.GetPoseJointForTests(MeditationController.JointLeftHand);

        Vector3 baseLeftThighLocal = leftThigh.localPosition;
        Quaternion baseLeftKneeRotation = leftKnee.localRotation;
        Quaternion baseHipsRotation = hips.localRotation;
        Vector3 baseHipsPosition = hips.localPosition;

        controller.ApplyPoseForTests(1f);

        Vector3 leftThighDir = leftKnee.position - leftThigh.position;
        Vector3 leftShinDir = leftFoot.position - leftKnee.position;
        Vector3 rightThighDir = rightKnee.position - rightThigh.position;
        Vector3 rightShinDir = rightFoot.position - rightKnee.position;

        Assert.That(MeditationPoseMath.KneeAngleDegrees(leftThighDir, leftShinDir), Is.InRange(105f, 150f),
            "Левое колено согнуто в позе лотоса.");
        Assert.That(MeditationPoseMath.KneeAngleDegrees(rightThighDir, rightShinDir), Is.InRange(105f, 150f));

        Assert.That(leftKnee.position.x, Is.LessThan(-0.25f), "Левое колено разведено наружу.");
        Assert.That(rightKnee.position.x, Is.GreaterThan(0.25f), "Правое колено разведено наружу.");
        Assert.That(leftFoot.position.x, Is.GreaterThan(leftKnee.position.x + 0.2f),
            "Левая стопа уходит внутрь к противоположному бедру.");
        Assert.That(rightFoot.position.x, Is.LessThan(rightKnee.position.x - 0.2f),
            "Правая стопа уходит внутрь к противоположному бедру.");

        Assert.That(leftFoot.position.y, Is.GreaterThanOrEqualTo(-0.001f), "Стопа не ниже земли.");
        Assert.That(rightFoot.position.y, Is.GreaterThanOrEqualTo(-0.001f));
        Assert.That(leftKnee.position.y, Is.GreaterThanOrEqualTo(0.02f), "Колено не проваливается в землю.");
        Assert.That(hips.position.y, Is.InRange(0.22f, 0.38f), "Таз сидит на земле, а не висит/проваливается.");

        float minSeatY = Mathf.Min(Mathf.Min(leftFoot.position.y, rightFoot.position.y),
            Mathf.Min(leftKnee.position.y, rightKnee.position.y));
        Assert.That(minSeatY, Is.GreaterThanOrEqualTo(0.02f));
        Assert.That(minSeatY, Is.LessThanOrEqualTo(0.12f));

        float elbowAngle = MeditationPoseMath.ElbowAngleDegrees(
            leftElbow.position - leftShoulder.position, leftHand.position - leftElbow.position);
        Assert.That(elbowAngle, Is.InRange(40f, 85f), "Локоть согнут, кисть у колена.");

        // Повторное применение weight=1 не накапливает позу (base-поза сохранена).
        Vector3 hipsAfterFirst = hips.position;
        controller.ApplyPoseForTests(1f);
        Assert.That(Vector3.Distance(hips.position, hipsAfterFirst), Is.LessThan(0.001f),
            "Поза не должна накапливаться между кадрами.");

        // Выход: вес 1→0 плавно, base-локальные позы восстанавливаются.
        controller.AdvancePoseForTests(0f, 0.05f);
        Assert.That(controller.PoseWeightForTests, Is.GreaterThan(0f).And.LessThan(1f));
        for (int i = 0; i < 20; i++) controller.AdvancePoseForTests(0f, 0.05f);

        Assert.That(controller.PoseWeightForTests, Is.EqualTo(0f));
        Assert.That(controller.PoseBaseCapturedForTests, Is.False);
        Assert.That(Vector3.Distance(leftThigh.localPosition, baseLeftThighLocal), Is.LessThan(0.0001f));
        Assert.That(Quaternion.Angle(leftKnee.localRotation, baseLeftKneeRotation), Is.LessThan(0.01f),
            "Локальные повороты костей возвращены к rest-позе.");
        Assert.That(Quaternion.Angle(hips.localRotation, baseHipsRotation), Is.LessThan(0.01f));
        Assert.That(Vector3.Distance(hips.localPosition, baseHipsPosition), Is.LessThan(0.0001f));
    }

    [Test]
    public void Meditation_HidesWeaponOnEnter_AndRestoresOnExit()
    {
        WeaponData sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Combat/Weapons/Sword.asset");
        Assert.That(sword, Is.Not.Null);

        var host = Track(new GameObject("MeditationWeaponProbe"));
        var hand = new GameObject("R_wrist_joint");
        hand.transform.SetParent(host.transform, false);
        hand.transform.localPosition = new Vector3(0.3f, 1.2f, 0.1f);

        WeaponManager weapons = host.AddComponent<WeaponManager>();
        SetField(weapons, "rightHand", hand.transform);
        weapons.EquipWeapon(sword);
        Assert.That(weapons.WeaponModelInstance, Is.Not.Null);

        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
            new List<string>());
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);
        QiComponent qi = host.AddComponent<QiComponent>();
        qi.Configure(100f, 1f, true);
        DaoSystem dao = host.AddComponent<DaoSystem>();
        var path = Track(ScriptableObject.CreateInstance<DaoPath>());
        path.Setup(DaoType.Sword, "Путь Меча", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>());
        dao.Initialize(new List<DaoPath> { path }, cultivation, true,
            new List<DaoType> { DaoType.Sword }, 10, 1);

        MeditationController meditation = host.AddComponent<MeditationController>();
        meditation.Initialize(cultivation, dao, qi, 1f, 15, 2, 6f, 3f);

        Assert.That(meditation.EnterMeditation(out string reason), Is.True, reason);
        Assert.That(weapons.WeaponVisualHidden, Is.True);
        Assert.That(weapons.WeaponModelInstance.activeSelf, Is.False, "Меч скрыт во время медитации.");
        Assert.That(weapons.SwordHitbox.IsActive, Is.False, "Хитбокс меча выключен.");

        meditation.ExitMeditation();
        Assert.That(weapons.WeaponVisualHidden, Is.False);
        Assert.That(weapons.WeaponModelInstance.activeSelf, Is.True, "После выхода меч снова виден.");

        // Смена оружия во время скрытия не показывает модель раньше времени.
        weapons.SetWeaponVisualVisible(false);
        Assert.That(weapons.WeaponModelInstance.activeSelf, Is.False);
        weapons.SetWeaponVisualVisible(true);
        Assert.That(weapons.WeaponModelInstance.activeSelf, Is.True);
    }

    [Test]
    public void RealBaseMale_LotusPose_SpreadsKnees_CrossesFeet_SeatsOnGround()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/Characters/FantasyHeros/BaseCharacters/prefabs/BaseMale.prefab");
        Assert.That(prefab, Is.Not.Null, "Не найден префаб BaseMale.");

        var instance = Track(Object.Instantiate(prefab));
        instance.transform.position = Vector3.zero;
        instance.transform.rotation = Quaternion.identity;
        var controller = instance.AddComponent<MeditationController>();

        controller.ResolveAndCapturePoseForTests();
        Assert.That(controller.PoseBonesResolvedForTests, Is.True, "Кости BaseMale должны найтись.");
        Assert.That(controller.PoseBaseCapturedForTests, Is.True);

        Transform hips = controller.GetPoseJointForTests(MeditationController.JointHips);
        Transform leftThigh = controller.GetPoseJointForTests(MeditationController.JointLeftUpperLeg);
        Transform rightThigh = controller.GetPoseJointForTests(MeditationController.JointRightUpperLeg);
        Transform leftKnee = controller.GetPoseJointForTests(MeditationController.JointLeftLowerLeg);
        Transform rightKnee = controller.GetPoseJointForTests(MeditationController.JointRightLowerLeg);
        Transform leftFoot = controller.GetPoseJointForTests(MeditationController.JointLeftFoot);
        Transform rightFoot = controller.GetPoseJointForTests(MeditationController.JointRightFoot);
        Assert.That(hips, Is.Not.Null);
        Assert.That(leftThigh, Is.Not.Null);
        Assert.That(rightThigh, Is.Not.Null);
        Assert.That(leftKnee, Is.Not.Null);
        Assert.That(rightKnee, Is.Not.Null);
        Assert.That(leftFoot, Is.Not.Null);
        Assert.That(rightFoot, Is.Not.Null);

        controller.ApplyPoseForTests(1f);

        // Колени разведены по обе стороны от таза относительно локального right.
        Vector3 root = instance.transform.position;
        float leftKneeSide = Vector3.Dot(leftKnee.position - root, instance.transform.right);
        float rightKneeSide = Vector3.Dot(rightKnee.position - root, instance.transform.right);
        Assert.That(leftKneeSide, Is.LessThan(-0.2f), "Левое колено разведено влево от таза.");
        Assert.That(rightKneeSide, Is.GreaterThan(0.2f), "Правое колено разведено вправо от таза.");
        Assert.That(leftKneeSide, Is.LessThan(Vector3.Dot(leftThigh.position - root, instance.transform.right)),
            "Левое колено шире левого бедра.");
        Assert.That(rightKneeSide, Is.GreaterThan(Vector3.Dot(rightThigh.position - root, instance.transform.right)),
            "Правое колено шире правого бедра.");

        // Таз на земле (ground + 0.22..0.28), стопы/голени не ниже земли и впереди таза.
        Assert.That(hips.position.y, Is.InRange(0.22f, 0.28f), "Таз сидит на земле (0.22–0.28 м).");
        Assert.That(leftFoot.position.y, Is.GreaterThanOrEqualTo(0.02f), "Левая стопа не ниже земли.");
        Assert.That(rightFoot.position.y, Is.GreaterThanOrEqualTo(0.02f), "Правая стопа не ниже земли.");
        Assert.That(leftKnee.position.y, Is.GreaterThanOrEqualTo(0.02f));
        Assert.That(rightKnee.position.y, Is.GreaterThanOrEqualTo(0.02f));
        Assert.That(Vector3.Dot(leftFoot.position - root, instance.transform.forward), Is.GreaterThan(0.08f),
            "Левая стопа вынесена вперёд, а не под тазом.");
        Assert.That(Vector3.Dot(rightFoot.position - root, instance.transform.forward), Is.GreaterThan(0.08f),
            "Правая стопа вынесена вперёд, а не под тазом.");

        // Колено согнуто (направление бедра и голени расходятся).
        Vector3 leftThighDir = leftKnee.position - leftThigh.position;
        Vector3 leftShinDir = leftFoot.position - leftKnee.position;
        Assert.That(MeditationPoseMath.KneeAngleDegrees(leftThighDir, leftShinDir), Is.InRange(95f, 155f),
            "Нога сложена в лотос (колено согнуто).");

        // Возврат к base-позе без накоплений.
        controller.AdvancePoseForTests(0f, 0.05f);
        Assert.That(controller.PoseWeightForTests, Is.GreaterThan(0f).And.LessThan(1f));
        for (int i = 0; i < 30; i++) controller.AdvancePoseForTests(0f, 0.05f);
        Assert.That(controller.PoseWeightForTests, Is.EqualTo(0f));
        Assert.That(controller.PoseBaseCapturedForTests, Is.False);
    }

    [Test]
    public void MeditationVfxConfig_DoesNotUseGiantGreenArea_AndRejectsMeshPrefabs()
    {
        CultivationVfxConfig config = Resources.Load<CultivationVfxConfig>("Cultivation/CultivationVfxConfig");
        Assert.That(config, Is.Not.Null, "Нет CultivationVfxConfig в Resources.");
        GameObject loopPrefab = config.MeditationLoopPrefab;
        if (loopPrefab != null)
        {
            string path = AssetDatabase.GetAssetPath(loopPrefab);
            Assert.That(path, Does.Not.Contain("Green Area"), "Green Area больше не эффект медитации.");
            Assert.That(loopPrefab.GetComponentsInChildren<MeshRenderer>(true).Length, Is.EqualTo(0),
                "Эффект медитации не должен быть мешевой рамкой.");
            Assert.That(MeditationController.IsMeditationVfxPrefabAllowed(loopPrefab), Is.True);
        }
        else
        {
            Assert.That(MeditationController.IsMeditationVfxPrefabAllowed(null), Is.False);
        }

        var meshHost = new GameObject("MeditationVfxMeshProbe");
        var particleHost = new GameObject("MeditationVfxParticleProbe");
        try
        {
            meshHost.AddComponent<MeshRenderer>();
            Assert.That(MeditationController.IsMeditationVfxPrefabAllowed(meshHost), Is.False,
                "Префаб с MeshRenderer (как Green Area) отклоняется.");
            particleHost.AddComponent<ParticleSystem>();
            Assert.That(MeditationController.IsMeditationVfxPrefabAllowed(particleHost), Is.True,
                "Локальный particle-префаб допустим.");
        }
        finally
        {
            Object.DestroyImmediate(meshHost);
            Object.DestroyImmediate(particleHost);
        }
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, Private);
        Assert.That(field, Is.Not.Null, "Не найдено поле " + name);
        field.SetValue(target, value);
    }
}
