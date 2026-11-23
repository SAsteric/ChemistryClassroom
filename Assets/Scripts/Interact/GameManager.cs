using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    [Header("UI pha chế dung dịch")]
    public GameObject SuckFromBottleUI;
    public GameObject DispenseFromPipetUI;
    public GameObject ControlUI;

    [Header("UI Button Menu")]
    public GameObject SettingUI;
    public GameObject EnterLabBtn;
    public GameObject ExitLabBtn;
    public GameObject SettingBtn;

    [Header("UI Setting")]
    public Slider mouseSensitiveSlider;

    [Header("UI Player Interact")]
    public GameObject InteractUI;

    [Header("Setting Used On Platform")]
    public GameObject MobileUI;
    public GameObject PcUI;

    [SerializeField] private AudioManager audioManager; // Đổi tên tránh trùng thuộc tính 'audio' cũ của Component

    private void Start()
    {
        if (audioManager == null) audioManager = FindAnyObjectByType<AudioManager>();

        if (audioManager != null)
        {
            audioManager.PlayMusic();
        }

        if (SettingUI != null) SettingUI.SetActive(false);
        if (EnterLabBtn != null) EnterLabBtn.SetActive(true);
        if (ExitLabBtn != null) ExitLabBtn.SetActive(true);
        if (SettingBtn != null) SettingBtn.SetActive(true);
    }

    public void OpenSettingUI()
    {
        if (audioManager != null) audioManager.ButtonClick();
        if (SettingUI != null) SettingUI.SetActive(true);
        if (EnterLabBtn != null) EnterLabBtn.SetActive(false);
        if (ExitLabBtn != null) ExitLabBtn.SetActive(false);
        if (SettingBtn != null) SettingBtn.SetActive(false);
    }

    public void CloseSettingUI()
    {
        if (audioManager != null) audioManager.ButtonClick();
        if (SettingUI != null) SettingUI.SetActive(false);
        if (EnterLabBtn != null) EnterLabBtn.SetActive(true);
        if (ExitLabBtn != null) ExitLabBtn.SetActive(true);
        if (SettingBtn != null) SettingBtn.SetActive(true);
    }

    public void EnterLab()
    {
        if (audioManager != null) audioManager.ButtonClick();
        Time.timeScale = 1.0f;
        SceneManager.LoadScene("Map");
    }

    public void ExitLab()
    {
        if (audioManager != null) audioManager.ButtonClick();
        Application.Quit();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

   
}