using UnityEngine;

// Điểm cập nhật chung cho các phần mở rộng HUD. Không chứa logic tính năng.
public partial class ChemistryHUD : MonoBehaviour
{
    private void LateUpdate()
    {
        // Ưu tiên điều hướng; từng phần tự kiểm tra trạng thái hiển thị.
        // finally đảm bảo một lỗi ở phần trước không bỏ qua phần sau.
        try
        {
            UpdateExitInteractionButton();
        }
        finally
        {
            try { UpdateGasControls(); }
            finally { UpdateSinkControls(); }
        }
    }
}
