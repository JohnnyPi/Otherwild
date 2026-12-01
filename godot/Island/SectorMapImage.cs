#nullable enable
using System;
using System.Collections.Generic;
using Otherwild.Sim.World.Generation;
using Godot;

namespace Otherwild.Game.Island;

/// <summary>
/// The explorer's "Sectors and powers" layer (P4f): every facility area in the colour of the power that owns its
/// facility (<see cref="IslandWorks.Powers"/>), Central Administration's in grey, with darker lines where two
/// areas meet. A debug picture only; the survivor's map never shows ownership.
/// </summary>
public static class SectorMapImage
{
    /// <summary>One owner on the layer: its code, the place it holds and its colour. ADM first, then the sectors in P11's order.</summary>
    public sealed record PowerKey(string Code, string Place, Color Color);

    public static readonly IReadOnlyList<PowerKey> Keys = new PowerKey[]
    {
        new("ADM", "the Court, the docks and the rest of the infrastructure", new Color(0.55f, 0.56f, 0.52f)),
        new("MEN", "the Menagerie and the raptor pen", new Color(0.88f, 0.66f, 0.26f)),
        new("VIT", "the Vitality Institute", new Color(0.88f, 0.50f, 0.52f)),
        new("ORC", "the Glass Orchard", new Color(0.50f, 0.80f, 0.45f)),
        new("WTH", "the Ninth Weather", new Color(0.55f, 0.40f, 0.95f)),
        new("CHO", "Choir Below", new Color(0.72f, 0.66f, 0.88f)),
        new("DRW", "the Drowned Observatory", new Color(0.30f, 0.74f, 0.74f)),
    };

    private static readonly Color Sea = new(0.043f, 0.078f, 0.110f);
    private static readonly Color Unowned = new(0.165f, 0.200f, 0.173f);

    /// <summary>The colour of a sector code; null or anything else is Central Administration's.</summary>
    public static Color ColorOf(string? code)
    {
        foreach (PowerKey key in Keys)
        {
            if (key.Code == code)
                return key.Color;
        }
        return Keys[0].Color;
    }

    /// <summary>The layer as RGBA8 pixels, one per grid cell, like <see cref="IslandMapImage.Render"/>.</summary>
    public static byte[] Render(IslandWorld world)
    {
        IslandShape s = world.Shape;
        FacilityAreas areas = world.Areas();
        List<Site> sites = world.Works.Sites;
        int nx = s.Nx, ny = s.Ny, n = s.N;
        var owner = new Color[sites.Count];
        for (int a = 0; a < sites.Count; a++)
            owner[a] = ColorOf(sites[a].Sector);
        var px = new byte[n * 4];
        for (int i = 0; i < n; i++)
        {
            Color col;
            if (s.Land[i] == 0)
                col = Sea;
            else
            {
                int a = areas.AreaOf(i);
                if (a < 0 || a >= owner.Length)
                    col = Unowned;
                else
                {
                    col = owner[a];
                    int x = i % nx, y = i / nx;
                    bool edge = false;
                    if (x + 1 < nx && Other(areas, a, i + 1)) edge = true;
                    else if (x > 0 && Other(areas, a, i - 1)) edge = true;
                    else if (y + 1 < ny && Other(areas, a, i + nx)) edge = true;
                    else if (y > 0 && Other(areas, a, i - nx)) edge = true;
                    col = edge ? col.Darkened(0.55f) : col.Darkened(0.15f);
                }
            }
            px[4 * i] = (byte)Math.Clamp((int)(col.R * 255f), 0, 255);
            px[4 * i + 1] = (byte)Math.Clamp((int)(col.G * 255f), 0, 255);
            px[4 * i + 2] = (byte)Math.Clamp((int)(col.B * 255f), 0, 255);
            px[4 * i + 3] = 255;
        }
        return px;
    }

    /// <summary>Whether cell <paramref name="j"/> lies in another facility's area (not sea, not unowned land).</summary>
    private static bool Other(FacilityAreas areas, int a, int j)
    {
        int b = areas.AreaOf(j);
        return b >= 0 && b != a;
    }
}
