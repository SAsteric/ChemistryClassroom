using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "Hợp chất mới", menuName = "Chemistry/Compound")]
public class CompoundData : SubstanceData
{
    [Tooltip("Công thức hóa học / Chemical formula (H2O, NaCl, CaCO3...)")]
    public string formula;


    [TextArea(2, 4)]
    public string description;

    [Tooltip("(Tùy chọn) Nguyên tố cấu thành / Elements it's made of — handy for UI later")]
    public List<Amount> composedOf = new List<Amount>();

    public override string Formula => formula;
}