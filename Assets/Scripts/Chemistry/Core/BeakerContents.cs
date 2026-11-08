// Assets/Scripts/Chemistry/Core/BeakerContents.cs
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Mixture state of one beaker (plain C# - works in 2D, 3D, VR, any game type).
/// </summary>
public class BeakerContents
{
    private readonly Dictionary<SubstanceData, int> units = new Dictionary<SubstanceData, int>();

    /// <summary>Total units currently inside.</summary>
    public int TotalUnits { get; private set; }

    public void Add(SubstanceData substance, int amount)
    {
        if (substance == null || amount <= 0) return;
        int have = AmountOf(substance);
        units[substance] = have + amount;
        TotalUnits += amount;
    }

    /// <summary>Remove substance; drops it from the list when it hits zero.</summary>
    public bool Remove(SubstanceData substance, int amount)
    {
        if (substance == null || amount <= 0) return false;
        int have = AmountOf(substance);
        if (have < amount) return false;
        if (have == amount) units.Remove(substance);
        else units[substance] = have - amount;
        TotalUnits -= amount;
        return true;
    }

    public int AmountOf(SubstanceData substance)
    {
        return substance != null && units.TryGetValue(substance, out int n) ? n : 0;
    }

    public bool Contains(SubstanceData substance) => AmountOf(substance) > 0;

    /// <summary>The set of substances currently inside - used for reaction lookup.</summary>
    public HashSet<SubstanceData> PresentSubstances() => new HashSet<SubstanceData>(units.Keys);

    /// <summary>Describes the contents: "2x H + 1x O".</summary>
    public string Describe()
    {
        if (units.Count == 0) return "(empty)";
        var parts = new List<string>();
        foreach (var kv in units)
            parts.Add(kv.Value + "x " + kv.Key.Formula);
        return string.Join(" + ", parts);
    }

    /// <summary>
    /// Mixed color: weighted average; colorless substances are skipped
    /// (they dilute but don't wash out the color of the rest).
    /// </summary>
    public Color MixedColor()
    {
        float r = 0f, g = 0f, b = 0f, w = 0f;
        foreach (var kv in units)
        {
            if (kv.Key.isColorless) continue;
            Color c = kv.Key.DisplayColor;
            r += c.r * kv.Value; g += c.g * kv.Value; b += c.b * kv.Value;
            w += kv.Value;
        }
        if (w <= 0f) return Color.white; // all colorless or empty
        return new Color(r / w, g / w, b / w, 1f);
    }
}