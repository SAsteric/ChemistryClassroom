using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lớp cơ sở cho mọi chất / Base class for every substance.
/// Exists so one reaction list can hold both ElementData and CompoundData.
/// </summary>
public abstract class SubstanceData : ScriptableObject
{
    [Header("Danh tính / Identity")]
    public string englishName;

    [Tooltip("Tên chính / Primary name (tiếng Việt)")]
    public string vietnameseName;

    [Header("Ngoại quan / Appearance")]
    [Tooltip("Không màu? (khí, dung dịch trong...)")]
    public bool isColorless;

    public bool isSolid;

    public bool isGas;

    public float molarMass;

    public Color color = Color.white;

    /// <summary>Số lượng chất trong phản ứng / Amount used in reactions.</summary>
    [System.Serializable]
    public class Amount
    {
        public SubstanceData substance;
        [Min(1)] public int count = 1;
    }

    public string DisplayName => string.IsNullOrEmpty(vietnameseName) ? englishName : vietnameseName;
    public Color DisplayColor => isColorless ? Color.white : color;

    /// <summary>"O2", "H2O", "Fe" — what gets written inside equations.</summary>
    public abstract string Formula { get; }
}