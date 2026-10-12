using UnityEditor;
using UnityEngine;

/// <summary>
/// Generates one ElementData asset per element of the periodic table.
/// Menu: Tools > Periodic Table > Generate All Elements
/// Vietnamese names follow Vietnamese chemical nomenclature
/// (e.g. Agon for Ar, Wolfram for W, Bạch kim for Pt).
/// </summary>
public static class ElementGenerator
{
    private const string Folder = "Assets/Elements";

    private class ElementSeed
    {
        public int z;
        public string sym, en, vi, formula, reaction, colorHex;

        public ElementSeed(int z, string sym, string en, string vi, string formula, string reaction, string colorHex)
        {
            this.z = z; this.sym = sym; this.en = en; this.vi = vi;
            this.formula = formula; this.reaction = reaction; this.colorHex = colorHex;
        }
    }

    // colorHex: "#RRGGBB", empty string = colorless.
    // formula:  molecular form (H2, P4...), empty = monatomic.
    // reaction: simplified way to obtain the element, empty = none.
    private static readonly ElementSeed[] Table =
    {
        new ElementSeed(1,   "H",  "Hydrogen",      "Hidro",       "H2", "Zn + 2HCl → ZnCl2 + H2", ""),
        new ElementSeed(2,   "He", "Helium",        "Heli",        "", "", ""),
        new ElementSeed(3,   "Li", "Lithium",      "Liti",        "", "", "#C9CED4"),
        new ElementSeed(4,   "Be", "Beryllium",    "Berylli",     "", "", "#787D82"),
        new ElementSeed(5,   "B",  "Boron",        "Bo",          "", "", "#342F2A"),
        new ElementSeed(6,   "C",  "Carbon",       "Cacbon",      "", "", "#1B1B1B"),
        new ElementSeed(7,   "N",  "Nitrogen",     "Nitơ",        "N2", "", ""),
        new ElementSeed(8,   "O",  "Oxygen",       "Oxi",         "O2", "2H2O2 → 2H2O + O2", ""),
        new ElementSeed(9,   "F",  "Fluorine",     "Flo",         "F2", "", "#F1E67E"),
        new ElementSeed(10,  "Ne", "Neon",         "Neon",        "", "", ""),
        new ElementSeed(11,  "Na", "Sodium",       "Natri",       "", "2NaCl → 2Na + Cl2 (điện phân)", "#C3C8CD"),
        new ElementSeed(12,  "Mg", "Magnesium",    "Magie",       "", "MgCl2 → Mg + Cl2 (điện phân)", "#C6CBD1"),
        new ElementSeed(13,  "Al", "Aluminium",    "Nhôm",        "", "2Al2O3 → 4Al + 3O2 (điện phân)", "#B9BEC2"),
        new ElementSeed(14,  "Si", "Silicon",      "Silic",       "", "SiO2 + 2C → Si + 2CO", "#7F8B98"),
        new ElementSeed(15,  "P",  "Phosphorus",   "Phốtpho",     "P4", "2Ca3(PO4)2 + 10C + 6SiO2 → 6CaSiO3 + 10CO + P4", "#F5F0C0"),
        new ElementSeed(16,  "S",  "Sulfur",       "Lưu huỳnh",   "S8", "", "#FFE145"),
        new ElementSeed(17,  "Cl", "Chlorine",     "Clo",         "Cl2", "MnO2 + 4HCl → MnCl2 + 2H2O + Cl2", "#C7DE50"),
        new ElementSeed(18,  "Ar", "Argon",        "Agon",        "", "", ""),
        new ElementSeed(19,  "K",  "Potassium",    "Kali",        "", "Na + KCl → K + NaCl (chưng cất)", "#C4C9CE"),
        new ElementSeed(20,  "Ca", "Calcium",      "Canxi",       "", "CaCl2 → Ca + Cl2 (điện phân)", "#C1C6CB"),
        new ElementSeed(21,  "Sc", "Scandium",     "Scandi",      "", "", "#C2C6CA"),
        new ElementSeed(22,  "Ti", "Titanium",     "Titan",       "", "TiCl4 + 2Mg → Ti + 2MgCl2", "#B3B7BC"),
        new ElementSeed(23,  "V",  "Vanadium",     "Vanađi",      "", "", "#A6AEB3"),
        new ElementSeed(24,  "Cr", "Chromium",     "Crom",        "", "Cr2O3 + 2Al → 2Cr + Al2O3", "#C3C8CC"),
        new ElementSeed(25,  "Mn", "Manganese",    "Mangan",      "", "3MnO2 + 4Al → 3Mn + 2Al2O3", "#9AA0A5"),
        new ElementSeed(26,  "Fe", "Iron",         "Sắt",         "", "Fe2O3 + 3CO → 2Fe + 3CO2", "#ADB0B4"),
        new ElementSeed(27,  "Co", "Cobalt",       "Coban",       "", "", "#7E8A96"),
        new ElementSeed(28,  "Ni", "Nickel",       "Niken",       "", "NiO + H2 → Ni + H2O", "#C7C7BC"),
        new ElementSeed(29,  "Cu", "Copper",       "Đồng",        "", "CuO + H2 → Cu + H2O", "#B87333"),
        new ElementSeed(30,  "Zn", "Zinc",         "Kẽm",         "", "ZnO + C → Zn + CO", "#B3BAC1"),
        new ElementSeed(31,  "Ga", "Gallium",      "Gali",        "", "", "#BEC5D0"),
        new ElementSeed(32,  "Ge", "Germanium",    "Germani",     "", "", "#A9B0B6"),
        new ElementSeed(33,  "As", "Arsenic",      "Asen",        "", "", "#6B7176"),
        new ElementSeed(34,  "Se", "Selenium",     "Selen",       "", "", "#6D7075"),
        new ElementSeed(35,  "Br", "Bromine",      "Brom",        "Br2", "2NaBr + Cl2 → 2NaCl + Br2", "#992C0E"),
        new ElementSeed(36,  "Kr", "Krypton",      "Krypton",     "", "", ""),
        new ElementSeed(37,  "Rb", "Rubidium",     "Rubiđi",      "", "", "#C4C8CD"),
        new ElementSeed(38,  "Sr", "Strontium",    "Stronti",     "", "", "#C5C9CD"),
        new ElementSeed(39,  "Y",  "Yttrium",      "Yttri",       "", "", "#C3C7CB"),
        new ElementSeed(40,  "Zr", "Zirconium",    "Zirconi",     "", "ZrCl4 + 2Mg → Zr + 2MgCl2", "#B8BCC1"),
        new ElementSeed(41,  "Nb", "Niobium",      "Niobi",       "", "", "#A7ABB0"),
        new ElementSeed(42,  "Mo", "Molybdenum",   "Molypđen",    "", "", "#9A9EA1"),
        new ElementSeed(43,  "Tc", "Technetium",   "Techneti",    "", "", "#A9ADAF"),
        new ElementSeed(44,  "Ru", "Ruthenium",    "Rutheni",     "", "", "#C2C6CA"),
        new ElementSeed(45,  "Rh", "Rhodium",      "Rhođi",       "", "", "#D6D9DC"),
        new ElementSeed(46,  "Pd", "Palladium",    "Palađi",      "", "", "#C9CCCE"),
        new ElementSeed(47,  "Ag", "Silver",       "Bạc",         "", "", "#C0C0C0"),
        new ElementSeed(48,  "Cd", "Cadmium",      "Cađmi",       "", "", "#AFB6BC"),
        new ElementSeed(49,  "In", "Indium",       "Inđi",        "", "", "#C3C8CD"),
        new ElementSeed(50,  "Sn", "Tin",          "Thiếc",       "", "SnO2 + 2C → Sn + 2CO", "#C8CCCE"),
        new ElementSeed(51,  "Sb", "Antimony",    "Antimon",     "", "Sb2O3 + 3C → 2Sb + 3CO", "#ADB2BA"),
        new ElementSeed(52,  "Te", "Tellurium",    "Telu",        "", "", "#C1C5C8"),
        new ElementSeed(53,  "I",  "Iodine",       "Iốt",         "I2", "2NaI + Cl2 → 2NaCl + I2", "#522D6B"),
        new ElementSeed(54,  "Xe", "Xenon",        "Xenon",       "", "", ""),
        new ElementSeed(55,  "Cs", "Caesium",      "Xesi",        "", "", "#D9C264"),
        new ElementSeed(56,  "Ba", "Barium",       "Bari",        "", "", "#C2C7CB"),
        new ElementSeed(57,  "La", "Lanthanum",    "Lanthan",     "", "", "#C6CACD"),
        new ElementSeed(58,  "Ce", "Cerium",       "Xeri",        "", "", "#C4C8CB"),
        new ElementSeed(59,  "Pr", "Praseodymium", "Prazeođim",   "", "", "#C6CACE"),
        new ElementSeed(60,  "Nd", "Neodymium",    "Neođim",      "", "", "#C5C9CD"),
        new ElementSeed(61,  "Pm", "Promethium",   "Prômeti",     "", "", "#C5C9CD"),
        new ElementSeed(62,  "Sm", "Samarium",     "Samari",      "", "", "#C6CACD"),
        new ElementSeed(63,  "Eu", "Europium",     "Europi",      "", "", "#C6CACD"),
        new ElementSeed(64,  "Gd", "Gadolinium",   "Gađolini",    "", "", "#C6CACD"),
        new ElementSeed(65,  "Tb", "Terbium",      "Tecbi",       "", "", "#C6CACD"),
        new ElementSeed(66,  "Dy", "Dysprosium",   "Đispromi",    "", "", "#C6CACD"),
        new ElementSeed(67,  "Ho", "Holmium",      "Honmi",       "", "", "#C6CACD"),
        new ElementSeed(68,  "Er", "Erbium",       "Ebi",        "", "", "#C6CACD"),
        new ElementSeed(69,  "Tm", "Thulium",      "Tuli",        "", "", "#C6CACD"),
        new ElementSeed(70,  "Yb", "Ytterbium",    "Ytecbi",      "", "", "#C6CACD"),
        new ElementSeed(71,  "Lu", "Lutetium",     "Luteti",      "", "", "#C6CACD"),
        new ElementSeed(72,  "Hf", "Hafnium",      "Hafni",       "", "", "#A9ADB2"),
        new ElementSeed(73,  "Ta", "Tantalum",     "Tantali",     "", "", "#A0A8B0"),
        new ElementSeed(74,  "W",  "Tungsten",     "Wolfram",     "", "WO3 + 3H2 → W + 3H2O", "#949699"),
        new ElementSeed(75,  "Re", "Rhenium",      "Rheni",       "", "", "#A4A8AB"),
        new ElementSeed(76,  "Os", "Osmium",       "Osmi",        "", "", "#A9B8C2"),
        new ElementSeed(77,  "Ir", "Iridium",      "Iriđi",       "", "", "#C7CACD"),
        new ElementSeed(78,  "Pt", "Platinum",     "Bạch kim",    "", "", "#D6D9DC"),
        new ElementSeed(79,  "Au", "Gold",         "Vàng",        "", "", "#FFD700"),
        new ElementSeed(80,  "Hg", "Mercury",      "Thủy ngân",   "", "2HgO → 2Hg + O2", "#C5CBD0"),
        new ElementSeed(81,  "Tl", "Thallium",     "Tali",        "", "", "#B6BAC0"),
        new ElementSeed(82,  "Pb", "Lead",         "Chì",         "", "PbO + H2 → Pb + H2O", "#6B7378"),
        new ElementSeed(83,  "Bi", "Bismuth",      "Bitmut",      "", "", "#B4AFBA"),
        new ElementSeed(84,  "Po", "Polonium",     "Poloni",      "", "", "#B2ABB8"),
        new ElementSeed(85,  "At", "Astatine",     "Astatin",     "", "", "#3B3542"),
        new ElementSeed(86,  "Rn", "Radon",        "Rađon",       "", "", ""),
        new ElementSeed(87,  "Fr", "Francium",     "Franxi",      "", "", "#C2C6CA"),
        new ElementSeed(88,  "Ra", "Radium",       "Rađi",        "", "", "#C3C7CB"),
        new ElementSeed(89,  "Ac", "Actinium",     "Actini",      "", "", "#C5C9CD"),
        new ElementSeed(90,  "Th", "Thorium",      "Thori",       "", "", "#B0B2B6"),
        new ElementSeed(91,  "Pa", "Protactinium", "Protactini",  "", "", "#A9ADB2"),
        new ElementSeed(92,  "U",  "Uranium",     "Urani",       "", "UF4 + 2Mg → U + 2MgF2", "#8E9398"),
        new ElementSeed(93,  "Np", "Neptunium",    "Neptuni",     "", "", "#ACB0B2"),
        new ElementSeed(94,  "Pu", "Plutonium",    "Plutoni",     "", "", "#B5B9BC"),
        new ElementSeed(95,  "Am", "Americium",    "Americi",     "", "", "#B7BABC"),
        new ElementSeed(96,  "Cm", "Curium",       "Curi",        "", "", "#B8BCBE"),
        new ElementSeed(97,  "Bk", "Berkelium",    "Berkeli",     "", "", "#B9BDC0"),
        new ElementSeed(98,  "Cf", "Californium",  "Californi",   "", "", "#B9BDC0"),
        new ElementSeed(99,  "Es", "Einsteinium",  "Einsteini",   "", "", "#B9BDC0"),
        new ElementSeed(100, "Fm", "Fermium",      "Fermi",       "", "", "#B9BDC0"),
        new ElementSeed(101, "Md", "Mendelevium",  "Menđelevi",   "", "", "#B9BDC0"),
        new ElementSeed(102, "No", "Nobelium",     "Nobeli",      "", "", "#B9BDC0"),
        new ElementSeed(103, "Lr", "Lawrencium",   "Lawrenci",    "", "", "#B9BDC0"),
        new ElementSeed(104, "Rf", "Rutherfordium","Rutherfordi", "", "", "#C0C4C8"),
        new ElementSeed(105, "Db", "Dubnium",      "Đubni",       "", "", "#C0C4C8"),
        new ElementSeed(106, "Sg", "Seaborgium",   "Seabogi",     "", "", "#C0C4C8"),
        new ElementSeed(107, "Bh", "Bohrium",      "Bohri",       "", "", "#C0C4C8"),
        new ElementSeed(108, "Hs", "Hassium",      "Hassi",       "", "", "#C0C4C8"),
        new ElementSeed(109, "Mt", "Meitnerium",   "Meitneri",    "", "", "#C0C4C8"),
        new ElementSeed(110, "Ds", "Darmstadtium", "Darmstadti",  "", "", "#C0C4C8"),
        new ElementSeed(111, "Rg", "Roentgenium",  "Rơntgheni",   "", "", "#C0C4C8"),
        new ElementSeed(112, "Cn", "Copernicium",  "Coperici",    "", "", "#C0C4C8"),
        new ElementSeed(113, "Nh", "Nihonium",     "Nihoni",      "", "", "#C0C4C8"),
        new ElementSeed(114, "Fl", "Flerovium",    "Flerovi",     "", "", "#C0C4C8"),
        new ElementSeed(115, "Mc", "Moscovium",    "Moscovi",     "", "", "#C0C4C8"),
        new ElementSeed(116, "Lv", "Livermorium",  "Livermori",   "", "", "#C0C4C8"),
        new ElementSeed(117, "Ts", "Tennessine",   "Tennessin",   "", "", "#C0C4C8"),
        new ElementSeed(118, "Og", "Oganesson",    "Oganesson",   "", "", "#C0C4C8"),
    };

    [MenuItem("Tools/Periodic Table/Generate All Elements")]
    public static void GenerateAll()
    {
        if (Table.Length != 118)
            Debug.LogWarning($"[Periodic Table] Table has {Table.Length} rows, expected 118.");

        EnsureFolder(Folder);

        foreach (ElementSeed s in Table)
        {
            string path = $"{Folder}/{s.z:000} - {s.vi} ({s.sym}).asset";

            ElementData asset = AssetDatabase.LoadAssetAtPath<ElementData>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ElementData>();
                AssetDatabase.CreateAsset(asset, path);
            }

            asset.atomicNumber = s.z;
            asset.symbol = s.sym;
            asset.englishName = s.en;
            asset.vietnameseName = s.vi;
            asset.molecularFormula = s.formula;
            asset.formationReaction = s.reaction;
            asset.isColorless = string.IsNullOrEmpty(s.colorHex);
            asset.color = ColorUtility.TryParseHtmlString(s.colorHex, out Color c) ? c : Color.white;

            EditorUtility.SetDirty(asset);
            // Labels: searchable by Vietnamese name, English name or symbol
            AssetDatabase.SetLabels(asset, new[] { s.vi, s.en, s.sym });
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Periodic Table] {Table.Length} element assets ready in '{Folder}'.");
    }

    [MenuItem("Tools/Periodic Table/Delete All Elements")]
    public static void DeleteAll()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) return;
        if (!EditorUtility.DisplayDialog("Delete elements?",
                $"Delete the folder '{Folder}' and every element asset inside?", "Delete", "Cancel"))
            return;

        AssetDatabase.DeleteAsset(Folder);
        AssetDatabase.Refresh();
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