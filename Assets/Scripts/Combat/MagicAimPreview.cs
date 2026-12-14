using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Визуальная часть прицеливания магии: прицел для прямых снарядов,
/// предсказанная дуга с областью падения и кольцо зоны на земле.
/// Создаётся кодом, в сцене ничего не хранит.
/// </summary>
public class MagicAimPreview : MonoBehaviour
{
    private const int ArcSamples = 36;
    private const int RingSamples = 40;

    private Canvas canvas;
    private RectTransform crosshairRoot;
    private Image[] crosshairParts;
    private LineRenderer pathLine;
    private LineRenderer ringLine;
    private TextMeshProUGUI label;
    private Material lineMaterial;
    private readonly Vector3[] arcPoints = new Vector3[ArcSamples];
    private readonly Vector3[] ringPoints = new Vector3[RingSamples];
    private bool built;
    private bool visible;

    private void Awake()
    {
        EnsureBuilt();
    }

    public void SetVisible(bool value)
    {
        if (canvas == null)
        {
            built = false;
            EnsureBuilt();
        }

        visible = value;

        if (canvas != null) canvas.gameObject.SetActive(value);
        if (!value)
        {
            if (pathLine != null) pathLine.gameObject.SetActive(false);
            if (ringLine != null) ringLine.gameObject.SetActive(false);
        }
    }

    public void Hide() => SetVisible(false);

    /// <summary>Показывает прицел для текущей способности. Вызывается каждый кадр.</summary>
    public void Show(MagicSpellSpec spec, AbilityData ability, string status, bool canCast)
    {
        if (canvas == null)
        {
            built = false;
            EnsureBuilt();
        }

        if (ability == null || canvas == null) return;

        if (!visible) SetVisible(true);

        Color color = canCast
            ? MagicElementInfo.GetColor(spec.Element)
            : new Color(0.95f, 0.3f, 0.25f, 1f);

        MagicAimMode mode = spec.AimMode;

        bool showCrosshair = mode == MagicAimMode.Crosshair;
        bool showPath = mode == MagicAimMode.Crosshair || mode == MagicAimMode.Arc;
        bool showRing = mode == MagicAimMode.Arc || mode == MagicAimMode.GroundArea;

        crosshairRoot.gameObject.SetActive(showCrosshair);
        if (showCrosshair) ApplyCrosshairColor(color);

        pathLine.gameObject.SetActive(showPath);
        if (showPath) DrawPath(spec, color);

        ringLine.gameObject.SetActive(showRing);
        if (showRing) DrawRing(spec.AimPoint, Mathf.Max(0.25f, spec.Radius), color, spec.Layers);

        UpdateLabel(ability, status, canCast, color);
    }

    private void EnsureBuilt()
    {
        if (built) return;
        built = true;

        GameObject canvasGo = new GameObject(
            "MagicAimCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler));

        canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 950;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildCrosshair(canvasGo.transform);
        BuildLines();
        BuildLabel(canvasGo.transform);

        canvasGo.SetActive(false);
    }

    private void BuildCrosshair(Transform parent)
    {
        GameObject root = new GameObject("Crosshair", typeof(RectTransform));
        root.transform.SetParent(parent, false);

        crosshairRoot = root.GetComponent<RectTransform>();
        crosshairRoot.anchorMin = new Vector2(0.5f, 0.5f);
        crosshairRoot.anchorMax = new Vector2(0.5f, 0.5f);
        crosshairRoot.pivot = new Vector2(0.5f, 0.5f);
        crosshairRoot.sizeDelta = new Vector2(40f, 40f);
        crosshairRoot.anchoredPosition = Vector2.zero;

        crosshairParts = new Image[5];
        crosshairParts[0] = CreateCrosshairPart(crosshairRoot, "Top", new Vector2(2f, 9f), new Vector2(0f, 12f));
        crosshairParts[1] = CreateCrosshairPart(crosshairRoot, "Bottom", new Vector2(2f, 9f), new Vector2(0f, -12f));
        crosshairParts[2] = CreateCrosshairPart(crosshairRoot, "Left", new Vector2(9f, 2f), new Vector2(-12f, 0f));
        crosshairParts[3] = CreateCrosshairPart(crosshairRoot, "Right", new Vector2(9f, 2f), new Vector2(12f, 0f));
        crosshairParts[4] = CreateCrosshairPart(crosshairRoot, "Dot", new Vector2(3f, 3f), Vector2.zero);
    }

    private static Image CreateCrosshairPart(RectTransform parent, string partName, Vector2 size,
        Vector2 position)
    {
        GameObject part = new GameObject(partName, typeof(RectTransform), typeof(CanvasRenderer),
            typeof(Image));
        part.transform.SetParent(parent, false);

        RectTransform rect = part.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        Image image = part.GetComponent<Image>();
        image.raycastTarget = false;
        image.color = Color.white;
        return image;
    }

    private void BuildLines()
    {
        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Standard");

        if (shader != null)
        {
            lineMaterial = new Material(shader) { name = "MagicAimLine", hideFlags = HideFlags.DontSave };
        }

        pathLine = CreateLine("Path", 0.08f);
        ringLine = CreateLine("Ring", 0.12f);
        ringLine.loop = true;

        pathLine.gameObject.SetActive(false);
        ringLine.gameObject.SetActive(false);
    }

    private LineRenderer CreateLine(string lineName, float width)
    {
        GameObject go = new GameObject(lineName, typeof(LineRenderer));
        go.transform.SetParent(transform, false);

        LineRenderer line = go.GetComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.widthMultiplier = width;
        line.numCapVertices = 2;
        line.numCornerVertices = 2;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.generateLightingData = false;

        if (lineMaterial != null) line.material = lineMaterial;
        return line;
    }

    private void BuildLabel(Transform parent)
    {
        GameObject go = new GameObject("Hint", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(TextMeshProUGUI), typeof(Shadow));
        go.transform.SetParent(parent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(980f, 70f);
        rect.anchoredPosition = new Vector2(0f, -38f);

        label = go.GetComponent<TextMeshProUGUI>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = 19f;
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;

        if (TMP_Settings.defaultFontAsset != null)
            label.font = TMP_Settings.defaultFontAsset;

        Shadow shadow = go.GetComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(1.5f, -1.5f);
    }

    private void ApplyCrosshairColor(Color color)
    {
        Color imageColor = new Color(color.r, color.g, color.b, 0.95f);
        for (int i = 0; i < crosshairParts.Length; i++)
        {
            if (crosshairParts[i] != null) crosshairParts[i].color = imageColor;
        }
    }

    private void DrawPath(MagicSpellSpec spec, Color color)
    {
        if (pathLine == null) return;

        ApplyLineColor(pathLine, color);

        if (spec.AimMode == MagicAimMode.Arc)
        {
            float gravity = spec.ResolveGravity;
            float flightTime = Mathf.Max(0.1f, spec.ArcFlightTime);
            Vector3 start = spec.SpawnPoint;
            Vector3 velocity = MagicBallistics.SolveLaunchVelocity(start, spec.AimPoint, flightTime, gravity);

            for (int i = 0; i < ArcSamples; i++)
            {
                float t = flightTime * i / (ArcSamples - 1f);
                arcPoints[i] = MagicBallistics.Evaluate(start, velocity, gravity, t);
            }

            pathLine.positionCount = ArcSamples;
            pathLine.SetPositions(arcPoints);
        }
        else
        {
            pathLine.positionCount = 2;
            pathLine.SetPosition(0, spec.SpawnPoint);
            pathLine.SetPosition(1, spec.AimPoint);
        }
    }

    private void DrawRing(Vector3 center, float radius, Color color, LayerMask groundMask)
    {
        if (ringLine == null) return;

        ApplyLineColor(ringLine, color);
        Vector3 flatCenter = AimResolver.SnapToGround(center, 6f, groundMask, transform.root);
        flatCenter += Vector3.up * 0.03f;

        for (int i = 0; i < RingSamples; i++)
        {
            float angle = Mathf.PI * 2f * i / RingSamples;
            Vector3 point = flatCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            ringPoints[i] = AimResolver.SnapToGround(point, 4f, groundMask, transform.root) +
                            Vector3.up * 0.03f;
        }

        ringLine.positionCount = RingSamples;
        ringLine.SetPositions(ringPoints);
    }

    private void ApplyLineColor(LineRenderer line, Color color)
    {
        Color lineColor = new Color(color.r, color.g, color.b, 0.9f);
        line.startColor = lineColor;
        line.endColor = lineColor;

        if (lineMaterial != null)
            lineMaterial.color = lineColor;
    }

    private void UpdateLabel(AbilityData ability, string status, bool canCast, Color color)
    {
        if (label == null) return;

        string element = MagicElementInfo.GetDisplayName(ability.element);
        string action = canCast ? "ЛКМ — каст   ·   Q — отмена" : status;
        label.text = ability.displayName + "  ·  " + element + "\n" + action;
        label.color = canCast
            ? new Color(color.r, color.g, color.b, 1f)
            : new Color(1f, 0.55f, 0.5f, 1f);
    }

    private void OnDestroy()
    {
        if (lineMaterial != null) Destroy(lineMaterial);
        if (canvas != null) Destroy(canvas.gameObject);
    }
}
