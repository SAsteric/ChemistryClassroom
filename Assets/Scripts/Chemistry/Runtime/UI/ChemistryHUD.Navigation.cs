using UnityEngine;
using UnityEngine.UI;

// Điều hướng chung của HUD: nút thoát chế độ tương tác.
public partial class ChemistryHUD : MonoBehaviour
{
    [Header("Thoát khỏi bàn pha chế / bồn rửa")]
    [SerializeField] private bool showExitInteractionButton = true;
    [SerializeField] private Vector2 exitInteractionButtonSize = new Vector2(44f, 44f);
    [SerializeField] private Vector2 exitInteractionButtonPosition = new Vector2(-16f, -16f);
    [SerializeField] private Sprite exitInteractionButtonSprite;
    private RectTransform exitInteractionRect;
    private Button exitInteractionButton;
    private static readonly System.Reflection.MethodInfo exitInteractionMethod =
        typeof(PlayerController).GetMethod("OnExitTable",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Public, null,
            new System.Type[] { typeof(UnityEngine.InputSystem.InputAction.CallbackContext) }, null);

    private bool CanExitInteraction()
    {
        return showExitInteractionButton && player != null &&
            (player.isOnTable || player.isUsingSink || player.onEquipment);
    }

    // Nút nằm trực tiếp trong HUDCanvas, ngoài Root/MainHud và CanvasGroup ẩn của chúng.
    // Tạo ngay khi Canvas có sẵn, dù người chơi chưa vào bàn; khi không dùng thì ẩn.
    private void UpdateExitInteractionButton()
    {
        if (canvas == null) return;
        if (exitInteractionRect == null || exitInteractionRect.parent != canvas.transform || exitInteractionButton == null)
            BuildExitInteractionButton();
        if (exitInteractionRect == null || exitInteractionButton == null) return;
        PositionExitInteractionButton();
        bool visible = CanExitInteraction();
        if (exitInteractionRect.gameObject.activeSelf != visible)
            exitInteractionRect.gameObject.SetActive(visible);
        if (visible && exitInteractionRect.GetSiblingIndex() != canvas.transform.childCount - 1)
            exitInteractionRect.SetAsLastSibling();
        exitInteractionButton.interactable = visible && exitInteractionMethod != null;
    }

    [ContextMenu("Tạo / xem trước nút thoát X")]
    private void PreviewExitInteractionButton()
    {
        if (canvas == null) { Debug.LogWarning("[ChemistryHUD] Hãy tạo HUDCanvas trước.", this); return; }
        BuildExitInteractionButton();
        if (exitInteractionRect == null) return;
        PositionExitInteractionButton();
        exitInteractionRect.SetAsLastSibling();
        exitInteractionRect.gameObject.SetActive(!Application.isPlaying || CanExitInteraction());
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            UnityEditor.EditorUtility.SetDirty(exitInteractionRect.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            UnityEditor.Selection.activeGameObject = exitInteractionRect.gameObject;
        }
#endif
    }

    private void BuildExitInteractionButton()
    {
        if (canvas == null) return;
        // Tận dụng nút được tạo trong Editor, không sinh bản sao khi Play.
        Transform existing = canvas.transform.Find("BtnExitInteraction");
        Transform oldRootButton = root != null ? root.Find("BtnExitInteraction") : null;
        if (existing == null) existing = oldRootButton;
        else if (oldRootButton != null && oldRootButton != existing) oldRootButton.gameObject.SetActive(false);
        GameObject go = existing != null ? existing.gameObject : null;
        if (go == null)
        {
            go = new GameObject("BtnExitInteraction", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(canvas.transform, false);
#if UNITY_EDITOR
            if (!Application.isPlaying) UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Create exit button");
#endif
        }
        go.transform.SetParent(canvas.transform, false);
        exitInteractionRect = go.GetComponent<RectTransform>();
        foreach (Text oldLabel in go.GetComponentsInChildren<Text>(true))
            if (oldLabel.gameObject != go) oldLabel.gameObject.SetActive(false);
        Image bg = go.GetComponent<Image>();
        if (bg == null) bg = go.AddComponent<Image>();
        ApplySprite(bg, exitInteractionButtonSprite, RoundedSprite(10), new Color(0.14f, 0.18f, 0.22f, 0.98f));
        bg.raycastTarget = true;
        exitInteractionButton = go.GetComponent<Button>();
        if (exitInteractionButton == null) exitInteractionButton = go.AddComponent<Button>();
        exitInteractionButton.targetGraphic = bg;
        exitInteractionButton.transition = Selectable.Transition.ColorTint;
        Navigation nav = exitInteractionButton.navigation;
        nav.mode = Navigation.Mode.None;
        exitInteractionButton.navigation = nav;
        exitInteractionButton.onClick.RemoveListener(OnExitInteractionClicked);
        exitInteractionButton.onClick.AddListener(OnExitInteractionClicked);
        // Hai nét chéo tạo dấu X, không phụ thuộc font hoặc TextMeshPro.
        BuildExitStroke("XStrokeA", 45f);
        BuildExitStroke("XStrokeB", -45f);
        PositionExitInteractionButton();
        exitInteractionRect.SetAsLastSibling();
    }

    private void BuildExitStroke(string childName, float angle)
    {
        Transform child = exitInteractionRect.Find(childName);
        GameObject go = child != null ? child.gameObject : new GameObject(childName, typeof(RectTransform), typeof(Image));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(exitInteractionRect, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(24f, 3f);
        rt.localRotation = Quaternion.Euler(0f, 0f, angle);
        rt.localScale = Vector3.one;
        Image img = go.GetComponent<Image>();
        if (img == null) img = go.AddComponent<Image>();
        img.sprite = null;
        img.color = Color.white;
        img.raycastTarget = false;
    }

    private void PositionExitInteractionButton()
    {
        if (exitInteractionRect == null) return;
        // Neo vào góc phải của safe area để không nằm ngoài màn hình trên điện thoại.
        Rect safe = Screen.safeArea;
        Vector2 corner = new Vector2(safe.xMax / Mathf.Max(1, Screen.width), safe.yMax / Mathf.Max(1, Screen.height));
        exitInteractionRect.anchorMin = exitInteractionRect.anchorMax = corner;
        exitInteractionRect.pivot = Vector2.one;
        exitInteractionRect.anchoredPosition = exitInteractionButtonPosition;
        exitInteractionRect.sizeDelta = new Vector2(Mathf.Max(32f, exitInteractionButtonSize.x),
            Mathf.Max(32f, exitInteractionButtonSize.y));
        exitInteractionRect.localScale = Vector3.one;
    }

    private void OnExitInteractionClicked()
    {
        if (!isActiveAndEnabled || !CanExitInteraction() || exitInteractionMethod == null) return;
        // Các hệ thống khác tự kết thúc khi trạng thái tương tác thay đổi.
        try
        {
            exitInteractionMethod.Invoke(player, new object[] { default(UnityEngine.InputSystem.InputAction.CallbackContext) });
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex, this);
            ShowTextToast("Không thể rời bàn lúc này.");
            return;
        }
        if (exitInteractionRect != null) exitInteractionRect.gameObject.SetActive(false);
        if (audio != null) PlaySound(audio.ButtonClick, "exit-table");
    }
}
