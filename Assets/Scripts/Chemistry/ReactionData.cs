using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>Điều kiện phản ứng / What the player must be doing.</summary>
[System.Flags]
public enum ReactionCondition
{
    None        = 0,   // chỉ cần trộn / mixing is enough
    Heat        = 1,   // đun nóng
    Electricity = 2,   // điện phân
    Stir = 4           // Khuấy
    
    // Extend later: Catalyst = 4, Pressure = 8, ...
}

[CreateAssetMenu(fileName = "Phản ứng mới", menuName = "Chemistry/Reaction")]
public class ReactionData : ScriptableObject
{
    [Header("Chất phản ứng / Reactants (must ALL be present)")]
    public List<SubstanceData.Amount> reactants = new List<SubstanceData.Amount>();

    [Header("Sản phẩm / Products")]
    public List<SubstanceData.Amount> products = new List<SubstanceData.Amount>();

    [Header("Điều kiện / Conditions")]
    public ReactionCondition conditions = ReactionCondition.None;

    [TextArea(2, 4)]
    public string description;

    /// <summary>Tự động / Auto-built: "Fe + S → FeS (đun nóng)".</summary>
    public string Equation
    {
        get
        {
            var sb = new StringBuilder();
            AppendSide(sb, reactants);
            sb.Append(" → ");
            AppendSide(sb, products);

            if (conditions != ReactionCondition.None)
            {
                sb.Append(" (");
                var parts = new List<string>(2);
                if ((conditions & ReactionCondition.Heat) != 0)        parts.Add("đun nóng");
                if ((conditions & ReactionCondition.Electricity) != 0) parts.Add("điện phân");
                sb.Append(string.Join(", ", parts));
                sb.Append(")");
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Đủ chất + đủ điều kiện? / All reactants present and conditions met?
    /// Extra substances in the beaker are ignored (they just sit there).
    /// Quantities are not enforced yet — presence is enough.
    /// </summary>
    public bool CanOccurWith(ICollection<SubstanceData> present, ReactionCondition provided)
    {
        if ((conditions & provided) != conditions) return false; // missing a required condition

        foreach (var r in reactants)
            if (r == null || r.substance == null || !present.Contains(r.substance))
                return false;

        return true;
    }

    private static void AppendSide(StringBuilder sb, List<SubstanceData.Amount> side)
    {
        bool first = true;
        foreach (var s in side)
        {
            if (s == null || s.substance == null) continue;
            if (!first) sb.Append(" + ");
            if (s.count > 1) sb.Append(s.count);
            sb.Append(s.substance.Formula);
            first = false;
        }
    }
}