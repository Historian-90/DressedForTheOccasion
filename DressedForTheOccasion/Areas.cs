using System;
using System.Collections.Generic;
using System.Numerics;
using Lumina.Excel.Sheets;

namespace DressedForTheOccasion;

/// <summary>One corner of a drawn area, in world units (X east-west, Z north-south; height ignored).</summary>
[Serializable]
public class AreaPoint
{
    public float X { get; set; }
    public float Z { get; set; }

    public AreaPoint() { }
    public AreaPoint(float x, float z) { X = x; Z = z; }
    public Vector2 ToVector() => new(X, Z);
}

/// <summary>A named shape the player drew on a zone's map. Rules can say "when I'm inside it".</summary>
[Serializable]
public class DrawnArea
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New area";
    public uint Territory { get; set; }
    public uint MapId { get; set; }
    public List<AreaPoint> Points { get; set; } = [];

    // Bounding box cache so most checks end with four comparisons.
    [Newtonsoft.Json.JsonIgnore] private (Vector2 Min, Vector2 Max)? box;
    [Newtonsoft.Json.JsonIgnore] private int boxCount = -1;

    public bool IsUsable => Points.Count >= 3;

    /// <summary>Bumped whenever the shape is edited, so cached answers are thrown away.</summary>
    [Newtonsoft.Json.JsonIgnore] public int Version { get; private set; }

    public void Changed()
    {
        boxCount = -1;
        Version++;
    }

    public bool Contains(Vector2 p)
    {
        if (!IsUsable) return false;
        if (box == null || boxCount != Points.Count)
        {
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            foreach (var pt in Points)
            {
                min = Vector2.Min(min, pt.ToVector());
                max = Vector2.Max(max, pt.ToVector());
            }
            box = (min, max);
            boxCount = Points.Count;
        }
        var (bmin, bmax) = box.Value;
        if (p.X < bmin.X || p.Y < bmin.Y || p.X > bmax.X || p.Y > bmax.Y) return false;

        // Even-odd ray cast; works for any shape that doesn't cross itself (and most that do).
        var inside = false;
        for (int i = 0, j = Points.Count - 1; i < Points.Count; j = i++)
        {
            var a = Points[i];
            var b = Points[j];
            if ((a.Z > p.Y) != (b.Z > p.Y) &&
                p.X < (b.X - a.X) * (p.Y - a.Z) / (b.Z - a.Z) + a.X)
                inside = !inside;
        }
        return inside;
    }
}

/// <summary>
/// Converts between world positions and a map image, using the Map sheet's scale and offset
/// (same maths as the game's own map and Dalamud's MapUtil).
/// </summary>
public readonly struct MapGeometry
{
    public readonly uint MapId;
    public readonly float Scale;      // SizeFactor / 100
    public readonly Vector2 Offset;   // OffsetX, OffsetY
    public readonly string TexturePath;
    public readonly string Name;

    private MapGeometry(uint id, float scale, Vector2 offset, string path, string name)
    {
        MapId = id;
        Scale = scale;
        Offset = offset;
        TexturePath = path;
        Name = name;
    }

    public static MapGeometry? For(uint mapId)
    {
        if (mapId == 0 || !Plugin.DataManager.GetExcelSheet<Map>().TryGetRow(mapId, out var map)) return null;
        var id = map.Id.ExtractText();   // e.g. "s1f1/00"
        if (id.Length == 0) return null;
        var path = $"ui/map/{id}/{id.Replace("/", string.Empty)}_m.tex";
        var place = map.PlaceName.ValueNullable?.Name.ExtractText() ?? string.Empty;
        var sub = map.PlaceNameSub.ValueNullable?.Name.ExtractText() ?? string.Empty;
        var name = sub.Length > 0 ? $"{place} - {sub}" : place;
        return new MapGeometry(mapId, map.SizeFactor / 100f, new Vector2(map.OffsetX, map.OffsetY), path, name);
    }

    /// <summary>World X/Z to 0..1 across the map image.</summary>
    public Vector2 WorldToUv(Vector2 world) => ((world + Offset) * Scale + new Vector2(1024f)) / 2048f;

    public Vector2 UvToWorld(Vector2 uv) => (uv * 2048f - new Vector2(1024f)) / Scale - Offset;

    /// <summary>The coordinates the game shows on its map (X: 31.1 Y: 30.8).</summary>
    /// <remarks>Same formula as Dalamud's MapUtil.ConvertWorldCoordXZToMapCoord.</remarks>
    public Vector2 WorldToMapCoords(Vector2 world) => 0.02f * (world + Offset) + new Vector2(20.48f / Scale) + Vector2.One;
}
