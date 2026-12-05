using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace DressedForTheOccasion.Windows;

/// <summary>
/// Draw an area on a zone's map: click to add corners, drag to move them, right-click to remove,
/// mouse wheel to zoom, right/middle-drag to pan. Your character shows as a live dot.
/// </summary>
public sealed class AreaEditor : Window
{
    private static readonly Vector4 Muted = new(0.65f, 0.65f, 0.65f, 1f);
    private static readonly Vector4 Warn = new(1f, 0.75f, 0.35f, 1f);
    private const float PointRadius = 6f;

    private readonly Plugin plugin;
    private DrawnArea? area;
    private MapGeometry? geo;
    private float zoom = 1f;
    private Vector2 center = new(0.5f, 0.5f);   // map position (0..1) at the middle of the view
    private int dragging = -1;
    private bool dragMoved;
    private bool fitted;

    private Configuration Config => plugin.Configuration;

    public AreaEditor(Plugin plugin) : base("Draw an area###DressedForTheOccasionAreaEditor")
    {
        this.plugin = plugin;
        Size = new Vector2(640, 720);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(420, 460) };
    }

    public void Edit(DrawnArea target)
    {
        area = target;
        geo = MapGeometry.For(target.MapId);
        zoom = 1f;
        center = new Vector2(0.5f, 0.5f);
        fitted = false;
        dragging = -1;
        IsOpen = true;
    }

    public override void OnClose()
    {
        if (area != null)
        {
            area.Changed();
            Config.Save();
        }
        area = null;
    }

    public override void Draw()
    {
        if (area == null || geo is not { } g)
        {
            ImGui.TextWrapped("Pick an area to edit on the Drawn areas page.");
            return;
        }

        var name = area.Name;
        ImGui.SetNextItemWidth(260);
        if (ImGui.InputText("Name##areaName", ref name, 64)) area.Name = name;
        if (ImGui.IsItemDeactivatedAfterEdit()) Config.Save();
        ImGui.SameLine();
        ImGui.TextColored(Muted, g.Name);

        if (ImGui.Button("Undo last corner") && area.Points.Count > 0)
        {
            area.Points.RemoveAt(area.Points.Count - 1);
            Edited();
        }
        ImGui.SameLine();
        if (ImGui.Button("Clear") && ImGui.GetIO().KeyCtrl)
        {
            area.Points.Clear();
            Edited();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Hold Ctrl and click to remove every corner.");
        ImGui.SameLine();
        if (ImGui.Button("Fit")) FitView(g);
        ImGui.SameLine();
        if (ImGui.Button("Done")) IsOpen = false;
        ImGui.SameLine();
        if (area.IsUsable) ImGui.TextColored(Muted, $"{area.Points.Count} corners");
        else ImGui.TextColored(Warn, $"{area.Points.Count} corners (needs at least 3)");

        ImGui.TextColored(Muted, "Click: add a corner.  Drag a corner: move it.  Right-click a corner: remove it.  Wheel: zoom.  Right-drag: move the map.");

        DrawCanvas(g);
    }

    private void DrawCanvas(MapGeometry g)
    {
        var avail = ImGui.GetContentRegionAvail();
        avail.Y -= ImGui.GetTextLineHeightWithSpacing();
        if (avail.X < 50 || avail.Y < 50) return;

        var origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##canvas", avail,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        var hovered = ImGui.IsItemHovered();
        var draw = ImGui.GetWindowDrawList();
        draw.PushClipRect(origin, origin + avail, true);
        draw.AddRectFilled(origin, origin + avail, ImGui.GetColorU32(new Vector4(0.08f, 0.08f, 0.1f, 1f)));

        if (!fitted)
        {
            FitView(g);
            fitted = true;
        }

        var imgSize = MathF.Min(avail.X, avail.Y) * zoom;
        var viewMid = origin + avail / 2f;
        Vector2 ToScreen(Vector2 uv) => viewMid + (uv - center) * imgSize;
        Vector2 ToUv(Vector2 screen) => center + (screen - viewMid) / imgSize;

        var tex = Plugin.TextureProvider.GetFromGame(g.TexturePath).GetWrapOrEmpty();
        draw.AddImage(tex.Handle, ToScreen(Vector2.Zero), ToScreen(Vector2.One));

        var io = ImGui.GetIO();
        var mouse = io.MousePos;

        // Zoom around the mouse.
        if (hovered && io.MouseWheel != 0)
        {
            var before = ToUv(mouse);
            zoom = Math.Clamp(zoom * (io.MouseWheel > 0 ? 1.2f : 1f / 1.2f), 0.5f, 12f);
            imgSize = MathF.Min(avail.X, avail.Y) * zoom;
            center += before - (center + (mouse - viewMid) / imgSize);
        }

        // Pan with right or middle drag (when not removing a corner).
        if (hovered && (ImGui.IsMouseDragging(ImGuiMouseButton.Right) || ImGui.IsMouseDragging(ImGuiMouseButton.Middle)))
            center -= io.MouseDelta / imgSize;

        // Which corner is under the mouse?
        var hoverPoint = -1;
        for (var i = 0; i < area!.Points.Count; i++)
        {
            var sp = ToScreen(g.WorldToUv(area.Points[i].ToVector()));
            if (Vector2.DistanceSquared(sp, mouse) <= PointRadius * PointRadius * 2.5f) hoverPoint = i;
        }

        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            dragging = hoverPoint;
            dragMoved = false;
        }
        if (dragging >= 0 && ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (io.MouseDelta != Vector2.Zero)
            {
                var w = g.UvToWorld(ToUv(mouse));
                area.Points[dragging] = new AreaPoint(w.X, w.Y);
                dragMoved = true;
            }
        }
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            if (dragging >= 0 && dragMoved) Edited();
            else if (dragging < 0 && hovered)
            {
                var w = g.UvToWorld(ToUv(mouse));
                area.Points.Add(new AreaPoint(w.X, w.Y));
                Edited();
            }
            dragging = -1;
        }
        if (hovered && hoverPoint >= 0 && ImGui.IsMouseReleased(ImGuiMouseButton.Right) &&
            ImGui.GetMouseDragDelta(ImGuiMouseButton.Right).LengthSquared() < 9f)
        {
            area.Points.RemoveAt(hoverPoint);
            Edited();
            hoverPoint = -1;
        }

        // The shape.
        var lineColor = ImGui.GetColorU32(new Vector4(1f, 0.35f, 0.3f, 1f));
        var fillColor = ImGui.GetColorU32(new Vector4(1f, 0.35f, 0.3f, 0.18f));
        var pts = new Vector2[area.Points.Count];
        for (var i = 0; i < pts.Length; i++) pts[i] = ToScreen(g.WorldToUv(area.Points[i].ToVector()));
        if (pts.Length >= 3)
            foreach (var (a, b, c) in Triangulate(pts))
                draw.AddTriangleFilled(a, b, c, fillColor);
        for (var i = 0; i < pts.Length; i++)
        {
            if (i > 0 || pts.Length >= 3)
                draw.AddLine(pts[i], pts[(i + pts.Length - 1) % pts.Length], lineColor, 2.5f);
        }
        for (var i = 0; i < pts.Length; i++)
        {
            draw.AddCircleFilled(pts[i], PointRadius, i == hoverPoint || i == dragging ? 0xFFFFFFFF : lineColor);
            draw.AddCircle(pts[i], PointRadius, 0xFF000000, 0, 1.5f);
        }

        // You.
        var snap = plugin.Engine.Last;
        if (snap != null && snap.Territory == area.Territory)
        {
            var me = ToScreen(g.WorldToUv(snap.Position));
            draw.AddCircleFilled(me, 7f, ImGui.GetColorU32(new Vector4(0.3f, 0.9f, 0.4f, 1f)));
            draw.AddCircle(me, 7f, 0xFF000000, 0, 2f);
            draw.AddText(me + new Vector2(9, -8), 0xFFFFFFFF, area.Contains(snap.Position) ? "You (inside)" : "You");
        }
        draw.PopClipRect();

        // Map coordinates under the mouse, like the game's map.
        if (hovered)
        {
            var c = g.WorldToMapCoords(g.UvToWorld(ToUv(mouse)));
            ImGui.TextColored(Muted, $"X: {c.X:0.0}  Y: {c.Y:0.0}");
        }
        else ImGui.TextColored(Muted, area.Territory == snap?.Territory ? " " : "You're not in this zone, so your dot isn't shown.");
    }

    /// <summary>Zoom to the drawn shape, or the whole map if there isn't one yet.</summary>
    private void FitView(MapGeometry g)
    {
        if (area == null || area.Points.Count < 2)
        {
            var snap = plugin.Engine.Last;
            if (snap != null && area != null && snap.Territory == area.Territory && area.Points.Count == 0)
            {
                center = g.WorldToUv(snap.Position);
                zoom = 3f;
            }
            else
            {
                center = new Vector2(0.5f);
                zoom = 1f;
            }
            return;
        }
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var p in area.Points)
        {
            var uv = g.WorldToUv(p.ToVector());
            min = Vector2.Min(min, uv);
            max = Vector2.Max(max, uv);
        }
        center = (min + max) / 2f;
        var span = MathF.Max(max.X - min.X, max.Y - min.Y);
        zoom = Math.Clamp(0.7f / MathF.Max(span, 0.01f), 1f, 12f);
    }

    /// <summary>Ear clipping, so concave shapes (a curving shoreline) still fill correctly.</summary>
    private static System.Collections.Generic.List<(Vector2, Vector2, Vector2)> Triangulate(Vector2[] pts)
    {
        var result = new System.Collections.Generic.List<(Vector2, Vector2, Vector2)>();
        var idx = new System.Collections.Generic.List<int>();
        for (var i = 0; i < pts.Length; i++) idx.Add(i);

        // Work out the winding so "convex corner" means the same thing either way round.
        var area2 = 0f;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            area2 += (pts[j].X - pts[i].X) * (pts[j].Y + pts[i].Y);
        var sign = area2 > 0 ? 1f : -1f;

        static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            var d1 = Cross(a, b, p);
            var d2 = Cross(b, c, p);
            var d3 = Cross(c, a, p);
            var neg = d1 < 0 || d2 < 0 || d3 < 0;
            var pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        var guard = 0;
        while (idx.Count > 3 && guard++ < 1000)
        {
            var clipped = false;
            for (var k = 0; k < idx.Count; k++)
            {
                var a = pts[idx[(k + idx.Count - 1) % idx.Count]];
                var b = pts[idx[k]];
                var c = pts[idx[(k + 1) % idx.Count]];
                if (Cross(a, b, c) * sign <= 0) continue;   // reflex corner, not an ear
                var blocked = false;
                foreach (var o in idx)
                {
                    var p = pts[o];
                    if (p == a || p == b || p == c) continue;
                    if (Inside(p, a, b, c)) { blocked = true; break; }
                }
                if (blocked) continue;
                result.Add((a, b, c));
                idx.RemoveAt(k);
                clipped = true;
                break;
            }
            if (!clipped) return result;   // self-crossing shape: show what we have, outline still drawn
        }
        if (idx.Count == 3) result.Add((pts[idx[0]], pts[idx[1]], pts[idx[2]]));
        return result;
    }

    private void Edited()
    {
        area?.Changed();
        Config.Save();
    }
}
