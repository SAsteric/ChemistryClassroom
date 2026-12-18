using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Gameplay-only, modal pause menu. It uses the existing HUD's fonts and
/// rounded artwork, and does not disable gameplay components (their OnDisable
/// callbacks can otherwise return the beaker, stop a reaction or lose a view).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
[AddComponentMenu("Chemistry/Pause Menu")]
public sealed class PauseMenu : MonoBehaviour
{
    private enum Page { Main, Settings, ConfirmTitle, ConfirmQuit }

    private static PauseMenu instance;
    private static int blockedThroughFrame = -1;
    public static bool IsAvailable => instance != null && instance.isActiveAndEnabled;
    public static bool IsPaused => IsAvailable && instance.paused;

    // Input actions can fire before Update. Treat the Escape/Start press
    // itself and the closing frame as modal too, so no click/key leaks through.
    public static bool BlocksGameplayInput => IsAvailable &&
        (instance.paused || Time.frameCount <= blockedThroughFrame || PausePressedThisFrame());

    private bool paused;
    private float previousTimeScale;
    private bool previousAudioPause;
    private CursorLockMode previousLock;
    private bool previousCursorVisible;
    private Page currentPage;
    private Canvas menuCanvas;
    private RectTransform safeRoot, card, pauseShortcut;
    private GameObject overlay, mainPage, settingsPage, confirmPage;
    private Button resumeButton, settingsBackButton, confirmBackButton;
    private Text confirmTitle, confirmText, confirmButtonText;
    private Font font;
    private int lastWidth, lastHeight;
    private Rect lastSafeArea;

    private static readonly Color Accent = new Color(.30f, .88f, .80f);
    private static readonly Color Panel = new Color(.035f, .065f, .08f, .98f);
    private static readonly Color Neutral = new Color(.14f, .20f, .24f, 1f);
    private static readonly Color Danger = new Color(.63f, .20f, .19f, 1f);
    private static readonly Color Muted = new Color(.74f, .81f, .85f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        blockedThroughFrame = -1;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        TryInstall(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => TryInstall(scene);

    private static void TryInstall(Scene scene)
    {
        if (!scene.IsValid() || IsAvailable) return;
        foreach (PlayerController player in FindObjectsByType<PlayerController>(FindObjectsInactive.Include))
        {
            if (player == null || player.gameObject.scene != scene) continue;
            GameObject menu = new GameObject("PauseMenu (runtime)");
            SceneManager.MoveGameObjectToScene(menu, scene);
            menu.AddComponent<PauseMenu>();
            return;
        }
    }

    private void OnEnable()
    {
        if (instance != null && instance != this)
        {
            enabled = false;
            return;
        }

        instance = this;
        if (menuCanvas == null) BuildMenu();
        menuCanvas.gameObject.SetActive(true);
        overlay.SetActive(false);
        pauseShortcut.gameObject.SetActive(true);
        UpdateLayout();
    }

    private void OnDisable()
    {
        if (instance != this) return;
        ReleasePause(true);
        if (menuCanvas != null) menuCanvas.gameObject.SetActive(false);
        instance = null;
    }

    private static bool PausePressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) return true;
        Gamepad pad = Gamepad.current;
        if (pad != null && pad.startButton.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape)) return true;
#endif
        return false;
    }

    private void Update()
    {
        if (Screen.width != lastWidth || Screen.height != lastHeight || Screen.safeArea != lastSafeArea)
            UpdateLayout();

        if (PausePressedThisFrame())
        {
            if (!paused) Open();
            else if (currentPage == Page.Main) Resume();
            else ShowPage(Page.Main);
        }
    }

    public void Open()
    {
        if (paused || !isActiveAndEnabled || instance != this) return;

        previousTimeScale = Time.timeScale;
        previousAudioPause = AudioListener.pause;
        previousLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;

        paused = true;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        // Stop pointer holds cleanly, instead of leaving a gas-pump button stuck.
        foreach (HoldButton hold in FindObjectsByType<HoldButton>())
            if (hold != null) hold.CancelHold();
        foreach (ChemistryHUD hud in FindObjectsByType<ChemistryHUD>())
            if (hud != null) hud.ReleaseAmountFocusForPause();

        EnsureEventSystem();
        pauseShortcut.gameObject.SetActive(false);
        overlay.SetActive(true);
        UpdateLayout();
        ShowPage(Page.Main);
    }

    public void Resume()
    {
        if (!paused) return;
        ReleasePause(true);
        overlay.SetActive(false);
        pauseShortcut.gameObject.SetActive(true);
    }

    private void ReleasePause(bool restoreCursor)
    {
        if (!paused) return;
        paused = false;
        blockedThroughFrame = Time.frameCount + 1;
        Time.timeScale = previousTimeScale;
        AudioListener.pause = previousAudioPause;
        if (EventSystem.current != null)
        {
            GameObject selection = EventSystem.current.currentSelectedGameObject;
            if (menuCanvas != null && selection != null && selection.transform.IsChildOf(menuCanvas.transform))
                EventSystem.current.SetSelectedGameObject(null);
        }
        if (restoreCursor)
        {
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursorVisible;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void ConfirmExit()
    {
        if (!paused) return;
        if (currentPage == Page.ConfirmTitle)
        {
            if (!Application.CanStreamedLevelBeLoaded("MainMenu"))
            {
                confirmText.text = "MainMenu is not in the build scene list.";
                return;
            }
            ReleasePause(false);
            SceneManager.LoadScene("MainMenu");
        }
        else if (currentPage == Page.ConfirmQuit)
        {
            ReleasePause(false);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    private static void EnsureEventSystem()
    {
        EventSystem system = EventSystem.current;
        if (system == null) system = FindAnyObjectByType<EventSystem>();
        if (system == null)
        {
            GameObject go = new GameObject("EventSystem", typeof(EventSystem));
            system = go.GetComponent<EventSystem>();
        }
        if (!system.gameObject.activeInHierarchy) return;
        ChemistryHUD.FixEventSystemModule(system.gameObject);
    }

    private void ShowPage(Page page)
    {
        currentPage = page;
        mainPage.SetActive(page == Page.Main);
        settingsPage.SetActive(page == Page.Settings);
        confirmPage.SetActive(page == Page.ConfirmTitle || page == Page.ConfirmQuit);
        if (page == Page.ConfirmTitle || page == Page.ConfirmQuit)
        {
            bool title = page == Page.ConfirmTitle;
            confirmTitle.text = title ? "RETURN TO TITLE?" : "QUIT GAME?";
            confirmText.text = title ? "Leave the current lab session and return to the title screen?"
                : "Leave the lab and close the game?";
            confirmButtonText.text = title ? "Return to title" : "Quit to desktop";
        }
        Button focus = page == Page.Main ? resumeButton :
            page == Page.Settings ? settingsBackButton : confirmBackButton;
        if (EventSystem.current != null && focus != null)
            EventSystem.current.SetSelectedGameObject(focus.gameObject);
    }

    private void BuildMenu()
    {
        font = ChemistryHUD.GetUiFont();
        GameObject go = new GameObject("PauseCanvas", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform, false);
        menuCanvas = go.GetComponent<Canvas>();
        menuCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        menuCanvas.sortingOrder = 32000;
        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.matchWidthOrHeight = .5f;

        // Full-screen dimmer is a raycast target: it blocks the scene UI.
        RectTransform dimmer = Stretch(menuCanvas.transform, "PauseOverlay");
        overlay = dimmer.gameObject;
        Image dim = dimmer.gameObject.AddComponent<Image>();
        dim.color = new Color(.012f, .022f, .03f, .76f);
        dim.raycastTarget = true;

        safeRoot = Stretch(dimmer, "SafeArea");
        card = MakeRect(safeRoot, "Panel", Vector2.zero, new Vector2(430, 496));
        Image cardImage = card.gameObject.AddComponent<Image>();
        cardImage.sprite = ChemistryHUD.RoundedSprite(20);
        cardImage.type = Image.Type.Sliced;
        cardImage.color = Panel;
        cardImage.raycastTarget = true;

        RectTransform accent = MakeRect(card, "Accent", new Vector2(0, 228), new Vector2(74, 4));
        Image bar = accent.gameObject.AddComponent<Image>();
        bar.sprite = ChemistryHUD.RoundedSprite(2);
        bar.type = Image.Type.Sliced;
        bar.color = Accent;
        bar.raycastTarget = false;

        mainPage = Stretch(card, "MainPage").gameObject;
        Label(mainPage.transform, "PAUSED", 38, Color.white, new Vector2(0, 178), new Vector2(390, 54));
        resumeButton = MenuButton(mainPage.transform, "Resume", 96, Accent, new Color(.04f, .11f, .12f), Resume);
        MenuButton(mainPage.transform, "Settings", 25, Neutral, Color.white, () => ShowPage(Page.Settings));
        MenuButton(mainPage.transform, "Return to title", -46, Neutral, Color.white, () => ShowPage(Page.ConfirmTitle));
        MenuButton(mainPage.transform, "Quit to desktop", -117, Danger, Color.white, () => ShowPage(Page.ConfirmQuit));
        Label(mainPage.transform, "ESC  /  START  •  RESUME", 13, Muted, new Vector2(0, -207), new Vector2(390, 26));

        settingsPage = Stretch(card, "SettingsPage").gameObject;
        Label(settingsPage.transform, "SETTINGS", 35, Color.white, new Vector2(0, 178), new Vector2(390, 54));
        Label(settingsPage.transform, "Settings are coming soon.", 22, Muted, new Vector2(0, 33), new Vector2(350, 100));
        settingsBackButton = MenuButton(settingsPage.transform, "Back", -132, Neutral, Color.white, () => ShowPage(Page.Main));

        confirmPage = Stretch(card, "ConfirmPage").gameObject;
        confirmTitle = Label(confirmPage.transform, "", 31, Color.white, new Vector2(0, 178), new Vector2(390, 54));
        confirmText = Label(confirmPage.transform, "", 21, Muted, new Vector2(0, 58), new Vector2(350, 98));
        confirmBackButton = MenuButton(confirmPage.transform, "Cancel", -65, Neutral, Color.white, () => ShowPage(Page.Main));
        Button confirm = MenuButton(confirmPage.transform, "Leave", -136, Danger, Color.white, ConfirmExit);
        confirmButtonText = confirm.GetComponentInChildren<Text>();

        // The compact button sits to the left of the existing top-right X.
        // Useful for touch and unlocked-cursor table mode; Escape works anywhere.
        Button shortcut = MakeButton(menuCanvas.transform, "PauseShortcut", "PAUSE", 15,
            Neutral, Color.white, new Vector2(92, 42), Open);
        pauseShortcut = shortcut.GetComponent<RectTransform>();
        pauseShortcut.pivot = Vector2.one;

        overlay.SetActive(false);
    }

    private void UpdateLayout()
    {
        if (menuCanvas == null) return;
        lastWidth = Screen.width;
        lastHeight = Screen.height;
        lastSafeArea = Screen.safeArea;
        float width = Mathf.Max(1, Screen.width);
        float height = Mathf.Max(1, Screen.height);
        Vector2 min = new Vector2(lastSafeArea.xMin / width, lastSafeArea.yMin / height);
        Vector2 max = new Vector2(lastSafeArea.xMax / width, lastSafeArea.yMax / height);
        safeRoot.anchorMin = min;
        safeRoot.anchorMax = max;
        safeRoot.offsetMin = safeRoot.offsetMax = Vector2.zero;
        pauseShortcut.anchorMin = pauseShortcut.anchorMax = max;
        pauseShortcut.anchoredPosition = new Vector2(-72, -16);
        Canvas.ForceUpdateCanvases();
        // Use the canvas's size, not the inactive panel's cached layout.
        Vector2 canvasSize = ((RectTransform)menuCanvas.transform).rect.size;
        Vector2 safeSize = Vector2.Scale(canvasSize, max - min);
        float fit = Mathf.Clamp01(Mathf.Min(safeSize.x / 460f, safeSize.y / 526f));
        card.localScale = Vector3.one * Mathf.Max(.01f, fit);
    }

    private Button MenuButton(Transform parent, string label, float y, Color background,
        Color foreground, UnityEngine.Events.UnityAction action)
    {
        Button b = MakeButton(parent, label, label, 22, background, foreground, new Vector2(342, 56), action);
        b.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, y);
        return b;
    }

    private Button MakeButton(Transform parent, string name, string label, int size, Color background,
        Color foreground, Vector2 dimensions, UnityEngine.Events.UnityAction action)
    {
        RectTransform rect = MakeRect(parent, name, Vector2.zero, dimensions);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = ChemistryHUD.RoundedSprite(12);
        image.type = Image.Type.Sliced;
        image.color = Color.white;
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = background;
        colors.highlightedColor = Color.Lerp(background, Color.white, .19f);
        colors.selectedColor = Color.Lerp(background, Color.white, .12f);
        colors.pressedColor = Color.Lerp(background, Color.black, .22f);
        colors.fadeDuration = .08f;
        button.colors = colors;
        Label(rect, label, size, foreground, Vector2.zero, dimensions - new Vector2(16, 8));
        button.onClick.AddListener(action);
        return button;
    }

    private Text Label(Transform parent, string value, int size, Color color, Vector2 pos, Vector2 dimensions)
    {
        RectTransform rect = MakeRect(parent, "Label", pos, dimensions);
        Text label = rect.gameObject.AddComponent<Text>();
        label.font = font;
        label.text = value;
        label.fontSize = size;
        label.fontStyle = FontStyle.Bold;
        label.color = color;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        return label;
    }

    private static RectTransform MakeRect(Transform parent, string name, Vector2 pos, Vector2 size)
    {
        RectTransform rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;
        return rect;
    }

    private static RectTransform Stretch(Transform parent, string name)
    {
        RectTransform rect = MakeRect(parent, name, Vector2.zero, Vector2.zero);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }
}
