# Camera Occlusion Dissolve Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Убрать приближение камеры к герою из-за препятствий и растворять шейдером только тот кусок препятствия, который закрывает героя; для земли оставить приближение, но не пускать камеру под землю.

**Architecture:** Новый слой `CameraOccluder` ограничивает круг объектов, которые можно растворять. Компонент `CameraOcclusionDissolve` на `CameraContainer` в `LateUpdate` сначала подтягивает камеру к герою, если на пути земля, затем ищет окклюдеры по слою, подменяет материал только у попавшего рендерера на `CameraOcclusionDissolve` и плавно включает экранную маску вокруг героя. Шейдер на основе `DissolveURP` растворяет только пиксели внутри круга и только те, что ближе героя.

**Tech Stack:** Unity 6000.2.10f1, URP 17.6.0, C# (`DarkCrossroad.Runtime`), HLSL, NUnit EditMode tests, Unity MCP для операций в редакторе.

**Spec:** `docs/superpowers/specs/2026-12-03-camera-occlusion-dissolve-design.md`

## Global Constraints

- Unity 6000.2.10f1, URP 17.6.0; шейдер только URP HLSL.
- Имя слоя: `CameraOccluder`. Индекс не хардкодить — `LayerMask.NameToLayer` / `LayerMask.GetMask`.
- `Assets/Shader/DissolveURP.shader` не менять; новый шейдер — отдельный файл.
- `Assets/Scripts/Player/Camera/BazeCharacterRotation.cs` в Windows-1251: читать и писать через `[System.Text.Encoding]::GetEncoding(1251)`, добавлять только ASCII-строки.
- Runtime-код — в `Assets/Scripts/Player/Camera` (сборка `DarkCrossroad.Runtime`).
- Тесты — в `Assets/Tests/EditMode` (сборка `DarkCrossroad.EditModeTests`).
- Публичные классы и методы — с XML-комментариями на русском.
- Никаких магических чисел/строк вне `[SerializeField]` и `const`.
- В `LateUpdate` не аллоцировать каждый кадр: буферы `RaycastHit[]` и списки создаются один раз.
- Проверки в редакторе — через `unityMCP` (`run_tests`, `get_test_job`, `read_console`, `manage_editor`, `manage_prefabs`, `manage_components`, `manage_material`).

## Review Focus

1. **Герой за камерой** — эффект не должен ничего растворять: `_OcclusionHeroScreen.w = 0`. Тест: `IsInFront_BehindCamera_False`.
2. **Объект за героем** — при том же экранном положении не растворяется: `DepthMask(hero=5, pixel=6)` даёт 0. Тест: `DepthMask_Farther_Zero`.
3. **Земля/террейн** — камера приближается, а не растворяет; не уходит под землю. Тесты: `IsGround_TerrainCollider_True`, `GroundSafeDistance_ClampsToMinimum`.
4. **Материал без `_BaseMap`** — подмена не падает и переносит `_MainTex`/`_Color`. Тест: `CopyBaseLook_FromColorOnlyShader`.
5. **Объект из нескольких рендереров** — растворяется только рендерер, в который попал луч, а не весь дом. Тест: `PickClosestRenderer_PicksHitChild`.

---

## Task 1: Слой `CameraOccluder` и инструмент разметки

**Files:**
- Modify: `ProjectSettings/TagManager.asset` (через Unity MCP или вручную)
- Create: `Assets/Editor/CameraOccluderLayerTool.cs`
- Test: `Assets/Tests/EditMode/CameraOccluderLayerTests.cs`

**Interfaces:**
- Produces: слой с именем `CameraOccluder`; пункт меню `Tools/Camera Occlusion/Assign Selected to CameraOccluder`.

- [ ] **Step 1: Написать падающий тест**

```csharp
using NUnit.Framework;
using UnityEngine;

/// <summary>Слой для объектов, которые камера может растворять.</summary>
public class CameraOccluderLayerTests
{
    [Test]
    public void CameraOccluderLayer_Exists()
    {
        Assert.GreaterOrEqual(
            LayerMask.NameToLayer("CameraOccluder"),
            0,
            "Слой CameraOccluder не создан в TagManager");
    }
}
```

- [ ] **Step 2: Запустить тест и убедиться, что он падает**

Вызвать через `execute`: `tools.unityMCP.run_tests({ mode: "EditMode", test_names: ["CameraOccluderLayerTests"] })`, затем `tools.unityMCP.get_test_job({ job_id, wait_timeout: 60 })`.

Ожидание: `failed = 1`, сообщение про слой.

- [ ] **Step 3: Добавить слой**

Вызвать `tools.unityMCP.manage_editor({ action: "add_layer", layer_name: "CameraOccluder" })`.
Проверить: `Select-String -Path ProjectSettings/TagManager.asset -Pattern "CameraOccluder"` находит строку.

Если Unity не запущен — добавить слой в первый пустой слот блока `layers:` в `TagManager.asset` вручную, не меняя остальные строки.

- [ ] **Step 4: Создать инструмент разметки**

```csharp
using UnityEditor;
using UnityEngine;

/// <summary>Помечает выделенные объекты слоем, который камера может растворять.</summary>
public static class CameraOccluderLayerTool
{
    private const string LayerName = "CameraOccluder";

    [MenuItem("Tools/Camera Occlusion/Assign Selected to CameraOccluder")]
    private static void AssignSelected()
    {
        int layer = LayerMask.NameToLayer(LayerName);
        if (layer < 0)
        {
            EditorUtility.DisplayDialog(
                "CameraOccluder",
                "Слой CameraOccluder не найден. Создайте его в Project Settings > Tags and Layers.",
                "ОК");
            return;
        }

        foreach (GameObject selected in Selection.gameObjects)
        {
            AssignRecursive(selected, layer);
        }
    }

    private static void AssignRecursive(GameObject target, int layer)
    {
        Undo.RecordObject(target, "Assign CameraOccluder layer");
        target.layer = layer;
        EditorUtility.SetDirty(target);

        foreach (Transform child in target.transform)
        {
            AssignRecursive(child.gameObject, layer);
        }
    }
}
```

- [ ] **Step 5: Запустить тест и убедиться, что он проходит**

Повторить `run_tests` / `get_test_job`. Ожидание: `failed = 0`.

- [ ] **Step 6: Коммит**

```bash
git add ProjectSettings/TagManager.asset Assets/Editor/CameraOccluderLayerTool.cs Assets/Tests/EditMode/CameraOccluderLayerTests.cs
git commit -m "feat(camera): слой CameraOccluder и инструмент разметки"
```

---

## Task 2: Чистая математика и перенос вида материала

**Files:**
- Create: `Assets/Scripts/Player/Camera/CameraOcclusionMath.cs`
- Create: `Assets/Scripts/Player/Camera/CameraOcclusionMaterialUtil.cs`
- Test: `Assets/Tests/EditMode/CameraOcclusionMathTests.cs`
- Test: `Assets/Tests/EditMode/CameraOcclusionMaterialUtilTests.cs`

**Interfaces:**
- Produces:
  - `bool CameraOcclusionMath.IsGround(bool isTerrainCollider, int layer, Vector3 hitNormal, LayerMask groundMask, float normalThreshold)`
  - `Vector2 CameraOcclusionMath.ScreenUV(Vector3 screenPoint, int screenWidth, int screenHeight)`
  - `bool CameraOcclusionMath.IsInFront(Vector3 screenPoint)`
  - `float CameraOcclusionMath.GroundSafeDistance(float idealDistance, float groundHitDistance, float clearance, float minDistance)`
  - `float CameraOcclusionMath.DepthMask(float heroDistance, float pixelDistance, float bias)`
  - `Renderer CameraOcclusionMath.PickClosestRenderer(Renderer[] candidates, Vector3 hitPoint)`
  - `void CameraOcclusionMaterialUtil.CopyBaseLook(Material source, Material target)`

- [ ] **Step 1: Написать падающие тесты**

```csharp
using NUnit.Framework;
using UnityEngine;

public class CameraOcclusionMathTests
{
    [Test]
    public void IsGround_TerrainCollider_True()
    {
        Assert.IsTrue(CameraOcclusionMath.IsGround(true, 0, Vector3.right, 0, 0.7f));
    }

    [Test]
    public void IsGround_LayerInMask_True()
    {
        LayerMask mask = 1 << 18;
        Assert.IsTrue(CameraOcclusionMath.IsGround(false, 18, Vector3.right, mask, 0.7f));
    }

    [Test]
    public void IsGround_UpNormal_True()
    {
        Assert.IsTrue(CameraOcclusionMath.IsGround(false, 0, Vector3.up, 0, 0.7f));
    }

    [Test]
    public void IsGround_WallNormal_False()
    {
        Assert.IsFalse(CameraOcclusionMath.IsGround(false, 0, Vector3.right, 0, 0.7f));
    }

    [Test]
    public void GroundSafeDistance_ClampsToMinimum()
    {
        Assert.AreEqual(1.2f, CameraOcclusionMath.GroundSafeDistance(5f, 1f, 0.35f, 1.2f), 0.001f);
    }

    [Test]
    public void GroundSafeDistance_KeepsClearance()
    {
        Assert.AreEqual(2.65f, CameraOcclusionMath.GroundSafeDistance(5f, 3f, 0.35f, 1.2f), 0.001f);
    }

    [Test]
    public void GroundSafeDistance_DoesNotExceedIdeal()
    {
        Assert.AreEqual(0.8f, CameraOcclusionMath.GroundSafeDistance(0.8f, 0.4f, 0.35f, 1.2f), 0.001f);
    }

    [Test]
    public void DepthMask_Closer_One()
    {
        Assert.AreEqual(1f, CameraOcclusionMath.DepthMask(5f, 4f, 0.05f), 0.001f);
    }

    [Test]
    public void DepthMask_Farther_Zero()
    {
        Assert.AreEqual(0f, CameraOcclusionMath.DepthMask(5f, 6f, 0.05f), 0.001f);
    }

    [Test]
    public void DepthMask_Equal_Half()
    {
        Assert.AreEqual(0.5f, CameraOcclusionMath.DepthMask(5f, 5f, 0.05f), 0.001f);
    }

    [Test]
    public void ScreenUV_MapsCenter()
    {
        Vector2 uv = CameraOcclusionMath.ScreenUV(new Vector3(960f, 540f, 5f), 1920, 1080);
        Assert.AreEqual(0.5f, uv.x, 0.001f);
        Assert.AreEqual(0.5f, uv.y, 0.001f);
    }

    [Test]
    public void IsInFront_BehindCamera_False()
    {
        Assert.IsFalse(CameraOcclusionMath.IsInFront(new Vector3(0f, 0f, -1f)));
    }

    [Test]
    public void PickClosestRenderer_PicksHitChild()
    {
        GameObject a = GameObject.CreatePrimitive(PrimitiveType.Cube);
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        a.transform.position = Vector3.zero;
        b.transform.position = new Vector3(10f, 0f, 0f);

        Renderer picked = CameraOcclusionMath.PickClosestRenderer(
            new[] { a.GetComponent<Renderer>(), b.GetComponent<Renderer>() },
            new Vector3(9.9f, 0f, 0f));

        Assert.AreSame(b.GetComponent<Renderer>(), picked);

        Object.DestroyImmediate(a);
        Object.DestroyImmediate(b);
    }
}
```

```csharp
using NUnit.Framework;
using UnityEngine;

public class CameraOcclusionMaterialUtilTests
{
    [Test]
    public void CopyBaseLook_FromUrpLit()
    {
        Shader srcShader = Shader.Find("Universal Render Pipeline/Lit");
        Shader dstShader = Shader.Find("Custom/CameraOcclusionDissolve");
        Assert.IsNotNull(srcShader, "URP Lit не найден");
        Assert.IsNotNull(dstShader, "CameraOcclusionDissolve не найден");

        Material source = new Material(srcShader);
        Material target = new Material(dstShader);
        Texture2D texture = new Texture2D(2, 2);
        Color color = new Color(0.2f, 0.3f, 0.4f, 1f);
        source.SetTexture("_BaseMap", texture);
        source.SetColor("_BaseColor", color);

        CameraOcclusionMaterialUtil.CopyBaseLook(source, target);

        Assert.AreSame(texture, target.GetTexture("_MainTex"));
        Assert.AreEqual(color, target.GetColor("_BaseColor"));

        Object.DestroyImmediate(source);
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(texture);
    }

    [Test]
    public void CopyBaseLook_FromColorOnlyShader()
    {
        Shader srcShader = Shader.Find("Sprites/Default");
        Shader dstShader = Shader.Find("Custom/CameraOcclusionDissolve");
        Assert.IsNotNull(srcShader, "Sprites/Default не найден");
        Assert.IsNotNull(dstShader, "CameraOcclusionDissolve не найден");

        Material source = new Material(srcShader);
        Material target = new Material(dstShader);
        Texture2D texture = new Texture2D(2, 2);
        Color color = new Color(0.7f, 0.1f, 0.2f, 1f);
        source.SetTexture("_MainTex", texture);
        source.SetColor("_Color", color);

        CameraOcclusionMaterialUtil.CopyBaseLook(source, target);

        Assert.AreSame(texture, target.GetTexture("_MainTex"));
        Assert.AreEqual(color, target.GetColor("_BaseColor"));

        Object.DestroyImmediate(source);
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(texture);
    }
}
```

- [ ] **Step 2: Запустить тесты и убедиться, что они падают**

`run_tests({ mode: "EditMode", test_names: ["CameraOcclusionMathTests", "CameraOcclusionMaterialUtilTests"] })`, затем `get_test_job`.
Ожидание: ошибки компиляции «тип не найден».

- [ ] **Step 3: Реализовать `CameraOcclusionMath`**

```csharp
using UnityEngine;

/// <summary>Чистые расчёты камеры: земля, экранная маска и выбор рендерера.</summary>
public static class CameraOcclusionMath
{
    /// <summary>Считается ли попадание землёй: террейн, слой или верхняя нормаль.</summary>
    public static bool IsGround(
        bool isTerrainCollider,
        int layer,
        Vector3 hitNormal,
        LayerMask groundMask,
        float normalThreshold)
    {
        if (isTerrainCollider) return true;
        if ((groundMask.value & (1 << layer)) != 0) return true;
        return hitNormal.y >= normalThreshold;
    }

    /// <summary>Переводит пиксельную точку экрана в UV 0..1.</summary>
    public static Vector2 ScreenUV(Vector3 screenPoint, int screenWidth, int screenHeight)
    {
        return new Vector2(screenPoint.x / screenWidth, screenPoint.y / screenHeight);
    }

    /// <summary>Герой перед камерой (иначе эффект не нужен).</summary>
    public static bool IsInFront(Vector3 screenPoint)
    {
        return screenPoint.z > 0f;
    }

    /// <summary>Дистанция камеры с учётом земли и минимального приближения.</summary>
    public static float GroundSafeDistance(
        float idealDistance,
        float groundHitDistance,
        float clearance,
        float minDistance)
    {
        float lower = Mathf.Min(minDistance, idealDistance);
        return Mathf.Clamp(groundHitDistance - clearance, lower, idealDistance);
    }

    /// <summary>1 — пиксель ближе героя, 0 — дальше, 0.5 — на его глубине.</summary>
    public static float DepthMask(float heroDistance, float pixelDistance, float bias)
    {
        if (bias <= 0f) return pixelDistance <= heroDistance ? 1f : 0f;
        return Mathf.Clamp01((heroDistance + bias - pixelDistance) / (2f * bias));
    }

    /// <summary>Ближайший к точке попадания рендерер из кандидатов.</summary>
    public static Renderer PickClosestRenderer(Renderer[] candidates, Vector3 hitPoint)
    {
        Renderer best = null;
        float bestDistance = float.MaxValue;

        for (int i = 0; i < candidates.Length; i++)
        {
            Renderer candidate = candidates[i];
            if (candidate == null) continue;

            float distance = candidate.bounds.SqrDistance(hitPoint);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }
}
```

- [ ] **Step 4: Реализовать `CameraOcclusionMaterialUtil`**

```csharp
using UnityEngine;

/// <summary>Переносит базовый вид исходного материала в dissolve-материал.</summary>
public static class CameraOcclusionMaterialUtil
{
    /// <summary>Копирует основную текстуру и цвет, не трогая остальные свойства.</summary>
    public static void CopyBaseLook(Material source, Material target)
    {
        if (source == null || target == null) return;

        Texture texture = source.HasProperty("_BaseMap")
            ? source.GetTexture("_BaseMap")
            : source.HasProperty("_MainTex")
                ? source.GetTexture("_MainTex")
                : source.mainTexture;

        if (texture != null) target.SetTexture("_MainTex", texture);

        Color color = source.HasProperty("_BaseColor")
            ? source.GetColor("_BaseColor")
            : source.HasProperty("_Color")
                ? source.GetColor("_Color")
                : source.color;

        target.SetColor("_BaseColor", color);
    }
}
```

- [ ] **Step 5: Запустить тесты и убедиться, что они проходят**

Тесты материала требуют готового шейдера из Task 3. Если Task 3 ещё не выполнен, временно запустить только `CameraOcclusionMathTests`; тесты материала — после Task 3.

- [ ] **Step 6: Коммит**

```bash
git add Assets/Scripts/Player/Camera/CameraOcclusionMath.cs Assets/Scripts/Player/Camera/CameraOcclusionMaterialUtil.cs Assets/Tests/EditMode/CameraOcclusionMathTests.cs Assets/Tests/EditMode/CameraOcclusionMaterialUtilTests.cs
git commit -m "feat(camera): математика окклюзии и перенос вида материала"
```

---

## Task 3: Шейдер `CameraOcclusionDissolve` и материал

**Files:**
- Create: `Assets/Shader/CameraOcclusionDissolve.shader`
- Create: `Assets/Shader/CameraOcclusionDissolve.mat`
- Test: `Assets/Tests/EditMode/CameraOcclusionAssetTests.cs`

**Interfaces:**
- Consumes: глобальные `_OcclusionHeroScreen` (`float4`: xy — UV героя, z — расстояние до героя, w — 1 если герой перед камерой), `_OcclusionRadius`, `_OcclusionSoftness`.
- Produces: шейдер `Custom/CameraOcclusionDissolve`, материал с тем же шейдером, свойства `_DissolveAmount`, `_MainTex`, `_BaseColor`, `_NoiseTex`, `_EdgeColor`.

- [ ] **Step 1: Написать падающий тест ассетов**

```csharp
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public class CameraOcclusionAssetTests
{
    private const string MaterialPath = "Assets/Shader/CameraOcclusionDissolve.mat";

    [Test]
    public void Shader_Exists()
    {
        Assert.IsNotNull(Shader.Find("Custom/CameraOcclusionDissolve"));
    }

    [Test]
    public void Material_UsesShader()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        Assert.IsNotNull(material);
        Assert.AreEqual("Custom/CameraOcclusionDissolve", material.shader.name);
    }

    [Test]
    public void Material_HasProperties()
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        Assert.IsNotNull(material);
        Assert.IsTrue(material.HasProperty("_DissolveAmount"));
        Assert.IsTrue(material.HasProperty("_MainTex"));
        Assert.IsTrue(material.HasProperty("_BaseColor"));
        Assert.IsTrue(material.HasProperty("_NoiseTex"));
        Assert.IsTrue(material.HasProperty("_EdgeColor"));
    }
}
```

- [ ] **Step 2: Запустить тесты и убедиться, что они падают**

`run_tests({ mode: "EditMode", test_names: ["CameraOcclusionAssetTests"] })` → `get_test_job`.
Ожидание: `Shader.Find` возвращает null / материал не найден.

- [ ] **Step 3: Создать шейдер**

Файл `Assets/Shader/CameraOcclusionDissolve.shader`, имя `Custom/CameraOcclusionDissolve`.
Основа — `DissolveURP`; отличия ниже.

Свойства:

```hlsl
[MainTexture] _MainTex ("Main Texture", 2D) = "white" {}
[MainColor]   _BaseColor ("Base Color", Color) = (1,1,1,1)
_NoiseTex ("Noise Texture (R)", 2D) = "white" {}
_NoiseStrength ("Noise Strength", Range(0, 0.5)) = 0.05
_DissolveAmount ("Dissolve Amount", Range(0, 1)) = 0
[HDR] _EdgeColor ("Edge Color", Color) = (1, 0.5, 0, 1)
_EdgeWidth ("Edge Width", Range(0.001, 0.5)) = 0.08
_Smoothness ("Smoothness", Range(0, 1)) = 0.2
_Metallic ("Metallic", Range(0, 1)) = 0
```

Глобальные (не в Properties, задаются скриптом):

```hlsl
float4 _OcclusionHeroScreen;
float  _OcclusionRadius;
float  _OcclusionSoftness;
```

Forward-пасс: `ZWrite Off`, `Blend SrcAlpha OneMinusSrcAlpha`, `Cull Back`, теги URP Transparent. В `Varyings` добавить `float4 screenPos : TEXCOORD6` и считать в вершине `o.screenPos = ComputeScreenPos(o.positionCS);`.

Фрагмент (после существующего расчёта `mainCol`, `diffuse`, `ambient`, `fog`):

```hlsl
float2 screenUV = i.screenPos.xy / i.screenPos.w;
float2 delta = screenUV - _OcclusionHeroScreen.xy;
delta.x *= _ScreenParams.x / _ScreenParams.y;

float noise = SAMPLE_TEXTURE2D(
    _NoiseTex, sampler_NoiseTex,
    screenUV * _NoiseTex_ST.xy + _NoiseTex_ST.zw).r;

float softness = max(_OcclusionSoftness, 0.001);
float distanceFromHero = length(delta) + (noise - 0.5) * _NoiseStrength;
float mask = 1.0 - smoothstep(_OcclusionRadius, _OcclusionRadius + softness, distanceFromHero);

float pixelDistance = distance(_WorldSpaceCameraPos, i.positionWS);
float depthMask = 1.0 - smoothstep(_OcclusionHeroScreen.z - 0.05, _OcclusionHeroScreen.z + 0.05, pixelDistance);

float hole = saturate(mask * _DissolveAmount * depthMask * _OcclusionHeroScreen.w);
float edge = saturate(1.0 - abs(hole - 0.5) * 2.0 / max(_EdgeWidth, 0.001));

half3 color = mainCol.rgb * (diffuse + ambient);
color += _EdgeColor.rgb * edge * _DissolveAmount;
color = MixFog(color, i.fogCoord);

half alpha = saturate(1.0 - hole + edge * _DissolveAmount);
return half4(color, alpha);
```

Пассы `ShadowCaster`, `DepthOnly`, `DepthNormals` скопировать из `DissolveURP`, но убрать `clip(noise - _DissolveAmount)` — объект продолжает отбрасывать тень и писать depth, пока растворяется только его часть.

- [ ] **Step 4: Создать материал**

Дождаться компиляции шейдера (`read_console`, фильтр `Error` — пусто), затем:

```csharp
// execute_code
var path = "Assets/Shader/CameraOcclusionDissolve.mat";
if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
var shader = Shader.Find("Custom/CameraOcclusionDissolve");
var material = new Material(shader);
material.SetTexture("_NoiseTex", AssetDatabase.LoadAssetAtPath<Texture2D>(
    "Assets/Unity Technologies/AllIn1VfxToolkit/Demo & Assets/Textures/Noise/PerlinNoise.png"));
material.SetFloat("_NoiseStrength", 0.06f);
material.SetFloat("_EdgeWidth", 0.08f);
material.SetColor("_EdgeColor", new Color(1f, 0.55f, 0.15f, 1f));
AssetDatabase.CreateAsset(material, "Assets/Shader/CameraOcclusionDissolve.mat");
AssetDatabase.SaveAssets();
```

Альтернатива: `tools.unityMCP.manage_material({ action: "create", material_path: "Assets/Shader/CameraOcclusionDissolve.mat", shader: "Custom/CameraOcclusionDissolve", properties: { ... } })` и затем выставить `_NoiseTex`/цвета через `set_material_shader_property` / `set_material_color`.

- [ ] **Step 5: Запустить тесты и убедиться, что они проходят**

`run_tests` по `CameraOcclusionAssetTests`, `CameraOcclusionMathTests`, `CameraOcclusionMaterialUtilTests`.
Ожидание: `failed = 0`. Если тесты материала падают — проверить, что материал и шейдер импортированы.

- [ ] **Step 6: Коммит**

```bash
git add Assets/Shader/CameraOcclusionDissolve.shader Assets/Shader/CameraOcclusionDissolve.mat Assets/Tests/EditMode/CameraOcclusionAssetTests.cs
git commit -m "feat(camera): шейдер частичного растворения окклюдеров"
```

---

## Task 4: Компонент `CameraOcclusionDissolve`

**Files:**
- Modify: `Assets/Scripts/Player/Camera/BazeCharacterRotation.cs`
- Create: `Assets/Scripts/Player/Camera/CameraOcclusionDissolve.cs`

**Interfaces:**
- Consumes: `BazeCharacterRotation.Target`, `BazeCharacterRotation.CurrentCameraPosition`, `CameraOcclusionMath`, `CameraOcclusionMaterialUtil`, материал `CameraOcclusionDissolve.mat`.
- Produces: компонент на `CameraContainer`, который двигает камеру от земли и растворяет окклюдеры.

- [ ] **Step 1: Добавить публичные свойства в `BazeCharacterRotation` без смены кодировки**

PowerShell (Windows-1251):

```powershell
$path = "Assets/Scripts/Player/Camera/BazeCharacterRotation.cs"
$enc = [System.Text.Encoding]::GetEncoding(1251)
$text = [System.IO.File]::ReadAllText($path, $enc)
$anchor = "    public void SetTarget(Transform newTarget)"
$insert = @"
    public Transform Target => target;

    public Vector3 CurrentCameraPosition
    {
        get => currentCameraPosition;
        set => currentCameraPosition = value;
    }

"@
if (-not $text.Contains($anchor)) { throw "SetTarget not found" }
$text = $text.Replace($anchor, $insert + $anchor)
[System.IO.File]::WriteAllText($path, $text, $enc)
```

Проверить: `git diff -- Assets/Scripts/Player/Camera/BazeCharacterRotation.cs` показывает только добавленные строки; русские комментарии не превратились в мусор.

- [ ] **Step 2: Создать `CameraOcclusionDissolve.cs`**

Скелет:

```csharp
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Держит камеру над землёй и растворяет только тот кусок препятствия,
/// который закрывает героя. Вешается на CameraContainer.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public class CameraOcclusionDissolve : MonoBehaviour
{
    private const string OccluderLayerName = "CameraOccluder";

    [Header("References")]
    [SerializeField] private Transform target;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private Material templateMaterial;

    [Header("Occluders")]
    [SerializeField] private LayerMask occluderMask;
    [SerializeField] private float anchorHeight = 1.5f;
    [SerializeField] private float sphereRadius = 0.25f;
    [SerializeField] private int maxOccluders = 8;

    [Header("Ground")]
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private float groundCheckRadius = 0.25f;
    [SerializeField] private float groundNormalThreshold = 0.7f;
    [SerializeField] private float groundClearance = 0.35f;
    [SerializeField] private float minGroundDistance = 1.2f;

    [Header("Fade")]
    [SerializeField] private float fadeIn = 0.12f;
    [SerializeField] private float fadeOut = 0.25f;
    [SerializeField] private float holdTime = 0.10f;

    [Header("Screen Mask")]
    [SerializeField] private float maskRadius = 0.18f;
    [SerializeField] private float maskSoftness = 0.06f;

    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    private readonly RaycastHit[] occluderHits = new RaycastHit[32];
    private readonly List<Renderer> seen = new List<Renderer>(8);
    private readonly Dictionary<Renderer, OccluderState> active = new Dictionary<Renderer, OccluderState>();
    private BazeCharacterRotation manualRotation;

    private sealed class OccluderState
    {
        public Renderer Renderer;
        public Material[] Original;
        public Material[] Fade;
        public float Amount;
        public float LastSeen;
    }

    private void Awake()
    {
        manualRotation = GetComponent<BazeCharacterRotation>();
        if (target == null && manualRotation != null) target = manualRotation.Target;
        if (target == null) target = transform.parent;
        if (cameraTransform == null)
        {
            Camera childCamera = GetComponentInChildren<Camera>();
            if (childCamera != null) cameraTransform = childCamera.transform;
        }
        if (occluderMask.value == 0) occluderMask = LayerMask.GetMask(OccluderLayerName);
    }

    private void LateUpdate()
    {
        if (target == null || cameraTransform == null || templateMaterial == null) return;

        Vector3 anchor = target.position + Vector3.up * anchorHeight;
        ApplyGroundClamp(anchor);
        UpdateScreenMask(anchor);
        CollectOccluders(anchor);
        UpdateFades();
    }

    private void ApplyGroundClamp(Vector3 anchor)
    {
        // SphereCast из якоря в камеру; ближайшая земля; сдвиг камеры по линии.
        // После сдвига записать manualRotation.CurrentCameraPosition.
    }

    private void UpdateScreenMask(Vector3 anchor)
    {
        // Shader.SetGlobalVector("_OcclusionHeroScreen", ...)
        // Shader.SetGlobalFloat("_OcclusionRadius", maskRadius)
        // Shader.SetGlobalFloat("_OcclusionSoftness", maskSoftness)
    }

    private void CollectOccluders(Vector3 anchor)
    {
        // SphereCastNonAlloc камера -> якорь по occluderMask; отфильтровать террейн и цель;
        // ResolveRenderer -> PickClosestRenderer; EnsureState; LastSeen = Time.time.
    }

    private void UpdateFades()
    {
        // approximate Amount к 1 для seen и к 0 после holdTime; SetFloat("_DissolveAmount");
        // при 0 вернуть оригинальные материалы и удалить запись.
    }

    private void EnsureState(Renderer renderer)
    {
        // sharedMaterials -> копии templateMaterial + CopyBaseLook; renderer.sharedMaterials = fade.
    }

    private Renderer ResolveRenderer(RaycastHit hit)
    {
        // Renderer с того же объекта, родителя или детей; CameraOcclusionMath.PickClosestRenderer.
    }

    private bool IsChildOfTarget(Transform candidate)
    {
        return candidate == target || candidate.IsChildOf(target);
    }

    private void RestoreAll()
    {
        // вернуть Original, Destroy(Fade), очистить active.
    }

    private void OnDisable() => RestoreAll();
    private void OnDestroy() => RestoreAll();
}
```

Требования к реализации:

- В `ApplyGroundClamp` маска: `groundMask.value == 0 ? ~0 : groundMask.value`; перебрать `groundHits`, взять минимальный `hit.distance` среди `CameraOcclusionMath.IsGround(...)` и не детей цели.
- Если земля ближе камеры: `float safe = CameraOcclusionMath.GroundSafeDistance(distance, nearest, groundClearance, minGroundDistance); cameraTransform.position = anchor + direction * safe;` и `if (manualRotation != null) manualRotation.CurrentCameraPosition = cameraTransform.position;`.
- В `UpdateScreenMask`: `Vector3 screen = camera.WorldToScreenPoint(anchor); bool inFront = CameraOcclusionMath.IsInFront(screen); Vector2 uv = CameraOcclusionMath.ScreenUV(screen, Screen.width, Screen.height); float heroDistance = Vector3.Distance(cameraTransform.position, anchor);` затем `Shader.SetGlobalVector("_OcclusionHeroScreen", new Vector4(uv.x, uv.y, heroDistance, inFront ? 1f : 0f));`.
- В `CollectOccluders`: `seen.Clear()`; `int count = Physics.SphereCastNonAlloc(cameraTransform.position, sphereRadius, direction, occluderHits, distance, occluderMask, QueryTriggerInteraction.Ignore);`; пропускать `hit.collider is TerrainCollider`, `IsChildOfTarget(hit.collider.transform)`, `hit.collider == null`; `Renderer renderer = ResolveRenderer(hit);`; если не null — `seen.Add(renderer); EnsureState(renderer); state.LastSeen = Time.time;`. Ограничить `seen.Count` до `maxOccluders`.
- В `UpdateFades`: идти по копии ключей `active`; `bool isSeen = seen.Contains(state.Renderer);`; если seen — `Amount = Mathf.MoveTowards(Amount, 1f, Time.deltaTime / Mathf.Max(0.0001f, fadeIn));`; иначе если `Time.time - LastSeen > holdTime` — к 0 с `fadeOut`; каждому `Fade[i].SetFloat("_DissolveAmount", Amount)`; если `Amount <= 0f && !isSeen` — вернуть `Original`, уничтожить `Fade`, удалить ключ. Итерацию по ключам делать через `List<Renderer>` или копию массива, чтобы не менять словарь во время `foreach`.
- `EnsureState`: если уже есть — выйти. `Material[] originals = renderer.sharedMaterials;` если пусто — выйти. Создать `fade[i] = new Material(templateMaterial); CameraOcclusionMaterialUtil.CopyBaseLook(originals[i], fade[i]); fade[i].SetFloat("_DissolveAmount", 0f);` затем `renderer.sharedMaterials = fade;`.
- `ResolveRenderer`: собрать кандидатов: `hit.collider.GetComponent<Renderer>()`, `hit.collider.GetComponentInParent<Renderer>()`, `hit.collider.GetComponentsInChildren<Renderer>()`; сложить в `List<Renderer>` без дублей; вернуть `CameraOcclusionMath.PickClosestRenderer(candidates.ToArray(), hit.point)`. Чтобы не аллоцировать каждый кадр, использовать переиспользуемый `List<Renderer> candidateBuffer` и массив; допустимо аллоцировать только при первом попадании, но лучше переиспользовать.
- `RestoreAll`: для каждой записи вернуть `Original`, `Destroy` каждый `Fade` (в play mode), очистить `active`. Не вызывать `DestroyImmediate` в play mode.
- В `Awake` если `templateMaterial == null` — `Debug.LogWarning("CameraOcclusionDissolve: не назначен templateMaterial", this);` и компонент ничего не делает.

- [ ] **Step 3: Проверить компиляцию**

`read_console({ types: ["error"], count: 20 })` — пусто. Если есть ошибки — исправить.

- [ ] **Step 4: Коммит**

```bash
git add Assets/Scripts/Player/Camera/BazeCharacterRotation.cs Assets/Scripts/Player/Camera/CameraOcclusionDissolve.cs
git commit -m "feat(camera): компонент наземного приближения и растворения окклюдеров"
```

---

## Task 5: Отключить зум и повесить компонент на префаб

**Files:**
- Modify: `Assets/Scripts/Player/Camera/BazeCharacterRotation.cs`
- Modify: `Assets/Scripts/Player/Camera/CameraContainer.prefab`

**Interfaces:**
- Consumes: `CameraOcclusionDissolve`, материал `Assets/Shader/CameraOcclusionDissolve.mat`.
- Produces: камера больше не вызывает `AvoidObstacles`; на `CameraContainer` есть компонент с назначенным материалом.

- [ ] **Step 1: Убрать вызов `AvoidObstacles` (Windows-1251)**

```powershell
$path = "Assets/Scripts/Player/Camera/BazeCharacterRotation.cs"
$enc = [System.Text.Encoding]::GetEncoding(1251)
$text = [System.IO.File]::ReadAllText($path, $enc)
$old = "Vector3 finalCameraPosition = AvoidObstacles(idealCameraPosition);"
$new = "Vector3 finalCameraPosition = idealCameraPosition;"
if (-not $text.Contains($old)) { throw "AvoidObstacles call not found" }
$text = $text.Replace($old, $new)
[System.IO.File]::WriteAllText($path, $text, $enc)
```

Проверить: `Select-String -Path Assets/Scripts/Player/Camera/BazeCharacterRotation.cs -Pattern "finalCameraPosition = idealCameraPosition"` находит строку; `git diff` показывает одну замену.

- [ ] **Step 2: Добавить компонент в префаб**

Вариант через prefab stage:

1. `manage_prefabs({ action: "open_prefab_stage", prefab_path: "Assets/Scripts/Player/Camera/CameraContainer.prefab" })`
2. `manage_components({ action: "add", target: "CameraContainer", component_type: "CameraOcclusionDissolve" })`
3. `manage_components({ action: "set_property", target: "CameraContainer", component_type: "CameraOcclusionDissolve", property: "templateMaterial", value: { path: "Assets/Shader/CameraOcclusionDissolve.mat" } })`
4. `manage_prefabs({ action: "save_prefab_stage" })`
5. `manage_prefabs({ action: "close_prefab_stage" })`

Если prefab stage не работает, использовать `manage_prefabs({ action: "modify_contents", prefab_path: "...", components_to_add: ["CameraOcclusionDissolve"], component_properties: { "CameraOcclusionDissolve": { "templateMaterial": { "path": "Assets/Shader/CameraOcclusionDissolve.mat" } } } })`.

`occluderMask`, `groundMask`, `target`, `cameraTransform` оставить пустыми: `Awake` подставит слой по имени, цель — из `BazeCharacterRotation`, камеру — из дочернего `Camera`.

- [ ] **Step 3: Проверить префаб и консоль**

`manage_prefabs({ action: "get_info", prefab_path: "Assets/Scripts/Player/Camera/CameraContainer.prefab" })` — компонент в списке. `read_console` — без ошибок.

- [ ] **Step 4: Коммит**

```bash
git add Assets/Scripts/Player/Camera/BazeCharacterRotation.cs Assets/Scripts/Player/Camera/CameraContainer.prefab
git commit -m "feat(camera): отключить зум и включить растворение окклюдеров"
```

---

## Task 6: Проверка в игре и настройка

**Files:**
- Modify (по результатам): `Assets/Scripts/Player/Camera/CameraOcclusionDissolve.cs`, `Assets/Shader/CameraOcclusionDissolve.mat`

**Interfaces:**
- Consumes: все предыдущие задачи.
- Produces: подтверждённое поведение и подобранные значения.

- [ ] **Step 1: Прогнать все EditMode-тесты**

`run_tests({ mode: "EditMode", test_names: ["CameraOccluderLayerTests", "CameraOcclusionMathTests", "CameraOcclusionMaterialUtilTests", "CameraOcclusionAssetTests"] })` → `get_test_job`.
Ожидание: `failed = 0`.

- [ ] **Step 2: Проверить стену**

1. Открыть `Assets/Scenes/Game.unity`.
2. Выделить стену между камерой и героем и применить `Tools/Camera Occlusion/Assign Selected to CameraOccluder`.
3. Войти в play mode.
4. Покрутить камеру так, чтобы стена оказалась между камерой и героем.
   Ожидание: дистанция камеры не меняется; вокруг героя появляется «дыра»; стена вне круга видна; после отворота камеры стена возвращается.

- [ ] **Step 3: Проверить землю**

1. Навести камеру на склон/холм так, чтобы земля оказалась между камерой и героем.
2. Ожидание: камера подъезжает к герою, но остаётся над землёй; земля не растворяется; после отворота камера возвращается на дистанцию.

- [ ] **Step 4: Проверить врага и многокомпонентный объект**

1. Поместить врага (или его префаб) на слой `CameraOccluder`.
2. Поставить его между камерой и героем.
3. Ожидание: растворяется только рендерер врага, попавший под луч; остальные части (оружие, щит) не трогаются.
4. Повторить для дома с несколькими дочерними мешами: растворяется ближайший к лучу меш, а не весь дом.

- [ ] **Step 5: Проверить утечки материалов**

1. Выйти из play mode.
2. Снова войти и выйти.
3. Ожидание: в консоли нет ошибок; объекты не остаются «растворёнными»; материалы возвращаются.

- [ ] **Step 6: Подобрать значения**

При необходимости изменить в инспекторе `CameraContainer`:
- `maskRadius` (0.14–0.22), `maskSoftness` (0.04–0.10) — размер и мягкость «дыры»;
- `fadeIn` (0.08–0.15), `fadeOut` (0.2–0.35), `holdTime` (0.05–0.15);
- `groundClearance` (0.25–0.5), `minGroundDistance` (1.0–1.5).

Значения записать в префаб (не только в сцену), чтобы они применялись во всех сценах.

- [ ] **Step 7: Коммит**

```bash
git add Assets/Scripts/Player/Camera/CameraOcclusionDissolve.cs Assets/Shader/CameraOcclusionDissolve.mat Assets/Scripts/Player/Camera/CameraContainer.prefab
git commit -m "chore(camera): подобрать параметры растворения окклюдеров"
```

---

## Self-Review

- **Spec coverage:** слой (Task 1), шейдер (Task 3), скрипт и земля (Task 4), отключение зума и префаб (Task 5), приёмка (Task 6). Все пункты 7.1–7.5 покрыты.
- **Step scan:** каждый шаг — одно действие с проверяемым результатом; код дан только для формул, сигнатур и точных значений.
- **Type consistency:** `CameraOcclusionMath`, `CameraOcclusionMaterialUtil`, `CameraOcclusionDissolve`, `BazeCharacterRotation.Target`/`CurrentCameraPosition` используются с одинаковыми именами и сигнатурами во всех задачах.
- **Review Focus:** пять пунктов закреплены тестами в Task 2; утечка материалов проверяется вручную в Task 6.
- **Proportion:** план описывает решения и проверки, а не переписывает тела методов; шейдер и компонент реализуются по сигнатурам и формулам.
