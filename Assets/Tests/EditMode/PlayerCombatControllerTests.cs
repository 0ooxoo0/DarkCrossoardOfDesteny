using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Проверяет Animator Controller игрока: слой прыжка и происхождение клипов.
/// </summary>
public class PlayerCombatControllerTests
{
    private const string ControllerPath = "Assets/Animations/Combat/PlayerCombat.controller";
    private const string FantacodeRoot = "Assets/Unity Technologies/Fantacode Studios/";
    private const string RollRoot = "Assets/Unity Technologies/Sword_sheath_AnimSet/Animation/Humanoid/";
    // Слои CastAim/Cast (CastingLoop/SpellCast) из локального Humanoid-пака проекта.
    private const string CastPackRoot = "Assets/Assets/HumanLowPoly/Art/Animations/Animations_Starter_Pack/";

    [Test]
    public void PlayerCombat_HasJumpLayerWithThreePhases()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        Assert.IsNotNull(controller, "PlayerCombat.controller не найден: " + ControllerPath);

        int jumpLayer = -1;
        for (int i = 0; i < controller.layers.Length; i++)
            if (controller.layers[i].name == "Jump") jumpLayer = i;

        Assert.GreaterOrEqual(jumpLayer, 0, "В контроллере нет слоя Jump");
        Assert.AreEqual(0f, controller.layers[jumpLayer].defaultWeight, 0.0001f,
            "Слой Jump должен стартовать с весом 0: вес поднимает PlayerController");

        bool hasPhase = false;
        foreach (AnimatorControllerParameter parameter in controller.parameters)
        {
            if (parameter.name != "JumpPhase") continue;
            hasPhase = true;
            Assert.AreEqual(AnimatorControllerParameterType.Int, parameter.type,
                "JumpPhase должен быть Int");
        }

        Assert.IsTrue(hasPhase, "В контроллере нет параметра JumpPhase");

        ChildAnimatorState[] states = controller.layers[jumpLayer].stateMachine.states;
        Assert.AreEqual(3, states.Length, "Ожидались 3 состояния прыжка: Jump, Fall, Land");
        foreach (ChildAnimatorState state in states)
            Assert.IsNotNull(state.state.motion, "Состояние без клипа: " + state.state.name);
    }

    [Test]
    public void PlayerCombat_AllAnimationClipsComeFromApprovedPacks()
    {
        // Кувырки взяты из Sword_sheath_AnimSet: в Fantacode нет направленных роллов.
        foreach (string path in AssetDatabase.GetDependencies(ControllerPath, true))
        {
            if (!path.EndsWith(".anim") && !path.EndsWith(".fbx")) continue;

            bool approved = path.StartsWith(FantacodeRoot) || path.StartsWith(RollRoot) ||
                            path.StartsWith(CastPackRoot);
            Assert.IsTrue(approved, "Клип из неразрешённого пака подключён к PlayerCombat.controller: " + path);
        }
    }

    [Test]
    public void PlayerCombat_HasDodgeLayerWithFourRolls()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        Assert.IsNotNull(controller, "PlayerCombat.controller не найден: " + ControllerPath);

        int dodgeLayer = -1;
        for (int i = 0; i < controller.layers.Length; i++)
            if (controller.layers[i].name == "Dodge") dodgeLayer = i;

        Assert.GreaterOrEqual(dodgeLayer, 0, "В контроллере нет слоя Dodge");
        Assert.AreEqual(0f, controller.layers[dodgeLayer].defaultWeight, 0.0001f,
            "Слой Dodge должен стартовать с весом 0: вес поднимает PlayerController");

        ChildAnimatorState[] states = controller.layers[dodgeLayer].stateMachine.states;
        Assert.AreEqual(4, states.Length, "Ожидались 4 состояния кувырка по сторонам");
        foreach (ChildAnimatorState state in states)
            Assert.IsNotNull(state.state.motion, "Состояние без клипа: " + state.state.name);
    }

    [Test]
    public void PlayerCombat_JumpLayerRestartsOnPhaseOne()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        int jumpLayer = LayerIndex(controller, "Jump");
        Assert.GreaterOrEqual(jumpLayer, 0, "В контроллере нет слоя Jump");

        // Второй прыжок не запускался, пока слой Jump не имел AnyState-перехода по JumpPhase == 1.
        bool restartOnPhaseOne = false;
        foreach (AnimatorStateTransition transition in controller.layers[jumpLayer].stateMachine.anyStateTransitions)
        {
            if (transition.destinationState == null || transition.destinationState.name != "Jump") continue;

            foreach (AnimatorCondition condition in transition.conditions)
            {
                if (condition.parameter != "JumpPhase") continue;
                if (condition.mode != AnimatorConditionMode.Equals) continue;
                if (Mathf.Approximately(condition.threshold, 1f)) restartOnPhaseOne = true;
            }
        }

        Assert.IsTrue(restartOnPhaseOne, "Нет AnyState-перехода в Jump по JumpPhase == 1");
    }

    [Test]
    public void PlayerController_WithoutMoveModeParameter_DoesNotWriteItToAnimator()
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        Assert.IsNotNull(controller, "PlayerCombat.controller не найден");
        Assert.IsFalse(ControllerHasParameter(controller, "MoveMode"),
            "PlayerCombat.controller не содержит MoveMode — код обязан это учитывать.");

        var host = new GameObject("PlayerControllerNoMoveModeProbe");
        try
        {
            Animator animator = host.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            PlayerController player = host.AddComponent<PlayerController>();

            SetField(player, "animator", animator);
            Invoke(player, "InitializeLocomotionParameters");
            Assert.That(GetField<bool>(player, "hasMoveModeParameter"), Is.False,
                "Отсутствие MoveMode должно определяться в InitializeLocomotionParameters.");

            // В EditMode Animator может не отдавать список параметров — принудительно
            // включаем запись локомоции, чтобы проверить именно ветку MoveMode.
            SetField(player, "hasDirectionalLocomotion", true);
            SetField(player, "motionDirection", Vector3.forward);
            SetField(player, "motionSpeed", 3f);

            int parameterWarnings = 0;
            Application.LogCallback handler = (condition, stackTrace, type) =>
            {
                if (type != LogType.Warning && type != LogType.Error) return;
                if (string.IsNullOrEmpty(condition)) return;
                if (condition.IndexOf("Parameter", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    condition.IndexOf("does not exist", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    condition.IndexOf("810620209", System.StringComparison.Ordinal) >= 0)
                {
                    parameterWarnings++;
                }
            };

            Application.logMessageReceived += handler;
            try
            {
                Invoke(player, "UpdateDirectionalLocomotion");
            }
            finally
            {
                Application.logMessageReceived -= handler;
            }

            Assert.That(parameterWarnings, Is.EqualTo(0),
                "Без параметра MoveMode PlayerController не должен звать SetInteger и спамить предупреждение.");
        }
        finally
        {
            Object.DestroyImmediate(host);
        }
    }

    private static bool ControllerHasParameter(AnimatorController controller, string name)
    {
        foreach (AnimatorControllerParameter parameter in controller.parameters)
        {
            if (parameter.name == name) return true;
        }

        return false;
    }

    private static void Invoke(object target, string methodName)
    {
        System.Reflection.MethodInfo method = target.GetType().GetMethod(methodName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(method, "Не найден метод " + methodName);
        method.Invoke(target, null);
    }

    private static void SetField(object target, string name, object value)
    {
        System.Reflection.FieldInfo field = target.GetType().GetField(name,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Не найдено поле " + name);
        field.SetValue(target, value);
    }

    private static T GetField<T>(object target, string name)
    {
        System.Reflection.FieldInfo field = target.GetType().GetField(name,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field, "Не найдено поле " + name);
        return (T)field.GetValue(target);
    }

    private static int LayerIndex(AnimatorController controller, string name)
    {
        for (int i = 0; i < controller.layers.Length; i++)
            if (controller.layers[i].name == name) return i;

        return -1;
    }
}
