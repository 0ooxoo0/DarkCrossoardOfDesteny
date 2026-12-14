using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class AbilitySlotUI : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Image icon;
    [SerializeField] private Image cooldownOverlay;
    [SerializeField] private TMP_Text keyLabel;
    [SerializeField] private TMP_Text cooldownLabel;
    [SerializeField] private Image daoBadge;
    [SerializeField] private TMP_Text qiCostLabel;

    private Color iconBaseColor = Color.white;
    private int slotIndex;
    private string blockedReason = string.Empty;
    private string tooltip = string.Empty;
    private TMP_Text runeLabel;
    private TMP_Text nameLabel;
    private AbilityData currentAbility;
    private DaoSystem daoSystem;

    public string BlockedReason => blockedReason;
    public string Tooltip => tooltip;

    /// <summary>Наведение на слот: AbilityBarUI показывает подсказку.</summary>
    public event Action<AbilitySlotUI, bool> HoverChanged;

    public void OnPointerEnter(PointerEventData eventData)
    {
        Debug.Log("[AbilitySlotUI] OnPointerEnter slot=" + slotIndex + " go=" + gameObject.name);
        HoverChanged?.Invoke(this, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        Debug.Log("[AbilitySlotUI] OnPointerExit slot=" + slotIndex + " go=" + gameObject.name);
        HoverChanged?.Invoke(this, false);
    }

    // Используется и setup-скриптом (prefab), и рантайм-fallback в AbilityBarUI.
    public void SetVisualReferences(Image iconImage, Image overlayImage, TMP_Text keyText, TMP_Text cooldownText)
    {
        icon = iconImage;
        cooldownOverlay = overlayImage;
        keyLabel = keyText;
        cooldownLabel = cooldownText;
    }

    public void SetAbility(AbilityData ability, int slotIndex, KeyCode hotkey)
    {
        this.slotIndex = slotIndex;
        currentAbility = ability;
        Debug.Log("[AbilitySlotUI] SetAbility slot=" + slotIndex + " ability=" + (ability != null ? ability.displayName : "null"));

        if (icon != null)
        {
            if (ability != null && ability.icon != null)
            {
                icon.sprite = ability.icon;
                iconBaseColor = Color.white;
            }
            else
            {
                // Плейсхолдер: цветной прямоугольник по типу способности.
                icon.sprite = null;
                if (ability == null)
                    iconBaseColor = new Color(0.15f, 0.15f, 0.15f, 1f);
                else if (ability.type == AbilityType.Melee)
                    iconBaseColor = new Color(0.75f, 0.2f, 0.2f, 1f);
                else
                    iconBaseColor = MagicElementInfo.GetColor(ability.element);
            }

            icon.color = iconBaseColor;
            icon.enabled = ability != null;
        }

        SetRune(ability);
        SetShortName(ability);

        if (keyLabel != null)
        {
            keyLabel.text = GetKeyLabel(hotkey, slotIndex);
            // Подсказка «какая клавиша» должна читаться с первого взгляда.
            keyLabel.fontSize = Mathf.Max(20f, keyLabel.fontSize);
            keyLabel.fontStyle = FontStyles.Bold;
            keyLabel.color = new Color(1f, 0.95f, 0.78f, 1f);
        }

        if (cooldownOverlay != null)
            cooldownOverlay.fillAmount = 0f;

        if (cooldownLabel != null)
            cooldownLabel.text = string.Empty;

        SetCultivationBadges(ability, daoSystem);
        BuildTooltip(ability);
    }

    /// <summary>Процедурная руна: первая буква названия на фоне цвета Дао. Иконок в проекте нет.</summary>
    private void SetRune(AbilityData ability)
    {
        if (runeLabel == null)
        {
            var go = new GameObject("Rune", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));
            go.transform.SetParent(transform, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(4f, 4f);
            rect.offsetMax = new Vector2(-4f, -4f);

            runeLabel = go.GetComponent<TextMeshProUGUI>();
            runeLabel.alignment = TextAlignmentOptions.Center;
            runeLabel.fontSize = 34f;
            runeLabel.raycastTarget = false;
            if (TMP_Settings.defaultFontAsset != null) runeLabel.font = TMP_Settings.defaultFontAsset;
        }

        bool show = ability != null && ability.icon == null && !string.IsNullOrEmpty(ability.displayName);
        runeLabel.gameObject.SetActive(show);
        if (!show) return;

        runeLabel.text = ability.displayName.Substring(0, 1).ToUpperInvariant();
        runeLabel.color = ability.requiredDao.HasValue
            ? DaoTypeInfo.GetColor(ability.requiredDao.Value)
            : (ability.type == AbilityType.Magic
                ? MagicElementInfo.GetColor(ability.element)
                : Color.white);
    }

    /// <summary>Короткое имя под слотом: иконок нет, иначе слоты неразличимы.</summary>
    private void SetShortName(AbilityData ability)
    {
        if (nameLabel == null)
        {
            var go = new GameObject("Name", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));
            go.transform.SetParent(transform, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(0f, 18f);
            rect.anchoredPosition = new Vector2(0f, -2f);

            nameLabel = go.GetComponent<TextMeshProUGUI>();
            nameLabel.alignment = TextAlignmentOptions.Center;
            nameLabel.fontSize = 12f;
            nameLabel.overflowMode = TextOverflowModes.Ellipsis;
            nameLabel.raycastTarget = false;
            if (TMP_Settings.defaultFontAsset != null) nameLabel.font = TMP_Settings.defaultFontAsset;
        }

        nameLabel.text = ability != null ? ability.displayName : string.Empty;
        nameLabel.color = new Color(0.85f, 0.85f, 0.9f, 1f);
    }

    /// <summary>Текст подсказки: имя, Дао, тип, Ци, КД, сила, требования и причина блокировки.</summary>
    private void BuildTooltip(AbilityData ability)
    {
        if (ability == null)
        {
            tooltip = "Пустой слот. Назначьте технику в экране скиллов (Esc → Навыки).";
            return;
        }

        var builder = new System.Text.StringBuilder();
        builder.Append(ability.displayName);

        if (ability.requiredDao.HasValue)
        {
            DaoType type = ability.requiredDao.Value;
            builder.Append("\nШкола: ").Append(DaoTypeInfo.GetDisplayName(type));
            builder.Append("\nАктивный Дао: ").Append(daoSystem != null && daoSystem.ActiveDao.HasValue
                ? DaoTypeInfo.GetDisplayName(daoSystem.ActiveDao.Value)
                : "нет");
        }

        builder.Append("\nТип: ").Append(ability.type == AbilityType.Melee ? "ближний бой" : "магия");
        if (ability.type == AbilityType.Magic)
            builder.Append("\nСтихия: ").Append(MagicElementInfo.GetDisplayName(ability.element));
        builder.Append("\nРеалм: ").Append(Mathf.Max(0, ability.requiredRealmIndex) + 1);
        if (ability.requiredDaoLevel > 0) builder.Append("   ·   Дао ").Append(ability.requiredDaoLevel).Append(" ур.");
        builder.Append("\nЦи: ").Append(Mathf.Max(0, ability.qiCost));

        // КД показываем парой «база → факт», чтобы игрок видел цену силы.
        float effectiveCd = ability.EffectiveCooldown;
        builder.Append("   ·   КД: ").Append(effectiveCd.ToString("0.#")).Append(" с");
        if (Mathf.Abs(effectiveCd - ability.cooldown) > 0.05f)
            builder.Append(" (база ").Append(ability.cooldown.ToString("0.#")).Append(")");

        if (ability.power > 0) builder.Append("   ·   сила: ").Append(ability.power);

        string perTick = DescribePerTick(ability);
        if (!string.IsNullOrEmpty(perTick)) builder.Append(" (").Append(perTick).Append(" за тик)");

        string mechanic = DescribeMechanic(ability);
        if (!string.IsNullOrEmpty(mechanic))
            builder.Append("\nМеханика: ").Append(mechanic);

        if (!string.IsNullOrEmpty(blockedReason))
            builder.Append("\nНе сработает: ").Append(blockedReason);

        tooltip = builder.ToString();
    }

    /// <summary>Beam/Aura тикают: сила за каст делится на число тиков — показываем это в тултипе.</summary>
    private static string DescribePerTick(AbilityData ability)
    {
        float interval;
        if (ability.delivery == AbilityDelivery.Beam) interval = MagicBeam.TickInterval;
        else if (ability.delivery == AbilityDelivery.Aura) interval = MagicAura.TickInterval;
        else if (ability.delivery == AbilityDelivery.Zone)
        {
            if (ability.zoneMode == MagicZoneMode.ApplyDot)
            {
                float dotTicks = Mathf.Max(1f, ability.dotDuration / Mathf.Max(0.1f, ability.dotTickInterval));
                return (ability.power / dotTicks).ToString("0.#");
            }

            float zoneTicks = Mathf.Max(1f, ability.lifetime / Mathf.Max(0.1f, ability.zoneTickInterval));
            return (ability.power / zoneTicks).ToString("0.#");
        }
        else return null;

        float ticks = Mathf.Max(1f, ability.lifetime / interval);
        return (ability.power / ticks).ToString("0.#");
    }

    /// <summary>Коротко о механиках доставки: Impact/Aura/Beam/Self влияют на экономику боя.</summary>
    private static string DescribeMechanic(AbilityData ability)
    {
        switch (ability.delivery)
        {
            case AbilityDelivery.Projectile:
                return "прямой снаряд: урон при столкновении, взрыв в радиусе " +
                       ability.magicRadius.ToString("0.#") + " м";

            case AbilityDelivery.Arc:
                return "навесной снаряд: дуга под гравитацией, взрыв в радиусе " +
                       ability.magicRadius.ToString("0.#") + " м";

            case AbilityDelivery.Zone when ability.zoneMode == MagicZoneMode.ApplyDot:
                return "яд: " + ability.power + " урона за " + ability.dotDuration.ToString("0.#") +
                       " с в радиусе " + ability.magicRadius.ToString("0.#") + " м";

            case AbilityDelivery.Zone:
                return "постоянная зона: " + ability.power + " урона за " +
                       ability.lifetime.ToString("0.#") + " с, тик каждые " +
                       ability.zoneTickInterval.ToString("0.#") + " с";

            case AbilityDelivery.Impact when ability.qiOnImpact > 0:
                int perVictim = Mathf.Min(ability.qiOnImpact, Mathf.CeilToInt(0.2f * ability.qiCost));
                int perCast = Mathf.Min(perVictim * 3, Mathf.CeilToInt(0.5f * ability.qiCost));
                return "попадание возвращает " + perVictim + " Ци (до " + perCast + " за каст)";

            case AbilityDelivery.Aura when ability.qiRegenPerSecond > 0f:
                return "рядом с врагом восстанавливает " + ability.qiRegenPerSecond.ToString("0.#") + "% Ци/с";

            case AbilityDelivery.Beam when ability.beamDamagePerQi > 0f:
                return "+" + Mathf.RoundToInt(Mathf.Min(ability.beamDamagePerQi, 0.6f) * 100f)
                       + "% урона при полной шкале Ци";

            case AbilityDelivery.Self when ability.power > 0:
                return "щит " + ability.power + " ед.: поглощает урон до " + ability.lifetime.ToString("0.#") + " с";

            default:
                return null;
        }
    }

    public void SetCooldown(float remaining, float total)
    {
        float fraction = total > 0.0001f ? Mathf.Clamp01(remaining / total) : 0f;

        if (cooldownOverlay != null)
            cooldownOverlay.fillAmount = fraction;

        if (cooldownLabel != null)
            cooldownLabel.text = remaining > 0.05f ? remaining.ToString("0.0") : string.Empty;
    }

    public void SetAvailable(bool available)
    {
        SetAvailable(available, string.Empty);
    }

    public void SetAvailable(bool available, string reason)
    {
        blockedReason = available ? string.Empty : (reason ?? string.Empty);
        BuildTooltip(currentAbility);

        if (icon != null)
        {
            Color color = iconBaseColor;
            color.a = available ? iconBaseColor.a : 0.35f;
            icon.color = color;
        }

        if (keyLabel != null)
        {
            Color color = keyLabel.color;
            color.a = available ? 1f : 0.4f;
            keyLabel.color = color;
        }
    }

    public void SetQiCostState(bool affordable)
    {
        if (qiCostLabel == null) return;
        qiCostLabel.color = affordable
            ? new Color(0.85f, 0.92f, 1f, 1f)
            : new Color(1f, 0.35f, 0.3f, 1f);
    }

    public void SetCultivationBadges(AbilityData ability, DaoSystem daoSystem)
    {
        this.daoSystem = daoSystem;
        EnsureBadges();

        if (daoBadge != null)
        {
            bool showDao = ability != null && ability.requiredDao.HasValue;
            daoBadge.gameObject.SetActive(showDao);
            if (showDao)
            {
                DaoType type = ability.requiredDao.Value;
                DaoPath path = daoSystem != null ? daoSystem.GetDaoPath(type) : null;
                daoBadge.sprite = path != null ? path.Icon : null;
                daoBadge.color = path != null ? path.Color : DaoTypeInfo.GetColor(type);
            }
        }

        if (qiCostLabel != null)
        {
            int cost = ability != null ? Mathf.Max(0, ability.qiCost) : 0;
            bool showCost = cost > 0;
            qiCostLabel.gameObject.SetActive(showCost);
            qiCostLabel.text = showCost ? cost.ToString() : string.Empty;
        }
    }

    private void EnsureBadges()
    {
        if (daoBadge == null)
        {
            var go = new GameObject("DaoBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(transform, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(18f, 18f);
            rect.anchoredPosition = new Vector2(-4f, -4f);

            daoBadge = go.GetComponent<Image>();
            daoBadge.raycastTarget = false;
            daoBadge.preserveAspect = true;
        }

        if (qiCostLabel == null)
        {
            var go = new GameObject("QiCost", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(TextMeshProUGUI));
            go.transform.SetParent(transform, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.sizeDelta = new Vector2(52f, 20f);
            rect.anchoredPosition = new Vector2(-4f, 4f);

            qiCostLabel = go.GetComponent<TextMeshProUGUI>();
            qiCostLabel.text = string.Empty;
            qiCostLabel.fontSize = 13f;
            qiCostLabel.alignment = TextAlignmentOptions.BottomRight;
            qiCostLabel.color = new Color(0.85f, 0.92f, 1f, 1f);
            qiCostLabel.raycastTarget = false;

            if (TMP_Settings.defaultFontAsset != null)
                qiCostLabel.font = TMP_Settings.defaultFontAsset;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Debug.Log("[AbilitySlotUI] OnPointerClick slot=" + slotIndex + " button=" + eventData.button);
        if (eventData.button != PointerEventData.InputButton.Left) return;

        AbilitySystem system = FindFirstObjectByType<AbilitySystem>();
        if (system == null) return;

        // В режиме прицеливания клик по слоту выбирает заклинание, а не кастует его.
        MagicAimController aim = FindFirstObjectByType<MagicAimController>();
        if (aim != null && aim.IsAiming)
        {
            aim.SelectSlot(slotIndex);
            return;
        }

        system.ActivateAbility(slotIndex);
    }

    private static string GetKeyLabel(KeyCode hotkey, int slotIndex)
    {
        int alphaIndex = (int)hotkey - (int)KeyCode.Alpha1;
        if (alphaIndex >= 0 && alphaIndex <= 4)
            return (alphaIndex + 1).ToString();

        return (slotIndex + 1).ToString();
    }
}
