using UnityEngine;

public class LabTesterGUI : MonoBehaviour
{
    [Header("Tham chiếu các Object trong Scene")]
    [SerializeField] private BottleController bottleNaOH;
    [SerializeField] private BottleController bottleHCl;
    [SerializeField] private PipetController pipette;
    [SerializeField] private BeakerController beaker;

    [Header("Cấu hình kiểm thử")]
    [SerializeField] private float amountMl = 10f;

    private void OnGUI()
    {
        // Tạo khung điều khiển ở góc trên bên trái màn hình Game
        GUILayout.BeginArea(new Rect(20, 20, 280, 400), "BẢNG KIỂM THỬ PHÒNG THÍ NGHIỆM", GUI.skin.window);

        GUILayout.Space(10);
        GUILayout.Label($"Lượng thao tác mỗi lần: {amountMl} ml");

        // 1. HÚT DUNG DỊCH
        if (GUILayout.Button("1. Hút 10ml NaOH vào Pipet"))
        {
            if (pipette != null && bottleNaOH != null)
                pipette.SuckFromBottle(bottleNaOH, amountMl);
        }

        if (GUILayout.Button("2. Hút 10ml HCl vào Pipet"))
        {
            if (pipette != null && bottleHCl != null)
                pipette.SuckFromBottle(bottleHCl, amountMl);
        }

        GUILayout.Space(10);

        // 2. BƠM VÀ XẢ DUNG DỊCH
        if (GUILayout.Button("3. Bơm dung dịch từ Pipet vào Beaker"))
        {
            if (pipette != null && beaker != null)
                pipette.DispenseToBeaker(beaker, amountMl);
        }

        if (GUILayout.Button("4. Xả sạch Pipet"))
        {
            if (pipette != null)
                pipette.ClearPipette();
        }

        GUILayout.Space(10);

        // 3. THAO TÁC TRỰC TIẾP TRÊN BEAKER
        if (GUILayout.Button("5. Rót thẳng 50ml NaOH & 50ml HCl"))
        {
            if (beaker != null && bottleNaOH != null && bottleHCl != null)
            {
                beaker.AddSubstance(bottleNaOH.Substance, 50f);
                beaker.AddSubstance(bottleHCl.Substance, 50f);
            }
        }

        if (GUILayout.Button("6. Dọn sạch Beaker"))
        {
            if (beaker != null)
                beaker.ClearBeaker();
        }

        GUILayout.EndArea();
    }
}