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
    private const int RingSamples = 32;

    private Canvas canvas;
    private RectTransform crosshairRoot;
    private Image[] crosshairParts;
    private LineRenderer pathLine;
    private LineRenderer ringLine;
    private TextMeshProUGUI label;
    private Material lineMaterial;
    private readonly Vector3[] arcPoints = new Vector3[ArcSamples];
    private readonly Vector3[] ringPoints = new Vector3[RingSamples];
    private AbilityData labelAbility;
    private string labelAction;
    private bool labelCanCast;
    private bool built;
    private bool visible;

    private void Awake()
    {
        EnsureBuilt();
    }

    public void SetVisible(bool value)
    {
        visible = value;

        if (canvas == null)
        {
            // При уничтожении игрока не создаём новый Canvas ради Hide().
            if (!value)
            {
                if (pathLine != null) pathLine.gameObject.SetActive(false);
                if (ringLine != null) ringLine.gameObject.SetActive(false);
                return;
            }

            built = false;
            EnsureBuilt();
        }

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
        if (ability == null)
        {
            Hide();
            return;
        }

        if (canvas == null)
        {
            built = false;
            EnsureBuilt();
        }

        if (canvas == null) return;

        // Идемпотентно: Canvas мог быть пересоздан после потери сцены.
        SetVisible(true);
        if (canvas == null) return;

        Color color = canCast
            ? MagicElementInfo.GetColor(spec.Element)
            : new Color(0.95f, 0.3f, 0.25f, 1f);

        MagicAimMode mode = spec.AimMode;

        // Точка реального взрыва, а не просто точка под курсором: линия и кольцо
        // должны обрываться на стене/враге так же, как снаряд.
        Vector3 impact = MagicAimPrediction.ResolveImpact(spec, out bool blocked, out float impactTime);

        bool showCrosshair = mode == MagicAimMode.Crosshair;
        bool showPath = mode == MagicAimMode.Crosshair || mode == MagicAimMode.Arc;
        bool showRing = mode == MagicAimMode.Arc ||
                        mode == MagicAimMode.GroundArea ||
                        (mode == MagicAimMode.Crosshair &&
                         (spec.Delivery == AbilityDelivery.Projectile ||
                          spec.Delivery == AbilityDelivery.Impact));

        crosshairRoot.gameObject.SetActive(showCrosshair);
        if (showCrosshair) ApplyCrosshairColor(color);

        pathLine.gameObject.SetActive(showPath);
        if (showPath) DrawPath(spec, color, impact, impactTime);

        // Кольцо наземной зоны рисуем только при честной опоре под точкой попадания:
        // в небе/над пропастью зона отключается, путь и крестик остаются.
        LayerMask groundMask = spec.ResolveCollisionLayers;
        Vector3 groundPoint = impact;
        bool hasGround = false;
        float heightDelta = 0f;
        if (showRing)
        {
            hasGround = AimResolver.TrySnapToGround(impact, RingGroundProbeHeight, groundMask,
                transform.root, out groundPoint);
            if (hasGround)
            {
                heightDelta = Mathf.Abs(groundPoint.y - impact.y);
                if (mode == MagicAimMode.GroundArea)
                    hasGround = HasGroundSupport(impact, Mathf.Max(0.25f, spec.Radius), groundMask, groundPoint);
            }
        }

        bool ringVisible = showRing && MagicAimPreviewPolicy.RingVisibility(mode, hasGround, heightDelta);
        ringLine.gameObject.SetActive(ringVisible);
        if (ringVisible)
            DrawRing(impact, Mathf.Max(0.25f, spec.Radius), color, groundMask, true, groundPoint);

        UpdateLabel(ability, status, canCast, blocked, color);
    }

    private const float RingGroundProbeHeight = 6f;

    /// <summary>Под зоной GroundArea должна быть опора не только в центре, но и в радиусе.</summary>
    private bool HasGroundSupport(Vector3 center, float radius, LayerMask mask, Vector3 centerGround)
    {
        int support = 1;
        for (int i = 0; i < 4; i++)
        {
            float angle = Mathf.PI * 0.5f * i;
            Vector3 sample = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (radius * 0.5f);
            if (!AimResolver.TrySnapToGround(sample, RingGroundProbeHeight, mask, transform.root,
                    out Vector3 snapped)) continue;
            if (Mathf.Abs(snapped.y - centerGround.y) > 2f) continue;
            support++;
        }

        return support >= 2;
    }

    private void EnsureBuilt()
    {
        if (built) return;
        built = true;

        // При пересоздании Canvas старые мировые линии могли остаться жить.
        if (pathLine != null) Destroy(pathLine.gameObject);
        if (ringLine != null) Destroy(ringLine.gameObject);
        if (lineMaterial != null) Destroy(lineMaterial);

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

        if (lineMaterial == null)
        {
            Material builtinLine = Resources.GetBuiltinResource<Material>("Default-Line.mat");
            if (builtinLine != null)
            {
                lineMaterial = new Material(builtinLine)
                {
                    name = "MagicAimLine",
                    hideFlags = HideFlags.DontSave
                };
            }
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

        // Новый label после пересоздания Canvas обязан получить текст заново.
        labelAbility = null;
        labelAction = null;
    }

    private void ApplyCrosshairColor(Color color)
    {
        Color imageColor = new Color(color.r, color.g, color.b, 0.95f);
        for (int i = 0; i < crosshairParts.Length; i++)
        {
            if (crosshairParts[i] != null) crosshairParts[i].color = imageColor;
        }
    }

    private void DrawPath(MagicSpellSpec spec, Color color, Vector3 impact, float impactTime)
    {
        if (pathLine == null) return;

        ApplyLineColor(pathLine, color);

        if (spec.AimMode == MagicAimMode.Arc)
        {
            float gravity = spec.ResolveGravity;
            float flightTime = Mathf.Max(0.1f, spec.ArcFlightTime);
            Vector3 start = spec.SpawnPoint;
            Vector3 velocity = MagicBallistics.SolveLaunchVelocity(start, spec.AimPoint, flightTime, gravity);

            // Если дуга во что-то упёрлась, рисуем только реально пройденный участок.
            float drawTime = Mathf.Clamp(impactTime, 0.05f, flightTime);
            int count = Mathf.Clamp(
                Mathf.CeilToInt(ArcSamples * (drawTime / flightTime)), 2, ArcSamples);

            for (int i = 0; i < count; i++)
            {
                float t = drawTime * i / (count - 1f);
                arcPoints[i] = MagicBallistics.Evaluate(start, velocity, gravity, t);
            }

            pathLine.positionCount = count;
            pathLine.SetPositions(arcPoints);

            // Последняя точка — фактическое столкновение, а не соседний сэмпл.
            if (drawTime < flightTime)
                pathLine.SetPosition(count - 1, impact);
        }
        else
        {
            pathLine.positionCount = 2;
            pathLine.SetPosition(0, spec.SpawnPoint);
            pathLine.SetPosition(1, impact);
        }
    }

    private void DrawRing(Vector3 center, float radius, Color color, LayerMask groundMask,
        bool projectToGround, Vector3 groundPoint)
    {
        if (ringLine == null) return;

        ApplyLineColor(ringLine, color);
        Vector3 flatCenter = projectToGround ? groundPoint : center;
        flatCenter += Vector3.up * 0.03f;

        for (int i = 0; i < RingSamples; i++)
        {
            float angle = Mathf.PI * 2f * i / RingSamples;
            Vector3 point = flatCenter + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;

            if (projectToGround)
            {
                if (AimResolver.TrySnapToGround(point, 4f, groundMask, transform.root, out Vector3 snapped))
                {
                    // Не даём кольцу заползать на высокие стены: это уже не земля.
                    if (Mathf.Abs(snapped.y - flatCenter.y) > 3f)
                        snapped = new Vector3(snapped.x, flatCenter.y, snapped.z);

                    point = snapped;
                }
                else
                {
                    // Нет опоры под сегментом — не рисуем кольцо в воздухе.
                    point = new Vector3(point.x, flatCenter.y, point.z);
                }
            }

            ringPoints[i] = point + Vector3.up * 0.03f;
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
        {
            if (lineMaterial.HasProperty("_Color")) lineMaterial.SetColor("_Color", lineColor);
            if (lineMaterial.HasProperty("_BaseColor")) lineMaterial.SetColor("_BaseColor", lineColor);
        }
    }

    private void UpdateLabel(AbilityData ability, string status, bool canCast, bool blocked, Color color)
    {
        if (label == null) return;

        string element = MagicElementInfo.GetDisplayName(ability.element);
        string action;
        if (!canCast)
        {
            action = status;
        }
        else if (blocked)
        {
            action = "ЛКМ — каст   ·   Q — отмена   ·   путь перекрыт";
        }
        else
        {
            action = "ЛКМ — каст   ·   Q — отмена";
        }

        // Не пересобираем строку каждый кадр: прицел обновляется в LateUpdate.
        if (ability == labelAbility && action == labelAction && canCast == labelCanCast)
            return;

        labelAbility = ability;
        labelAction = action;
        labelCanCast = canCast;

        label.text = ability.displayName + "  ·  " + element + "\n" + action;
        label.color = canCast
            ? new Color(color.r, color.g, color.b, 1f)
            : new Color(1f, 0.55f, 0.5f, 1f);
    }

    private void OnDestroy()
    {
        if (pathLine != null) Destroy(pathLine.gameObject);
        if (ringLine != null) Destroy(ringLine.gameObject);
        if (lineMaterial != null) Destroy(lineMaterial);
        if (canvas != null) Destroy(canvas.gameObject);
    }
}

/// <summary>
/// Чистая политика видимости кольца прицела: кольцо рисуется только при наличии
/// опоры; для Crosshair/Arc точка взрыва должна быть у земли (|ΔY| ≤ 0.9 м),
/// для GroundArea достаточно найденной опоры в радиусе зоны.
/// </summary>
public static class MagicAimPreviewPolicy
{
    public const float NearGroundTolerance = 0.9f;

    public static bool RingVisibility(MagicAimMode mode, bool hasGround, float heightDelta)
    {
        if (!hasGround) return false;
        switch (mode)
        {
            case MagicAimMode.GroundArea:
                return true;
            case MagicAimMode.Crosshair:
            case MagicAimMode.Arc:
                return Mathf.Abs(heightDelta) <= NearGroundTolerance;
            default:
                return false;
        }
    }
}
