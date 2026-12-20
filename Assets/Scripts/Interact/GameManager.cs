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

    [Header("Audio Settings")]
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private AudioManager audioManager;

    [Header("UI Setting")]
    public Slider mouseSensitiveSlider;

    [Header("UI Player Interact")]
    public GameObject InteractUI;

    [Header("Setting Used On Platform")]
    public GameObject MobileUI;
    public GameObject PcUI;

    private bool isMainMenu;
    private bool settingsOpen;
    private bool isLoading;

    private void Awake()
    {
        isMainMenu = gameObject.scene.name == "MainMenu";

        if (!isMainMenu) return;

        Time.timeScale = 1f;
        AudioListener.pause = false;

        ShowMouse();
    }

    private void Start()
    {
        if (audioManager == null)
            audioManager = FindAnyObjectByType<AudioManager>();

        if (audioManager != null)
            audioManager.PlayMusic();

        if (!isMainMenu) return;

        ShowMouse();
        SetSettingsVisible(false);

        SetupAudioSettings();
    }

    private void Update()
    {
        if (!isMainMenu || isLoading) return;

        // Escape returns to the main menu.
        if (settingsOpen &&
            Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CloseSettingUI();
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (isMainMenu && !isLoading && hasFocus)
            ShowMouse();

        if (isMainMenu && !hasFocus && settingsOpen)
            PlayerPrefs.Save();
    }

    private void ShowMouse()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    // =========================
    // MAIN MENU
    // =========================

    public void EnterLab()
    {
        if (isLoading) return;

        if (!Application.CanStreamedLevelBeLoaded("Map"))
        {
            Debug.LogError("Map scene is missing from Build Settings.");
            return;
        }

        isLoading = true;

        if (audioManager != null)
            audioManager.ButtonClick();

        PlayerPrefs.Save();

        Time.timeScale = 1f;
        AudioListener.pause = false;

        SceneManager.LoadScene("Map");
    }

    public void OpenSettingUI()
    {
        if (isLoading) return;

        if (audioManager != null)
            audioManager.ButtonClick();

        ShowMouse();
        RefreshAudioSettings();
        SetSettingsVisible(true);
    }

    public void CloseSettingUI()
    {
        if (audioManager != null)
            audioManager.ButtonClick();

        PlayerPrefs.Save();

        SetSettingsVisible(false);
        ShowMouse();
    }

    private void SetSettingsVisible(bool visible)
    {
        settingsOpen = visible;

        if (SettingUI != null)
            SettingUI.SetActive(visible);

        if (EnterLabBtn != null)
            EnterLabBtn.SetActive(!visible);

        if (ExitLabBtn != null)
            ExitLabBtn.SetActive(!visible);

        if (SettingBtn != null)
            SettingBtn.SetActive(!visible);
    }

    // =========================
    // AUDIO SETTINGS
    // =========================

    private void SetupAudioSettings()
    {
        if (musicSlider != null)
        {
            musicSlider.minValue = 0f;
            musicSlider.maxValue = 1f;
            musicSlider.wholeNumbers = false;

            musicSlider.onValueChanged.AddListener(
                OnMusicVolumeChanged);
        }

        if (sfxSlider != null)
        {
            sfxSlider.minValue = 0f;
            sfxSlider.maxValue = 1f;
            sfxSlider.wholeNumbers = false;

            sfxSlider.onValueChanged.AddListener(
                OnSfxVolumeChanged);
        }

        RefreshAudioSettings();
    }

    private void RefreshAudioSettings()
    {
        if (musicSlider != null)
        {
            musicSlider.SetValueWithoutNotify(
                AudioManager.GetMusicVolume());
        }

        if (sfxSlider != null)
        {
            sfxSlider.SetValueWithoutNotify(
                AudioManager.GetSfxVolume());
        }
    }

    public void OnMusicVolumeChanged(float value)
    {
        AudioManager.SetMusicVolume(value);
    }

    public void OnSfxVolumeChanged(float value)
    {
        AudioManager.SetSfxVolume(value);
    }

    private void OnDestroy()
    {
        if (!isMainMenu) return;

        if (musicSlider != null)
            musicSlider.onValueChanged.RemoveListener(
                OnMusicVolumeChanged);

        if (sfxSlider != null)
            sfxSlider.onValueChanged.RemoveListener(
                OnSfxVolumeChanged);

        if (settingsOpen)
            PlayerPrefs.Save();
    }

    // =========================
    // EXIT GAME
    // =========================

    public void ExitLab()
    {
        if (audioManager != null)
            audioManager.ButtonClick();

        PlayerPrefs.Save();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}