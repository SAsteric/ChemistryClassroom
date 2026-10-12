using UnityEngine;

/// <summary>
/// Dữ liệu của một nguyên tố hóa học / Data for one chemical element.
/// The Vietnamese name is the primary name (assets are named with it).
/// </summary>
[CreateAssetMenu(fileName = "Nguyên tố mới", menuName = "Chemistry/Element")]
public class ElementData : ScriptableObject
{
    [Header("Danh tính / Identity")]
    [Tooltip("Số hiệu nguyên tử / Atomic number (1–118)")]
    public int atomicNumber;

    [Tooltip("Ký hiệu hóa học / Chemical symbol (Fe, O, Na...)")]
    public string symbol;

    [Tooltip("Tên tiếng Anh / English name (Iron)")]
    public string englishName;

    [Tooltip("Tên tiếng Việt / Vietnamese name (Sắt) — tên chính để tìm asset")]
    public string vietnameseName;

    [Header("Hóa học / Chemistry")]
    [Tooltip("Công thức phân tử dạng đơn chất / Molecular form (H2, O2, P4, S8...). Bỏ trống nếu nguyên tử đơn lẻ / Empty if monatomic")]
    public string molecularFormula;

    [Tooltip("Cách điều chế đơn giản (nếu có) / Simplified way to obtain the element, if any")]
    [TextArea(2, 4)]
    public string formationReaction;

    [Header("Ngoại quan / Appearance")]
    [Tooltip("Không màu? / Colorless? (H2, N2, O2, khí hiếm...)")]
    public bool isColorless;

    [Tooltip("Màu đại diện / Representative color")]
    public Color color = Color.white;

    // ----- Runtime helpers -----

    /// <summary>Ưu tiên tiếng Việt / Vietnamese name, falls back to English.</summary>
    public string DisplayName => string.IsNullOrEmpty(vietnameseName) ? englishName : vietnameseName;

    /// <summary>"O2" for oxygen, "Fe" for iron (no molecular form).</summary>
    public string FormulaOrSymbol => string.IsNullOrEmpty(molecularFormula) ? symbol : molecularFormula;

    /// <summary>Always white when the element is colorless.</summary>
    public Color DisplayColor => isColorless ? Color.white : color;
}