using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ReactionDatabase", menuName = "Chemistry/Reaction Database")]
public class ReactionDatabase : ScriptableObject
{
    public List<ReactionData> reactions = new List<ReactionData>();

    /// <summary>Loads from Assets/Resources — works in builds, no scene setup needed.</summary>
    public static ReactionDatabase Load() =>
        Resources.Load<ReactionDatabase>("ReactionDatabase");

    /// <summary>Every reaction that can currently happen.</summary>
    public List<ReactionData> GetMatches(ICollection<SubstanceData> present, ReactionCondition provided)
    {
        var matches = new List<ReactionData>();
        foreach (var r in reactions)
            if (r != null && r.CanOccurWith(present, provided))
                matches.Add(r);

        // Most demanding first: when the player IS heating, "đun nóng" reactions
        // win over plain mixing reactions between the same substances.
        matches.Sort((a, b) => BitCount(b.conditions) - BitCount(a.conditions));
        return matches;
    }

    /// <summary>The one reaction that should fire. null = nothing happens.</summary>
    public ReactionData FindBest(ICollection<SubstanceData> present, ReactionCondition provided)
    {
        var list = GetMatches(present, provided);
        return list.Count > 0 ? list[0] : null;
    }

    private static int BitCount(ReactionCondition c)
    {
        int v = (int)c, n = 0;
        while (v != 0) { n += v & 1; v >>= 1; }
        return n;
    }
}