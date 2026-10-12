using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Generates CompoundData + ReactionData assets and the ReactionDatabase.
/// Menu: Tools > Chemistry > Generate Compounds, Reactions & Database
/// Requires the 118 element assets to exist first (Tools > Periodic Table).
/// NOTE: keys are case-sensitive — "Co" (cobalt) ≠ "CO" (carbon monoxide).
/// </summary>
public static class ChemistryGenerator
{
    private const string ElementsFolder   = "Assets/Elements";
    private const string CompoundsFolder  = "Assets/Compounds";
    private const string ReactionsFolder  = "Assets/Reactions";
    private const string DatabasePath     = "Assets/Resources/ReactionDatabase.asset";

    // ----- seeds -----

    private class CompoundSeed
    {
        public string formula, en, vi, colorHex, desc;
        public CompoundSeed(string formula, string en, string vi, string colorHex, string desc)
        { this.formula = formula; this.en = en; this.vi = vi; this.colorHex = colorHex; this.desc = desc; }
    }

    // colorHex "" = colorless
    private static readonly CompoundSeed[] Compounds =
    {
        new CompoundSeed("H2O",     "Water",              "Nước",                    "",         "Chất lỏng không màu, không mùi"),
        new CompoundSeed("CO2",     "Carbon dioxide",     "Cacbon đioxit",           "",         "Khí không màu, nặng hơn không khí; làm đục nước vôi trong"),
        new CompoundSeed("CO",      "Carbon monoxide",    "Cacbon monoxit",          "",         "Khí không màu, RẤT ĐỘC"),
        new CompoundSeed("SO2",     "Sulfur dioxide",     "Lưu huỳnh đioxit",        "",         "Khí không màu, mùi hắc"),
        new CompoundSeed("CH4",     "Methane",            "Metan",                   "",         "Khí không màu, thành phần chính của khí tự nhiên"),
        new CompoundSeed("NH3",     "Ammonia",            "Amoniac",                 "",         "Khí không màu, mùi khai nồng"),
        new CompoundSeed("HCl",     "Hydrogen chloride",  "Axit clohydric",          "",         "Axit mạnh, không màu"),
        new CompoundSeed("NaCl",    "Sodium chloride",    "Natri clorua",            "#F8F8F8",  "Muối ăn"),
        new CompoundSeed("MgO",     "Magnesium oxide",    "Magie oxit",              "#F2F2F2",  "Bột trắng, sản phẩm đốt magie"),
        new CompoundSeed("Al2O3",   "Aluminium oxide",    "Nhôm oxit",               "#E9E9E9",  "Bột trắng"),
        new CompoundSeed("Fe2O3",   "Iron(III) oxide",    "Sắt (III) oxit",          "#8B3A1E",  "Gỉ sắt, màu nâu đỏ"),
        new CompoundSeed("FeS",     "Iron(II) sulfide",   "Sắt (II) sunfua",         "#3D3A33",  "Chất rắn màu đen"),
        new CompoundSeed("CuO",     "Copper(II) oxide",   "Đồng (II) oxit",          "#212121",  "Bột đen"),
        new CompoundSeed("ZnO",     "Zinc oxide",         "Kẽm oxit",                "#F5F5F5",  "Bột trắng"),
        new CompoundSeed("CaCO3",   "Calcium carbonate",  "Canxi cacbonat",          "#F4F1EA",  "Đá vôi, phấn, vỏ sò"),
        new CompoundSeed("CaO",     "Calcium oxide",      "Canxi oxit",              "#EFEAE2",  "Vôi sống"),
        new CompoundSeed("Ca(OH)2", "Calcium hydroxide",  "Canxi hiđroxit",          "#FAFAF7",  "Vôi tôi / nước vôi"),
        new CompoundSeed("HgO",     "Mercury(II) oxide",  "Thủy ngân oxit",          "#C0392B",  "Bột đỏ cam (thí nghiệm Lavoisier)"),
        new CompoundSeed("ZnCl2",   "Zinc chloride",      "Kẽm clorua",              "#EFEFEF",  "Muối trắng"),
        new CompoundSeed("CuSO4",   "Copper(II) sulfate", "Đồng (II) sunfat",        "#2E7FD0",  "Dung dịch màu xanh"),
        new CompoundSeed("FeSO4",   "Iron(II) sulfate",   "Sắt (II) sunfat",         "#7FA86B",  "Dung dịch xanh lục nhạt"),
    };

    private class ReactionSeed
    {
        public string reactants, products, desc;
        public ReactionCondition cond;
        public ReactionSeed(string reactants, string products, ReactionCondition cond, string desc)
        { this.reactants = reactants; this.products = products; this.cond = cond; this.desc = desc; }
    }

    // Format: "2H + O" = 2× hidro (H2) + 1× oxi (O2). Element keys = symbol, compound keys = formula.
    private static readonly ReactionSeed[] Reactions =
    {
        // ----- Chỉ cần trộn / mixing only -----
        new ReactionSeed("CaO + H2O",     "Ca(OH)2",          ReactionCondition.None, "Tôi vôi (CaO tác dụng nước)"),
        new ReactionSeed("Zn + 2HCl",      "ZnCl2 + H",        ReactionCondition.None, "Kẽm tan trong axit sinh hidro"),
        new ReactionSeed("Fe + CuSO4",     "FeSO4 + Cu",       ReactionCondition.None, "Sắt đẩy đồng ra khỏi muối đồng"),
        new ReactionSeed("4Fe + 3O",       "2Fe2O3",           ReactionCondition.None, "Gỉ sét (oxy hóa chậm)"),

        // ----- Đun nóng / heat -----
        new ReactionSeed("2H + O",         "2H2O",             ReactionCondition.Heat, "Đốt hidro trong oxi"),
        new ReactionSeed("C + O",          "CO2",              ReactionCondition.Heat, "Đốt than"),
        new ReactionSeed("S + O",          "SO2",              ReactionCondition.Heat, "Đốt lưu huỳnh"),
        new ReactionSeed("2Mg + O",        "2MgO",             ReactionCondition.Heat, "Đốt magie"),
        new ReactionSeed("4Al + 3O",       "2Al2O3",           ReactionCondition.Heat, "Nhôm cháy trong oxi"),
        new ReactionSeed("2Cu + O",        "2CuO",             ReactionCondition.Heat, "Nung đồng trong oxi"),
        new ReactionSeed("2Na + Cl",       "2NaCl",            ReactionCondition.Heat, "Natri cháy trong clo"),
        new ReactionSeed("N + 3H",         "2NH3",             ReactionCondition.Heat, "Tổng hợp amoniac (Haber)"),
        new ReactionSeed("Fe + S",         "FeS",              ReactionCondition.Heat, "Nung sắt với lưu huỳnh"),
        new ReactionSeed("CaCO3",          "CaO + CO2",        ReactionCondition.Heat, "Đốt vôi (phân hủy đá vôi)"),
        new ReactionSeed("2HgO",           "2Hg + O",          ReactionCondition.Heat, "Phân hủy thủy ngân oxit"),
        new ReactionSeed("H + CuO",        "Cu + H2O",         ReactionCondition.Heat, "Hidro khử đồng oxit"),
        new ReactionSeed("Fe2O3 + 3CO",    "2Fe + 3CO2",       ReactionCondition.Heat, "Tách sắt khỏi quặng (lò cao)"),
        new ReactionSeed("ZnO + C",        "Zn + CO",          ReactionCondition.Heat, "Nung kẽm oxit với than"),
        new ReactionSeed("CH4 + 2O",       "CO2 + 2H2O",       ReactionCondition.Heat, "Đốt metan"),

        // ----- Điện phân / electricity -----
        new ReactionSeed("2H2O",          "2H + O",           ReactionCondition.Electricity, "Điện phân nước"),
    };

    [MenuItem("Tools/Chemistry/Generate Compounds, Reactions & Database")]
    public static void GenerateAll()
    {
        if (!AssetDatabase.IsValidFolder(ElementsFolder))
        {
            Debug.LogError("[Chemistry] Assets/Elements not found — run Tools > Periodic Table > Generate All Elements first.");
            return;
        }

        EnsureFolder(CompoundsFolder);
        EnsureFolder(ReactionsFolder);
        EnsureFolder("Assets/Resources");

        // 1. Library of everything, keyed by symbol/formula (case-sensitive!)
        var library = new Dictionary<string, SubstanceData>();
        foreach (var guid in AssetDatabase.FindAssets("t:ElementData", new[] { ElementsFolder }))
        {
            var el = AssetDatabase.LoadAssetAtPath<ElementData>(AssetDatabase.GUIDToAssetPath(guid));
            if (el != null && !string.IsNullOrEmpty(el.symbol) && !library.ContainsKey(el.symbol))
                library.Add(el.symbol, el);
        }
        if (library.Count < 118)
            Debug.LogWarning($"[Chemistry] Only {library.Count} elements found (expected 118).");

        // 2. Compounds
        foreach (var c in Compounds)
        {
            string path = $"{CompoundsFolder}/{c.vi} ({c.formula}).asset";
            var asset = AssetDatabase.LoadAssetAtPath<CompoundData>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CompoundData>();
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.formula = c.formula;
            asset.englishName = c.en;
            asset.vietnameseName = c.vi;
            asset.description = c.desc;
            asset.isColorless = string.IsNullOrEmpty(c.colorHex);
            asset.color = ColorUtility.TryParseHtmlString(c.colorHex, out var col) ? col : Color.white;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SetLabels(asset, new[] { c.vi, c.en, c.formula });
            library[c.formula] = asset;
        }

        // 3. Reactions
        var reactionAssets = new List<ReactionData>();
        for (int i = 0; i < Reactions.Length; i++)
        {
            var r = Reactions[i];
            string path = $"{ReactionsFolder}/{i + 1:000} - {r.desc}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<ReactionData>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ReactionData>();
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.reactants = ParseSide(r.reactants, library);
            asset.products  = ParseSide(r.products, library);
            asset.conditions = r.cond;
            asset.description = r.desc;
            EditorUtility.SetDirty(asset);
            reactionAssets.Add(asset);
        }

        // 4. Database (goes in Resources so builds can load it)
        var db = AssetDatabase.LoadAssetAtPath<ReactionDatabase>(DatabasePath);
        if (db == null)
        {
            db = ScriptableObject.CreateInstance<ReactionDatabase>();
            AssetDatabase.CreateAsset(db, DatabasePath);
        }
        db.reactions = reactionAssets;
        EditorUtility.SetDirty(db);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Chemistry] {Compounds.Length} compounds + {Reactions.Length} reactions generated, database updated.");
    }

    [MenuItem("Tools/Chemistry/Validate Reactions")]
    public static void Validate()
    {
        int issues = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:ReactionData", new[] { ReactionsFolder }))
        {
            var r = AssetDatabase.LoadAssetAtPath<ReactionData>(AssetDatabase.GUIDToAssetPath(guid));
            if (r == null) continue;

            if (r.reactants.Count == 0 || r.products.Count == 0)
            { Debug.LogWarning($"[Chemistry] {r.name}: missing side of the reaction"); issues++; }

            foreach (var s in r.reactants) if (s == null || s.substance == null)
            { Debug.LogWarning($"[Chemistry] {r.name}: null reactant"); issues++; }

            foreach (var s in r.products) if (s == null || s.substance == null)
            { Debug.LogWarning($"[Chemistry] {r.name}: null product"); issues++; }
        }
        Debug.Log(issues == 0 ? "[Chemistry] All reactions OK." : $"[Chemistry] {issues} issue(s) found — see warnings above.");
    }

    /// <summary>"2H2O + CaO" → [2×H2O, 1×CaO]. Leading digits = count, rest = key.</summary>
    private static List<SubstanceData.Amount> ParseSide(string side, Dictionary<string, SubstanceData> library)
    {
        var result = new List<SubstanceData.Amount>();
        foreach (var token in side.Split('+'))
        {
            string t = token.Trim();
            if (t.Length == 0) continue;

            int i = 0;
            while (i < t.Length && char.IsDigit(t[i])) i++;
            int count = i > 0 && int.TryParse(t.Substring(0, i), out int n) ? n : 1;
            string key = t.Substring(i);

            if (!library.TryGetValue(key, out var sub))
            {
                Debug.LogError($"[Chemistry] Unknown substance '{key}' in \"{side}\". Case matters: Co ≠ CO.");
                continue;
            }
            result.Add(new SubstanceData.Amount { substance = sub, count = count });
        }
        return result;
    }

    private static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string child = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(child))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = child;
        }
    }
}