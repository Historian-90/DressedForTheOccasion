using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace DressedForTheOccasion.Windows;

/// <summary>The searchable Glamourer design dropdown used by the main window and the quick bar.</summary>
public static class DesignPicker
{
    private static readonly Vector4 Muted = new(0.65f, 0.65f, 0.65f, 1f);

    /// <param name="highlight">Colour for the closed dropdown's text (null = normal).</param>
    public static void Combo(Plugin plugin, string id, Guid current, string savedName, float width,
                             ref string filter, Action<Guid, string> pick, Vector4? highlight = null)
    {
        var found = plugin.Glamourer.Find(current);
        var preview = current == Guid.Empty ? "(choose a design)"
            : found != null ? found.Name
            : savedName.Length > 0 ? $"{savedName} (missing)" : "(missing design)";
        ImGui.SetNextItemWidth(width);
        if (highlight is { } c) ImGui.PushStyleColor(ImGuiCol.Text, c);
        var open = ImGui.BeginCombo(id, preview, ImGuiComboFlags.HeightLarge);
        if (highlight != null) ImGui.PopStyleColor();
        if (!open) return;

        if (ImGui.IsWindowAppearing())
        {
            filter = string.Empty;
            plugin.Glamourer.Designs(force: true);
            ImGui.SetKeyboardFocusHere();
        }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##designFilter", "Search designs...", ref filter, 64);
        var designs = plugin.Glamourer.Designs();
        if (designs.Count == 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Muted);
            ImGui.TextWrapped(plugin.Glamourer.Available ? "No designs in Glamourer yet." : "Glamourer isn't running.");
            ImGui.PopStyleColor();
        }
        foreach (var d in designs)
        {
            if (filter.Length > 0 && !d.Path.Contains(filter, StringComparison.CurrentCultureIgnoreCase)) continue;
            if (ImGui.Selectable($"{d.Path}##{d.Id}", d.Id == current)) pick(d.Id, d.Name);
        }
        ImGui.EndCombo();
    }
}
