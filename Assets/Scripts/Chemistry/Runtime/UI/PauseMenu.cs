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
        (instance.paused || Time.frameCount <= blockedThroughFrame || PausePressedThisFrame() ||
            instance.desktopPointerMode || instance.WantsDesktopPointer() || instance.PointerOnPauseButton());

    private bool paused;
    private bool desktopPointerMode, pointerWasVisible;
    private CursorLockMode pointerPreviousLock;
    private float previousTimeScale;
    private bool previousAudioPause;
    private CursorLockMode previousLock;
    private bool previousCursorVisible;
    private Page currentPage;
    private Canvas menuCanvas;
    private RectTransform safeRoot, card, pauseShortcut;
    private Text quitButtonText, menuHint;
    private ChemistryHUD gameplayHud;
    private bool touchLayout;
    private GameObject overlay, mainPage, settingsPage, confirmPage;
    private Button resumeButton, settingsBackButton, confirmBackButton;
    private Text confirmTitle, confirmText, confirmButtonText;
    private Slider musicSlider, sfxSlider;
    private Text musicPercent, sfxPercent;
    private bool volumeSettingsDirty;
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

    private void Start()
    {
        // Needed even if the map has no ChemistryHUD: the touch shortcut
        // must be clickable before the pause overlay has ever opened.
        EnsureEventSystem();
    }

    private void OnDisable()
    {
        if (instance != this) return;
        ReleasePause(true);
        EndDesktopPointer();
        if (menuCanvas != null) menuCanvas.gameObject.SetActive(false);
        instance = null;
    }

    private static bool PausePressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        if (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame) return true;
#endif
        return EscapePressed();
    }

    private static bool EscapePressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape)) return true;
#endif
        return false;
    }

    private bool WantsDesktopPointer()
    {
        if (Application.isMobilePlatform || paused ||
            (!desktopPointerMode && Cursor.lockState != CursorLockMode.Locked)) return false;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.tabKey.isPressed) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKey(KeyCode.Tab)) return true;
#endif
        return false;
    }

    private void UpdateDesktopPointer()
    {
        if (WantsDesktopPointer())
        {
            if (desktopPointerMode) return;
            pointerPreviousLock = Cursor.lockState;
            pointerWasVisible = Cursor.visible;
            desktopPointerMode = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            EndDesktopPointer();
        }
    }

    private void EndDesktopPointer()
    {
        if (!desktopPointerMode) return;
        desktopPointerMode = false;
        Cursor.lockState = pointerPreviousLock;
        Cursor.visible = pointerWasVisible;
        // Ignore the key-release frame too, so the first camera delta or
        // click after returning to mouse-look cannot leak through.
        blockedThroughFrame = Time.frameCount;
    }

    private bool PointerOnPauseButton()
    {
        if (pauseShortcut == null || !pauseShortcut.gameObject.activeInHierarchy) return false;
#if ENABLE_INPUT_SYSTEM
        Touchscreen screen = Touchscreen.current;
        if (screen != null)
        {
            foreach (var touch in screen.touches)
            {
                if ((touch.press.isPressed || touch.press.wasReleasedThisFrame) &&
                    RectTransformUtility.RectangleContainsScreenPoint(pauseShortcut, touch.position.ReadValue()))
                    return true;
            }
        }
        Mouse mouse = Mouse.current;
        if (Cursor.lockState != CursorLockMode.Locked && mouse != null &&
            (mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame) &&
            RectTransformUtility.RectangleContainsScreenPoint(pauseShortcut, mouse.position.ReadValue()))
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            if (RectTransformUtility.RectangleContainsScreenPoint(pauseShortcut, touch.position))
                return true;
        }
        if (Cursor.lockState != CursorLockMode.Locked &&
            (Input.GetMouseButton(0) || Input.GetMouseButtonUp(0)) &&
            RectTransformUtility.RectangleContainsScreenPoint(pauseShortcut, Input.mousePosition))
            return true;
#endif
        return false;
    }

    private void Update()
    {
        UpdateDesktopPointer();
        if (Screen.width != lastWidth || Screen.height != lastHeight || Screen.safeArea != lastSafeArea)
            UpdateLayout();

        if (PausePressedThisFrame())
        {
            if (!paused && EscapePressed() && TryLeaveStation()) return;
            if (!paused) Open();
            else if (currentPage == Page.Main) Resume();
            else ShowPage(Page.Main);
        }
    }

    private bool TryLeaveStation()
    {
        foreach (PlayerController player in FindObjectsByType<PlayerController>())
        {
            if (!player.isActiveAndEnabled || player.gameObject.scene != gameObject.scene) continue;
            if (!player.isOnTable && !player.isUsingSink && !player.onEquipment) continue;

            blockedThroughFrame = Time.frameCount;
            EndDesktopPointer();
            foreach (HoldButton hold in FindObjectsByType<HoldButton>())
                if (hold != null) hold.CancelHold();
            foreach (ChemistryHUD hud in FindObjectsByType<ChemistryHUD>())
                if (hud != null) hud.ReleaseAmountFocusForPause();
            player.ExitInteraction();
            return true;
        }
        return false;
    }

    private void LateUpdate()
    {
        if (gameplayHud == null) gameplayHud = FindAnyObjectByType<ChemistryHUD>();
        if (!paused) PositionPauseShortcut();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            EndDesktopPointer();
            SaveVolumeSettings();
        }
    }

    private void OnApplicationPause(bool isSuspended)
    {
        if (isSuspended) SaveVolumeSettings();
    }

    public void Open()
    {
        if (paused || !isActiveAndEnabled || instance != this) return;

        // Tab is a temporary cursor-release aid, not the mode to restore
        // when the actual pause menu closes.
        EndDesktopPointer();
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
        PositionPauseShortcut();
    }

    private void ReleasePause(bool restoreCursor)
    {
        if (!paused) return;
        SaveVolumeSettings();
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
#if ENABLE_INPUT_SYSTEM && ENABLE_LEGACY_INPUT_MANAGER
        // Both backends are enabled in this project. Preserve an existing
        // working module (and its team's custom UI bindings).
        foreach (BaseInputModule module in system.GetComponents<BaseInputModule>())
            if (module.isActiveAndEnabled) return;
#endif
        ChemistryHUD.FixEventSystemModule(system.gameObject);
    }

    private void ShowPage(Page page)
    {
        if (currentPage == Page.Settings && page != Page.Settings)
            SaveVolumeSettings();

        if (page == Page.Settings)
            RefreshVolumeSliders();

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
            confirmButtonText.text = title ? "Return to title" : QuitLabel;
        }
        Selectable focus = page == Page.Main ? (Selectable)resumeButton :
            page == Page.Settings ? (Selectable)musicSlider : confirmBackButton;
        if (EventSystem.current != null && focus != null)
            EventSystem.current.SetSelectedGameObject(focus.gameObject);
    }

    private static string QuitLabel => Application.isMobilePlatform ? "Quit game" : "Quit to desktop";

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
        Button settingsButton = MenuButton(mainPage.transform, "Settings", 25, Neutral, Color.white, () => ShowPage(Page.Settings));
        Button titleButton = MenuButton(mainPage.transform, "Return to title", -46, Neutral, Color.white, () => ShowPage(Page.ConfirmTitle));
        Button quitButton = MenuButton(mainPage.transform, QuitLabel, -117, Danger, Color.white, () => ShowPage(Page.ConfirmQuit));
        SetVerticalNavigation(resumeButton, quitButton, settingsButton);
        SetVerticalNavigation(settingsButton, resumeButton, titleButton);
        SetVerticalNavigation(titleButton, settingsButton, quitButton);
        SetVerticalNavigation(quitButton, titleButton, resumeButton);
        quitButtonText = quitButton.GetComponentInChildren<Text>();
        menuHint = Label(mainPage.transform, "ESC  /  START  •  RESUME", 13, Muted, new Vector2(0, -207), new Vector2(390, 26));

        settingsPage = Stretch(card, "SettingsPage").gameObject;
        Label(settingsPage.transform, "SETTINGS", 35, Color.white, new Vector2(0, 178), new Vector2(390, 54));
        musicSlider = VolumeSlider(settingsPage.transform, "Music", 76, out musicPercent);
        sfxSlider = VolumeSlider(settingsPage.transform, "Sound effects", -27, out sfxPercent);
        musicSlider.onValueChanged.AddListener(value => SetVolume(value, musicPercent, true));
        sfxSlider.onValueChanged.AddListener(value => SetVolume(value, sfxPercent, false));

        settingsBackButton = MenuButton(settingsPage.transform, "Back", -151, Neutral, Color.white, () => ShowPage(Page.Main));
        SetVerticalNavigation(musicSlider, settingsBackButton, sfxSlider);
        SetVerticalNavigation(sfxSlider, musicSlider, settingsBackButton);
        SetVerticalNavigation(settingsBackButton, sfxSlider, musicSlider);

        confirmPage = Stretch(card, "ConfirmPage").gameObject;
        confirmTitle = Label(confirmPage.transform, "", 31, Color.white, new Vector2(0, 178), new Vector2(390, 54));
        confirmText = Label(confirmPage.transform, "", 21, Muted, new Vector2(0, 58), new Vector2(350, 98));
        confirmBackButton = MenuButton(confirmPage.transform, "Cancel", -65, Neutral, Color.white, () => ShowPage(Page.Main));
        Button confirm = MenuButton(confirmPage.transform, "Leave", -136, Danger, Color.white, ConfirmExit);
        SetVerticalNavigation(confirmBackButton, confirm, confirm);
        SetVerticalNavigation(confirm, confirmBackButton, confirmBackButton);
        confirmButtonText = confirm.GetComponentInChildren<Text>();

        // Small, icon-only shortcut at the top-left safe-area corner.
        // Draw the two bars as UI Images, not text/font-dependent glyphs.
        Button shortcut = MakeButton(menuCanvas.transform, "PauseShortcut", null, 0,
            Neutral, Color.white, new Vector2(40, 40), Open);
        pauseShortcut = shortcut.GetComponent<RectTransform>();
        pauseShortcut.pivot = new Vector2(0f, 1f);
        Navigation nav = shortcut.navigation;
        nav.mode = Navigation.Mode.None;
        shortcut.navigation = nav;

        BuildPauseBar("PauseBarLeft", -5f);
        BuildPauseBar("PauseBarRight", 5f);
        overlay.SetActive(false);
    }

    private void BuildPauseBar(string name, float x)
    {
        RectTransform rect = MakeRect(pauseShortcut, name, new Vector2(x, 0), new Vector2(5, 19));
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = ChemistryHUD.RoundedSprite(2);
        image.type = Image.Type.Sliced;
        image.color = Color.white;
        image.raycastTarget = false;
    }

    private void RefreshVolumeSliders()
    {
        // Display the stored, effective volume without invoking change callbacks.
        float music = Mathf.RoundToInt(AudioManager.GetMusicVolume() * 100f);
        float sfx = Mathf.RoundToInt(AudioManager.GetSfxVolume() * 100f);
        musicSlider.SetValueWithoutNotify(music);
        sfxSlider.SetValueWithoutNotify(sfx);
        musicPercent.text = Mathf.RoundToInt(music) + "%";
        sfxPercent.text = Mathf.RoundToInt(sfx) + "%";
    }

    private void SetVolume(float value, Text percentage, bool isMusic)
    {
        percentage.text = Mathf.RoundToInt(value) + "%";
        if (isMusic) AudioManager.SetMusicVolume(value / 100f);
        else AudioManager.SetSfxVolume(value / 100f);
        volumeSettingsDirty = true;
    }

    private void SaveVolumeSettings()
    {
        if (!volumeSettingsDirty) return;
        PlayerPrefs.Save();
        volumeSettingsDirty = false;
    }

    private Slider VolumeSlider(Transform parent, string title, float y, out Text percentage)
    {
        Text label = Label(parent, title, 20, Color.white, new Vector2(-41, y + 34), new Vector2(260, 30));
        label.alignment = TextAnchor.MiddleLeft;
        percentage = Label(parent, "100%", 20, Accent, new Vector2(134, y), new Vector2(74, 36));
        percentage.alignment = TextAnchor.MiddleRight;

        // A full-height transparent hit area makes both dragging and touch easy.
        RectTransform root = MakeRect(parent, title + "Slider", new Vector2(-41, y), new Vector2(260, 38));
        Image hitArea = root.gameObject.AddComponent<Image>();
        hitArea.color = Color.clear;
        Slider slider = root.gameObject.AddComponent<Slider>();
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.wholeNumbers = true;

        RectTransform track = MakeRect(root, "Track", Vector2.zero, new Vector2(260, 14));
        Image trackImage = track.gameObject.AddComponent<Image>();
        trackImage.sprite = ChemistryHUD.RoundedSprite(7);
        trackImage.type = Image.Type.Sliced;
        trackImage.color = Neutral;
        trackImage.raycastTarget = false;

        RectTransform fillArea = Stretch(track, "FillArea");
        fillArea.offsetMin = new Vector2(11, 0);
        fillArea.offsetMax = new Vector2(-11, 0);
        RectTransform fill = Stretch(fillArea, "Fill");
        Image fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = Accent;
        fillImage.raycastTarget = false;

        RectTransform handleArea = Stretch(root, "HandleArea");
        handleArea.offsetMin = new Vector2(11, 0);
        handleArea.offsetMax = new Vector2(-11, 0);
        RectTransform handle = MakeRect(handleArea, "Handle", Vector2.zero, new Vector2(22, 26));
        // Slider drives the handle's anchors; keep its vertical stretch inset.
        handle.anchorMin = new Vector2(.5f, 0f);
        handle.anchorMax = new Vector2(.5f, 1f);
        handle.sizeDelta = new Vector2(22, -12);
        Image handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.sprite = ChemistryHUD.RoundedSprite(11);
        handleImage.type = Image.Type.Sliced;

        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        ColorBlock colors = slider.colors;
        colors.normalColor = Accent;
        colors.highlightedColor = Color.Lerp(Accent, Color.white, .38f);
        colors.selectedColor = Color.white;
        colors.pressedColor = Color.Lerp(Accent, Color.black, .18f);
        colors.fadeDuration = .08f;
        slider.colors = colors;
        slider.SetValueWithoutNotify(100f);
        return slider;
    }

    private static void SetVerticalNavigation(Selectable control, Selectable up, Selectable down)
    {
        Navigation navigation = control.navigation;
        navigation.mode = Navigation.Mode.Explicit;
        navigation.selectOnUp = up;
        navigation.selectOnDown = down;
        control.navigation = navigation;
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
        pauseShortcut.anchorMin = pauseShortcut.anchorMax = new Vector2(min.x, max.y);
        Canvas.ForceUpdateCanvases();
        // Use the canvas's size, not the inactive panel's cached layout.
        Vector2 canvasSize = ((RectTransform)menuCanvas.transform).rect.size;
        Vector2 safeSize = Vector2.Scale(canvasSize, max - min);
        float fit = Mathf.Clamp01(Mathf.Min(safeSize.x / 460f, safeSize.y / 526f));
        card.localScale = Vector3.one * Mathf.Max(.01f, fit);
        PositionPauseShortcut();
    }

    private void PositionPauseShortcut()
    {
        if (menuCanvas == null || pauseShortcut == null) return;
        touchLayout = Application.isMobilePlatform || (gameplayHud != null && gameplayHud.UsesTouchLayout);
#if ENABLE_INPUT_SYSTEM
        if (gameplayHud == null && Touchscreen.current != null) touchLayout = true;
#endif
        float side = touchLayout ? 48f : 40f;
        pauseShortcut.sizeDelta = new Vector2(side, side);
        pauseShortcut.anchoredPosition = new Vector2(12f, -12f);
        menuHint.gameObject.SetActive(!touchLayout);
        quitButtonText.text = QuitLabel;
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
        if (!string.IsNullOrEmpty(label))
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

