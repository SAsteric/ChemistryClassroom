using UnityEngine;

[CreateAssetMenu(fileName = "Nguyên tố mới", menuName = "Chemistry/Element")]
public class ElementData : SubstanceData
{
    [Tooltip("Số hiệu nguyên tử / Atomic number (1–118)")]
    public int atomicNumber;

    [Tooltip("Ký hiệu hóa học / Chemical symbol (Fe, O, Na...)")]
    public string symbol;

    [Tooltip("Đơn chất tồn tại dạng phân tử / Molecular form (H2, O2, P4, S8...). Bỏ trống nếu nguyên tử đơn lẻ")]
    public string molecularFormula;

    [Tooltip("Cách điều chế đơn giản (nếu có)")]
    [TextArea(2, 4)]
    public string formationReaction;

    /// <summary>"O2" for oxygen, "Fe" for iron.</summary>
    public override string Formula =>
        string.IsNullOrEmpty(molecularFormula) ? symbol : molecularFormula;
}