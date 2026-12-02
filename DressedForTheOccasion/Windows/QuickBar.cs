using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Windowing;

namespace DressedForTheOccasion.Windows;

/// <summary>
/// A small always-on bar, like Glamourer's quick design bar: pick a design and wear it now (with the change
/// scene). It's worn whenever no rule fits, in place of "When no rule fits", until the refresh button clears it.
/// </summary>
public sealed class QuickBar : Window
{
    private static readonly Vector4 Active = new(0.55f, 0.9f, 0.55f, 1f);

    private readonly Plugin plugin;
    private Guid selected;
    private string selectedName = string.Empty;
    private string filter = string.Empty;

    private Configuration Config => plugin.Configuration;

    public QuickBar(Plugin plugin) : base("Dressed for the Occasion - quick bar###DressedForTheOccasionBar")
    {
        this.plugin = plugin;
        RespectCloseHotkey = false;
        selected = Config.ManualDesign;
        selectedName = Config.ManualDesignName;
    }

    public override void PreDraw()
    {
        Flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize |
                ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing;
        if (Config.QuickBarLocked) Flags |= ImGuiWindowFlags.NoMove;
    }

    public override void Draw()
    {
        if (ImGuiComponents.IconButton("open", FontAwesomeIcon.Tshirt)) plugin.ToggleMain();
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Open Dressed for the Occasion.\nRight-click the bar to lock or hide it.");

        ImGui.SameLine();
        var overriding = Config.ManualDesign != Guid.Empty && Config.ManualDesign == selected;
        DesignPicker.Combo(plugin, "##quick", selected, selectedName, 220, ref filter, (id, name) =>
        {
            selected = id;
            selectedName = name;
        }, overriding ? Active : null,
        Config.QuickBarOnlyChosen ? d => Config.QuickBarDesigns.Contains(d.Id) : null,
        "No designs picked for the quick bar yet. Choose them on the Quick bar page (shirt button, then the bolt).");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(overriding
                ? "Worn whenever no rule fits, until you press the refresh button."
                : "Pick a design, then press play to change into it.");

        ImGui.SameLine();
        var canApply = selected != Guid.Empty && plugin.Glamourer.Available;
        if (!canApply) ImGui.BeginDisabled();
        if (ImGuiComponents.IconButton("apply", FontAwesomeIcon.Play)) Apply();
        if (!canApply) ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip("Change into this design now.\nIt stays on whenever no rule fits (instead of \"When no rule fits\") until you press refresh. Rules like swimming still take over while they fit.");

        ImGui.SameLine();
        var hasOverride = Config.ManualDesign != Guid.Empty;
        if (!hasOverride) ImGui.BeginDisabled();
        if (ImGuiComponents.IconButton("refresh", FontAwesomeIcon.Undo)) Clear();
        if (!hasOverride) ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(hasOverride
                ? "Stop using the quick bar's design and let \"When no rule fits\" take over again."
                : "Nothing picked on the quick bar right now.");

        if (ImGui.BeginPopupContextWindow("##barMenu"))
        {
            var locked = Config.QuickBarLocked;
            if (ImGui.MenuItem("Lock position", string.Empty, locked))
            {
                Config.QuickBarLocked = !locked;
                Config.Save();
            }
            if (ImGui.MenuItem("Hide the quick bar"))
            {
                Config.ShowQuickBar = false;
                Config.Save();
            }
            ImGui.EndPopup();
        }
    }

    private void Apply()
    {
        Config.ManualDesign = selected;
        Config.ManualDesignName = selectedName;
        Config.Save();
        plugin.Director.Request(Outfit.Wear(selected, selectedName), quiet: false, "quick bar", tryingOut: true);
        plugin.Engine.AcceptCurrent();
    }

    private void Clear()
    {
        Config.ManualDesign = Guid.Empty;
        Config.ManualDesignName = string.Empty;
        Config.Save();
        // The rule engine notices the change and puts on "When no rule fits" (with the scene) by itself.
    }
}
