using Unity.VectorGraphics;
using UnityEngine;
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

    [Header("UI Setting")]
    public Slider mouseSensitiveSlider;// chua co ham de apply sens

    [Header("UI Player Interact")]
    public GameObject InteractUI;

    [Header("Setting Used On Platform")]
    public GameObject MobileUI;
    public GameObject PcUI;

    [SerializeField] private AudioManager audio;

    void Start()
    {
        audio = FindAnyObjectByType<AudioManager>();

        audio.PlayMusic();
        if (SettingUI != null)
        {
            SettingUI.gameObject.SetActive(false);
        }
    }
    public void OpenSettingUI()
    {
        if(audio != null)
        {
            audio.ButtonClick();
        }
        if (SettingUI != null)
        {
            SettingUI.gameObject.SetActive(true);
        }
    }
    public void CloseSettingUI()
    {
        if (audio != null)
        {
            audio.ButtonClick();
        }
        if (SettingUI != null)
        {
            SettingUI.gameObject.SetActive(false);
        }
    }
    public void EnterLab()
    {
        if (audio != null)
        {
            audio.ButtonClick();
        }
        Time.timeScale = 1.0f;
        SceneManager.LoadScene("");
    }
    public void ExitLab()
    {
        if (audio != null)
        {
            audio.ButtonClick();
        }
        Application.Quit();

        #if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
        #endif
    }
}
