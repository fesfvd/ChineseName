using System;
using System.Threading;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Chinese_Name.ui;

internal sealed class MilitaryCommandStatusView : MonoBehaviour
{
    private const string TooltipId = "cn_military_command_status";
    private static Action<Tooltip, string, string> _setDescription;

    private Actor _actor;
    private Transform _grid;
    private StatusEffectButton _prefab;
    private MilitaryCommandStatusIcon _icon;
    private MilitaryCommandStatusIcon _sovereignIcon;
    private int _pending;
    private int _tier;
    private int _sovereignTier;

    internal static void RegisterTooltip()
    {
        _setDescription = AccessTools.MethodDelegate<Action<Tooltip, string, string>>(
            AccessTools.Method(typeof(Tooltip), "setDescription", new[] { typeof(string), typeof(string) }));
        if (AssetManager.tooltips.get(TooltipId) != null) return;
        AssetManager.tooltips.add(new TooltipAsset
        {
            id = TooltipId,
            callback = (tooltip, type, data) =>
            {
                tooltip.setTitle(data.tip_name);
                _setDescription(tooltip, data.tip_description, null);
            }
        });
    }

    internal void Bind(Actor actor, Transform grid, StatusEffectButton prefab)
    {
        Unbind();
        _grid = grid;
        _prefab = prefab;
        Volatile.Write(ref _actor, actor);
        MilitaryCommandService.AppliedTierChanged += OnAppliedTierChanged;
        UpdateIcon();
    }

    internal void Unbind()
    {
        if (Interlocked.Exchange(ref _actor, null) != null)
            MilitaryCommandService.AppliedTierChanged -= OnAppliedTierChanged;
        Interlocked.Exchange(ref _pending, 0);
        _tier = 0;
        _sovereignTier = 0;
        if (_icon != null) _icon.gameObject.SetActive(false);
        if (_sovereignIcon != null) _sovereignIcon.gameObject.SetActive(false);
    }

    private void OnDisable() => Unbind();

    private void OnAppliedTierChanged(Actor actor)
    {
        // 可能来自人物并行属性重建，此处只通知主线程。
        if (ReferenceEquals(actor, Volatile.Read(ref _actor))) Volatile.Write(ref _pending, 1);
    }

    private void LateUpdate()
    {
        if (Volatile.Read(ref _pending) == 0) return;
        Interlocked.Exchange(ref _pending, 0);
        UpdateIcon();
    }

    private void UpdateIcon()
    {
        MilitaryCommandService.GetDisplayedTiers(_actor, out int commandTier, out int sovereignTier);
        UpdateIcon(ref _icon, ref _tier, commandTier, false);
        UpdateIcon(ref _sovereignIcon, ref _sovereignTier, sovereignTier, true);
    }

    private void UpdateIcon(ref MilitaryCommandStatusIcon icon, ref int shownTier, int tier, bool sovereign)
    {
        if (shownTier == tier) return;
        shownTier = tier;
        if (tier == 0)
        {
            if (icon != null) icon.gameObject.SetActive(false);
            return;
        }

        if (icon == null) icon = CreateIcon(sovereign);
        _grid.gameObject.SetActive(true);
        icon.gameObject.SetActive(true);
        // 已打开的悬停或触屏提示也一同换档。
        if (Tooltip.isShowingFor(icon.gameObject)) ShowTooltip(sovereign);
    }

    private MilitaryCommandStatusIcon CreateIcon(bool sovereign)
    {
        StatusEffectButton clone = Instantiate(_prefab, _grid);
        clone.gameObject.SetActive(false);
        clone.name = sovereign ? "Sovereign command status" : "Military command status";
        clone.enabled = false;
        Destroy(clone);
        if (clone.TryGetComponent(out DraggableLayoutElement draggable))
        {
            draggable.enabled = false;
            Destroy(draggable);
        }
        clone.transform.Find("icon").GetComponent<Image>().sprite =
            SpriteTextureLoader.getSprite(sovereign ? TraitIds.ICON_MANDATE : TraitIds.ICON_MILITARY_OFFICER);
        var icon = clone.gameObject.AddComponent<MilitaryCommandStatusIcon>();
        icon.View = this;
        icon.Sovereign = sovereign;
        return icon;
    }

    internal static string SovereignDescription(int tier) =>
        string.Format(UiKit.Localize("cn_sovereign_command_bonus", "cn_sovereign_command_bonus"),
            MilitaryCommandCore.GetSovereignArmor(tier),
            Mathf.RoundToInt(100f * MilitaryCommandCore.GetSovereignMovement(tier)));

    internal void ShowTooltip(bool sovereign)
    {
        if (sovereign)
        {
            if (_sovereignTier == 0) return;
            string name = UiKit.Localize("cn_sovereign_command", "cn_sovereign_command");
            string tier = string.Format(UiKit.Localize("cn_army_command_tier", "cn_army_command_tier"), _sovereignTier);
            Tooltip.show(_sovereignIcon.gameObject, TooltipId,
                new TooltipData { tip_name = name + " · " + tier, tip_description = SovereignDescription(_sovereignTier) });
            return;
        }
        if (_tier == 0) return;
        MilitaryCommandBonus bonus = MilitaryCommandCore.GetBonus(_tier);
        string title = string.Format(LocalizedTextManager.getText("cn_military_command_status_title"), _tier);
        string description = string.Format(LocalizedTextManager.getText("cn_military_command_status_bonus"),
            Mathf.RoundToInt(100f * bonus.Damage), Mathf.RoundToInt(100f * bonus.Health));
        if (bonus.Speed != 0f)
            description += "\n" + string.Format(LocalizedTextManager.getText("cn_military_command_status_speed"),
                Mathf.RoundToInt(100f * bonus.Speed));
        description += "\n" + LocalizedTextManager.getText("cn_military_command_status_persistent");
        Tooltip.show(_icon.gameObject, TooltipId, new TooltipData { tip_name = title, tip_description = description });
    }
}

internal sealed class MilitaryCommandStatusIcon : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerClickHandler
{
    internal MilitaryCommandStatusView View;
    internal bool Sovereign;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (Config.tooltips_active) View.ShowTooltip(Sovereign);
    }

    public void OnPointerClick(PointerEventData eventData) => View.ShowTooltip(Sovereign);
    public void OnPointerExit(PointerEventData eventData) => HideTooltip();
    private void OnDisable() => HideTooltip();

    private void HideTooltip()
    {
        if (Tooltip.isShowingFor(gameObject)) Tooltip.hideTooltipNow();
    }
}
