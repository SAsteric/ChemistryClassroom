// Assets/Scripts/Chemistry/Core/ReactionEngine.cs
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reaction engine: finds and applies reactions on a BeakerContents.
/// Plain C# - shared by 2D, 3D, VR or console prototypes.
/// </summary>
public static class ReactionEngine
{
    /// <summary>
    /// Apply every possible reaction, chaining up to maxCascades rounds.
    /// Returns the reactions that fired (empty list = nothing happened).
    /// </summary>
    public static List<ReactionData> ReactAll(ReactionDatabase db, BeakerContents mixture,
                                              ReactionCondition provided, int maxCascades = 10)
    {
        var fired = new List<ReactionData>();
        for (int i = 0; i < maxCascades; i++)
        {
            ReactionData r = FindBest(db, mixture, provided);
            if (r == null || !Apply(r, mixture)) break;
            fired.Add(r);
        }
        return fired;
    }

    /// <summary>Best valid reaction (right substances + right amounts + right conditions).</summary>
    public static ReactionData FindBest(ReactionDatabase db, BeakerContents mixture,
                                        ReactionCondition provided)
    {
        if (db == null || mixture == null) return null;
        foreach (ReactionData r in db.GetMatches(mixture.PresentSubstances(), provided))
            if (HasEnoughAmounts(r, mixture))
                return r;
        return null;
    }

    /// <summary>
    /// Runs the reaction using the limiting-reagent rule:
    /// 3 Fe + 1 S (Fe + S -> FeS) => S runs out first => 1 FeS, 2 Fe left over.
    /// </summary>
    public static bool Apply(ReactionData r, BeakerContents mixture)
    {
        if (r == null || mixture == null || !HasEnoughAmounts(r, mixture)) return false;

        int runs = int.MaxValue;
        foreach (var need in r.reactants)
        {
            if (need == null || need.substance == null) continue;
            runs = Mathf.Min(runs, mixture.AmountOf(need.substance) / Mathf.Max(1, need.count));
        }
        if (runs < 1) return false;

        foreach (var need in r.reactants)
            if (need != null && need.substance != null)
                mixture.Remove(need.substance, Mathf.Max(1, need.count) * runs);

        foreach (var made in r.products)
            if (made != null && made.substance != null)
                mixture.Add(made.substance, Mathf.Max(1, made.count) * runs);

        return true;
    }

    private static bool HasEnoughAmounts(ReactionData r, BeakerContents mixture)
    {
        if (r == null) return false;
        foreach (var need in r.reactants)
        {
            if (need == null || need.substance == null) return false;
            if (mixture.AmountOf(need.substance) < Mathf.Max(1, need.count)) return false;
        }
        return true;
    }
}