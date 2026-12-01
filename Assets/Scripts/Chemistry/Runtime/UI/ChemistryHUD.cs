using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

// NOTE: if the compiler cannot find InventoryManager / PlayerInteract /
// PlayerController / PickupItem / BottleController / BeakerController /
// PipetController / AudioManager / SubstanceData, those team scripts live
// in a namespace. Open them, look at their "namespace ..." lines, and add
// matching "using ...;" lines below this one.

/// The gameplay HUD for the chemistry game - PC AND touch.
/// ----------------------------------------------------------------------------
/// FILE MAP (every region below is collapsible in your IDE):
///   Settings (inspector)    : the tunable fields, grouped by header
///   UI references           : what the HUD owns in the scene (canvas, slots...)
///   Team links              : InventoryManager / PlayerInteract / etc, auto-found
///   Runtime state           : timers, fade values, cached reflection fields
///   Lifecycle               : Awake (duplicate guard) -> Start -> Update order
///   Reading the team's state: inventory slots, equipped item, beaker/pipet ml
///   Per-frame updates       : UpdateSlots/Card/Indicator/Drop/Side/Toast...
///   Direct input            : one route for PC + mobile - Unity Button
///                             onClick (EventSystem auto-created if missing)
///                             plus a world-tap watcher for bottles/rack items
///   Table panel              : the extract-liquid UI at the lab table -
///                             select bottle, SUCK / BƠM + ml stepper,
///                             pipet / beaker readout
///   Actions                 : equip / drop / arrow-switch / sound wrapper
///   Building the UI         : BuildUiNow + one Build* method per UI part
///   Small helpers           : MakeText, safe-area, sprite application
///   Custom sprites          : optional overrides from Resources
///   Generated sprites       : rounded rects, circles, glow, arrows (no assets)
///
/// QUICK ANSWERS:
///   How do I add it to a scene?     "Chemistry > HUD > Add HUD To Current Scene"
///                                    (or add the component, then its context
///                                    menu "Build UI"; details: region Building)
///   Buttons do nothing when tapped?  The HUD creates a missing
///                                    EventSystem at runtime (Input System UI
///                                    module or the legacy one). Buttons are
///                                    ordinary Unity Buttons - one input route
///                                    for PC and mobile alike.
///   Which parts appear where?       slots = bottom center; name card = top
///                                    center; indicator = screen center; toast
///                                    = below the card; DROP = bottom right
///                                    (touch); key hints = bottom left (PC);
///                                    side arrows = screen edges (lab table,
///                                    auto-hide at dead ends); table panel =
///                                    bottom right at the lab table (bottle
///                                    selection + extract/pour UI).
///   How is the team's code used?    read-only reflection for their private
///                                    fields, public methods for actions -
///                                    their scripts are never modified.
///   What if I see it twice?         Duplicate guard in Lifecycle: extra
///                                    copies disable themselves in Awake.
///   Reactions toast how?            Hooks their beaker's log line, looks up
///                                    the equation in their ReactionDatabase.
///

[AddComponentMenu("Chemistry/Chemistry HUD")]
[DisallowMultipleComponent]
public class ChemistryHUD : MonoBehaviour
{
    /// How the HUD decides between the PC layout (LMB keycap, key hints)
    /// and the touch layout (PICK UP badge, DROP button).
    public enum UiDeviceMode
    {
        Auto = 0,
        ForcePc = 1,
        ForceTouch = 2
    }

    [Header("Tuning")]
    [Tooltip("Seconds the item name card stays on screen before sliding away.")]
    public float cardHoldTime = 3.5f;
    [Tooltip("Show the key hints line in the bottom-left corner (PC only).")]
    public bool showKeyHints = true;
    [Tooltip("Accent color: selected slot, name card formula, PICK UP badge, reaction toast.")]
    public Color accentColor = new Color(0.30f, 0.88f, 0.80f);
    [Tooltip("Color of the DROP ITEM button.")]
    public Color dangerColor = new Color(0.92f, 0.32f, 0.24f);
    [Tooltip("Auto detects touch at runtime (editor preview note: a Windows machine with a touchscreen reports touch, so the editor can show the mobile layout there). Force PC / Force Touch override it so you can preview and test both layouts on any machine.")]
    public UiDeviceMode deviceMode = UiDeviceMode.Auto;

    [Header("Old UI Replacement")]
    [Tooltip("Hide the old inventory elements referenced by the team's InventoryManager (the 3 slot icon images and the name text). Runtime only - nothing is changed in the scene or their scripts.")]
    public bool hideLegacyInventoryUi = true;
    [Tooltip("Drag any other old UI objects here to hide them: the white slot boxes, the old name banner, the old hint box, ... Only needed for parts NOT wired into InventoryManager.")]
    public GameObject[] legacyUiToHide;

    [Tooltip("Sorting order of the HUD canvas. 500 keeps the HUD ABOVE the team's windows (their canvas is 400) so our panel and arrows receive the mouse. Below 400 their SuckFromBottleUI raycaster eats every click - that was the dead-buttons bug.")]
    public int canvasSortOrder = 500;

    [Header("Custom Sprites (optional)")]
    [Tooltip("Drag sprites here to replace the generated ones. Anything left empty falls back to the built-in generated shape. Sprites can ALSO be auto-loaded from a Resources folder - see the tooltip on loadSpritesFromResources.")]
    [SerializeField] private Sprite slotSprite;
    [Tooltip("Background of the 3 inventory slots. Use a 9-sliced sprite (Sprite Editor > 9-slicing) so it stretches cleanly. Leave empty for the built-in rounded square. Tinted white/gray while empty, accent color while selected.")]
    [SerializeField] private Sprite slotFillSprite;
    [Tooltip("The LMB keycap shown at screen center on PC. Leave empty for the built-in rounded keycap.")]
    [SerializeField] private Sprite keycapSprite;
    [Tooltip("The PICK UP badge shown at screen center on touch devices. Leave empty for the built-in rounded badge.")]
    [SerializeField] private Sprite pickupBadgeSprite;
    [Tooltip("Size of the side arrow buttons (small - they were complained about).")]
    [SerializeField] private float arrowButtonSize = 44f;

    [Header("Condition buttons (heat / electrolysis / stir)")]
    [Tooltip("ConditionController/HeatLamp/StirStick are found automatically; the buttons toggle their public methods. Shown only where the beaker is (beaker table view).")]
    [SerializeField] private bool showConditionButtons = true;
    [Tooltip("ConditionController/HeatLamp/StirStick are found automatically; the buttons toggle their public methods. Shown at the lab table AND the display rack.")]
    [SerializeField] private float conditionButtonSize = 64f;
    [Tooltip("Icon for the HEAT button. Leave empty for the built-in flame icon. Can be set to any image.")]
    [SerializeField] private Sprite heatSprite;
    [Tooltip("Icon for the ELECTROLYSIS button. Leave empty for the built-in bolt icon.")]
    [SerializeField] private Sprite electrolysisSprite;
    [Tooltip("Icon for the STIR button. Leave empty for the built-in swirl icon.")]
    [SerializeField] private Sprite stirSprite;
    [SerializeField] private RectTransform conditionPanelRect;   // the condition button row
    [Tooltip("The DROP ITEM button (touch devices only). Leave empty for the built-in rounded button.")]
    [SerializeField] private Sprite dropButtonSprite;
    [Tooltip("Background of the item name card at the top. Use a 9-sliced sprite. Leave empty for the built-in rounded panel.")]
    [SerializeField] private Sprite cardSprite;
    [Tooltip("Soft glow behind the selected inventory slot. Leave empty for the built-in radial glow. NOTE: this one is recolored to the accent color every frame, so use a WHITE sprite or it will tint wrong.")]
    [SerializeField] private Sprite glowSprite;
    [Tooltip("LEFT side-switch arrow image (lab-table view). Drop your own sprite here; the built-in chevron is used while empty.")]
    [SerializeField] private Sprite arrowSpriteLeft;
    [Tooltip("RIGHT side-switch arrow image (lab-table view). Drop your own sprite here; the built-in chevron is used while empty.")]
    [SerializeField] private Sprite arrowSpriteRight;
    [Tooltip("Auto-load the sprites above from 'Assets/Resources/ChemistryHUD/' by file name: Slot.png, SlotFill.png, Keycap.png, PickupBadge.png, DropButton.png, Card.png, Glow.png, ArrowLeft.png, ArrowRight.png. Only fills fields that are empty; sprites dragged into the inspector always win.")]
    [SerializeField] private bool loadSpritesFromResources = true;

    [Header("Team Code Integration")]
    [Tooltip("Play the team's AudioManager sounds: a chime when an item enters a slot, a click when equipping/dropping, a mix sound when a reaction fires. Skipped silently when the scene has no AudioManager.")]
    public bool playSounds = true;
    [Tooltip("Show the reaction toast at the top whenever the team's BeakerController runs a reaction (it hooks the log line their beaker prints).")]
    public bool showReactionToast = true;
    [Tooltip("LEGACY: hide the main HUD while at the lab table. OFF now - the table work itself (pipet pickup, bottle selection) needs the inventory visible. Their table UI still owns the screen; this HUD's parts sit at the screen edges and coexist fine.")]
    public bool hideAtLabTable = false;
    [Tooltip("The PC key hints line in the bottom-left corner. The HUD cannot read your Input System bindings, so edit this text to match them. Ignored on touch devices.")]
    public string pcKeyHints = "LMB  Pick up      1 / 2 / 3  Equip      Q  Drop";
    [Tooltip("Show the two on-screen side arrows while the player sits at the lab table. They switch between the team's table cameras and the display rack by calling the team's public SwitchToCam... methods, so the team's own OnScreenLeft / OnScreenRight bindings are never touched. If the team already added their own on-screen buttons for this, untick it.")]
    public bool showSideButtons = true;

    #region UI references (scene objects the HUD owns)
    // Built by "Chemistry > HUD > Add HUD To Current Scene" (or the Build UI
    // context menu / runtime fallback). Everything below is REAL scene
    // objects under a HUDCanvas child of this object: move them in the
    // scene view and the layout saves with the scene. Unity cannot save the
    // built-in font or the generated sprites into scene files, so the
    // editor may show empty boxes after a project reload until Play - the
    // HUD re-applies them automatically (RefreshBuiltVisuals).

    [SerializeField] private Canvas canvas;
    [SerializeField] private RectTransform root;
    [SerializeField] private CanvasGroup rootGroup;

    /// One row per inventory slot; all references point at real scene objects.
    [System.Serializable]
    public class SlotUi
    {
        public RectTransform rect;
        public CanvasGroup group;
        public Button button;
        public Image frame;
        public Image fill;
        public Image glow;
        public Image icon;
        public Text number;
    }
    [SerializeField] private List<SlotUi> slots = new List<SlotUi>();

    [SerializeField] private RectTransform cardRect;
    [SerializeField] private CanvasGroup cardGroup;
    [SerializeField] private Image cardBg;
    [SerializeField] private Image cardBar;
    [SerializeField] private Text cardName;
    [SerializeField] private Text cardFormula;
    [SerializeField] private Image cardSwatch;

    [SerializeField] private RectTransform indicatorRect;
    [SerializeField] private CanvasGroup indicatorGroup;
    [SerializeField] private Text indicatorName;
    [SerializeField] private Image keycapImage;     // PC "LMB" keycap
    [SerializeField] private Image badgeImage;      // touch "PICK UP" badge
    [SerializeField] private Text indicatorInfo;    // inspect line: bottle / beaker / pipet ml

    [SerializeField] private RectTransform dropRect;
    [SerializeField] private CanvasGroup dropGroup;
    [SerializeField] private Image dropImage;

    [SerializeField] private Text hintText;

    [SerializeField] private CanvasGroup toastGroup;
    [SerializeField] private Image toastBg;
    [SerializeField] private Text toastText;

    [SerializeField] private CanvasGroup mainGroup;    // main HUD layer, fades out in table mode
    [SerializeField] private RectTransform arrowLeftRect;

    // ----- table panel (extract-liquid UI) -----
    [SerializeField] private CanvasGroup tableGroup;      // the whole panel
    [SerializeField] private RectTransform tablePanelRect;

    [Tooltip("The ONE ml field above the HÚT / BƠM buttons - the player TYPES the number here.")]
    [SerializeField] private InputField amountInput;   // shared manual ml entry
    [Tooltip("Width of the ml input bar (user's sketch proportions).")]
    [SerializeField] private float inputBarWidth = 300f;
    [Tooltip("Height of the ml input bar.")]
    [SerializeField] private float inputBarHeight = 54f;
    [Tooltip("Size of each HÚT / BƠM action button (square). DEFAULT SMALL: the big squares were complained about.")]
    [SerializeField] private float actionButtonSize = 76f;
    [Tooltip("Gap between the HÚT and BƠM buttons.")]
    [SerializeField] private float actionButtonGap = 12f;
    [SerializeField] private Image suckButtonImage;     // the HÚT button's Image (swap its sprite here)
    [SerializeField] private Image pourButtonImage;     // the BƠM button's Image (swap its sprite here)
    [SerializeField] private RectTransform suckRect;       // HÚT button
    [SerializeField] private RectTransform pourRect;      // BƠM button
    [SerializeField] private RectTransform pickupPopupRect;   // the confirm popup card
    [SerializeField] private CanvasGroup popupGroup;          // its fade
    [SerializeField] private Text popupTitle;                 // its item name line
    [SerializeField] private RectTransform pickupConfirmRect;  // NHẶT
    [SerializeField] private RectTransform pickupCancelRect;   // BỎ QUA
    [SerializeField] private RectTransform arrowRightRect;
    [SerializeField] private Image arrowLeftImage;
    [SerializeField] private Image arrowRightImage;

    /// True when the UI hierarchy exists (menu-built, prefab, or built at
    /// runtime). False = the component is alone and will build on Play.
    public bool IsBuilt { get { return canvas != null; } }
    #endregion

    #region Team links (their systems, found at runtime)

    // Team systems, auto-found. Only their public API is called.
    private InventoryManager inventory;
    private GameManager gameManager;   // hides their 3 lab windows (below)
    private PlayerInteract interact;
    private PlayerController player;
    private AudioManager audio;
    private SelectBottle selectBottle;     // their selection script (ANY version)
    private PipetController pipet;
    private BeakerController beaker;
    // Both panel steppers START from the team's own PipetController.
    // defaultSuckAmount (public field): the amount THEIR input UI uses
    // when the player enters nothing - our buttons agree with their flow
    // from the first tap instead of imposing our own 5ml default.
    private Component inspectComponent;
    private Component hoverOutlined;
    private float pourAmountMl = -1f;      // set from their defaultSuckAmount on first use
    private float suckAmountMl = -1f;      // set from their defaultSuckAmount on first use

    // SelectBottle bridge: their script exists in two versions in the wild -
    // old (private bottleController field only) and new (public
    // SelectedBottle property + Select() method). The panel works with BOTH:
    // reflection picks whichever API is actually compiled in the project,
    // and when neither is there (or the component is absent entirely) the
    // HUD owns the selection and paints the outline itself.
    private MethodInfo mSelectBottle;        // their public Select(BottleController), when it exists
    private FieldInfo fSelectedBottle;       // old: private bottleController
    private bool bottleBridgeCached;
    private BottleController hudSelection;   // HUD-owned selection fallback
    private BottleController outlinedBottle; // outline painted by the HUD
    private bool dormant;   // scene has no gameplay (a menu): stay invisible

    // Read-only reflection into the team's private state.
    private FieldInfo fInventory;          // InventoryManager.inventory
    private FieldInfo fEquipped;           // InventoryManager.currentEquippedItem
    private FieldInfo fBeakerVolume;       // BeakerController.currentVolumeMl
    private FieldInfo fBeakerVolumes;      // BeakerController.substanceVolumes (reaction lookup)
    private FieldInfo fBeakerCondition;    // BeakerController.currentCondition
    private FieldInfo fPipetSubstance;     // PipetController.heldSubstance
    private FieldInfo fPipetVolume;        // PipetController.heldVolumeMl
    private FieldInfo fOnCam1;             // PlayerController.onCam1 (side arrows)
    private FieldInfo fOnCam2;             // PlayerController.onCam2 (side arrows)
    private FieldInfo fOnDisplay;          // PlayerController.onDisplay (side arrows)
    private bool reflectionWarned;
    #endregion

    #region Runtime state

    private Font uiFont;
    private float cardTimer;
    private bool cardOpen;
    private PickupItem cardItem;
    private float cardRestY;   // the card's open position Y, as placed in the scene
    private float dropRestY;   // the drop button's shown position Y, as placed in the scene
    private float indicatorAlpha;
    private float dropAlpha;
    private string lastHint;
    private float toastTimer;
    private Camera viewCam;
    private float nextScan;
    private int lastScreenWidth;
    private int lastScreenHeight;
    private bool soundWarned;
    private bool legacyHidden;
    private readonly Sprite[] lastIcon = new Sprite[3];
    private readonly float[] flash = new float[3];

    // Touch or PC? Auto uses Unity's platform + touch detection; the two
    // Force modes override it (mainly to preview the other layout in the
    // editor, but they also work in a build).
    private bool IsTouchDevice
    {
        get
        {
            switch (deviceMode)
            {
                case UiDeviceMode.ForcePc: return false;
                case UiDeviceMode.ForceTouch: return true;
                default: return Application.isMobilePlatform || Input.touchSupported;
            }
        }
    }
    #endregion

    #region Lifecycle

    // If two HUDs ever land in one scene (a prefab plus a manual one, or two
    // prefab copies), only one runs. Deterministic tie-break without
    // GetInstanceID (obsolete in newer Unity: "Use GetEntityId instead"):
    // compare full hierarchy paths - every copy computes the SAME winner
    // from the same array (string comparison, independent of Awake order),
    // and every extra copy switches itself off. The UI can never appear twice.
    private void Awake()
    {
        if (!gameObject.scene.IsValid()) return;   // prefab asset preview, not a scene

        ChemistryHUD[] all = FindObjectsByType<ChemistryHUD>(FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        ChemistryHUD winner = null;
        string winnerPath = null;
        foreach (ChemistryHUD hud in all)
        {
            if (hud == null || hud.gameObject.scene != gameObject.scene) continue;
            string path = GetHierarchyPath(hud.transform);
            if (winner == null || string.Compare(path, winnerPath, StringComparison.Ordinal) < 0)
            {
                winner = hud;
                winnerPath = path;
            }
        }

        if (winner != this)
        {
            Debug.LogWarning("[ChemistryHUD] Second HUD on '" + gameObject.name +
                "' - disabling it so the UI does not appear twice. Delete the extra " +
                "ChemistryHUD object from the scene to silence this.");
            enabled = false;                       // this component never builds or runs
            if (canvas != null) canvas.gameObject.SetActive(false);
        }
    }

    // Stable, scene-local identity for the duplicate guard: the full path
    // from the scene root (e.g. "LabMap/ChemistryHUD"). Two HUDs under the
    // same parent always get distinct paths, and the same object always
    // gets the same string, so the winner is deterministic. Unlike
    // GetInstanceID this cannot go obsolete, and it stays readable in the
    // Console when a warning names the losing copy.
    private static string GetHierarchyPath(Transform t)
    {
        string path = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }

private void Start()
{
    if (canvas == null) BuildUiNow();
    RefreshBuiltVisuals();
    WireAllButtons();          // re-attach every onClick (lost on scene reload)
    CaptureRestPositions();
    ApplySafeArea();
    lastScreenWidth = Screen.width;
    lastScreenHeight = Screen.height;
}

    private void Update()
    {
        if (canvas == null) return;

        if (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight)
        {
            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            ApplySafeArea();
        }

        FindTeam();

        // Visibility layers:
        // - dormant (a menu scene without gameplay): the WHOLE HUD fades out.
        // - lab-table camera mode: the MAIN HUD fades out (their own table UI
        //   owns the screen there) but the side arrows fade IN, the inventory
        //   stays clickable, and the reaction toast stays on screen.
        // The inventory (slots + card) now stays ON at the table: the table
        // work itself needs it (see the pipet/bottle flow in the panel).
        bool onTable = player != null && player.isOnTable;
        bool mainHidden = dormant;   // hideAtLabTable kept only as an inspector option for teams who want the old behavior
        bool rootHidden = mainGroup != null ? dormant : mainHidden;

        rootGroup.alpha = Mathf.MoveTowards(rootGroup.alpha, rootHidden ? 0f : 1f, Time.unscaledDeltaTime * 8f);
        rootGroup.interactable = !rootHidden;
        rootGroup.blocksRaycasts = !rootHidden;

        if (mainGroup != null)
        {
            mainGroup.alpha = Mathf.MoveTowards(mainGroup.alpha, mainHidden ? 0f : 1f, Time.unscaledDeltaTime * 8f);
            mainGroup.interactable = !mainHidden;
            mainGroup.blocksRaycasts = !mainHidden;
        }

        // Which camera is the player on? (needed by both the arrows and
        // the panel logic below.)
        bool? cam1 = null, cam2 = null, display = null;
        ReadCamState(ref cam1, ref cam2, ref display);

        UpdateSideButtons(showSideButtons && onTable && !dormant,
            CanMoveLeft(cam1, cam2, display), CanMoveRight(cam1, cam2, display));

        bool atRack = player != null && player.isOnDisplayRackSide;
        // Show the extract/dispense panel at the display rack and table 1.
        UpdateTablePanel(onTable && !dormant && cam2 != true);
        // condition buttons where the BEAKER is: any table seat except the
        // display rack (bottom-left corner, opposite the extract widget)
        UpdateConditionPanel(onTable && !dormant && !atRack, stirOnly: cam1 == true);

        if (player != null && !player.isOnTable && !player.isOnDisplayRackSide)
        {
            hudSelection = null;
            OutlineBottle(outlinedBottle, false);
        }

        UpdateToast();   // ticks even in table mode: reactions happen there

        UpdateBracketOutline();   // the fallback outline follows its target every frame

        ProcessDirectInput();   // world taps + EventSystem check (backend-safe)

        DriveAmountFieldTyping();   // the amount field's keyboard, fed by hand

        UpdateSlots();
        UpdateCard();
        UpdateIndicator();
        UpdateDropButton();
        UpdateHints();
    }

    private void FindTeam()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 0.5f;

        if (inventory == null) inventory = FindAnyObjectByType<InventoryManager>();
        if (interact == null) interact = FindAnyObjectByType<PlayerInteract>();
        HideTeamLabWindows();
        if (player == null) player = FindAnyObjectByType<PlayerController>();
        if (inventory != null) HideLegacyUi();
        if (audio == null) audio = FindAnyObjectByType<AudioManager>();
        if (selectBottle == null) selectBottle = FindAnyObjectByType<SelectBottle>();
        if (pipet == null) pipet = FindAnyObjectByType<PipetController>();
        if (beaker == null) beaker = FindAnyObjectByType<BeakerController>();

        // Dormant while this scene has no gameplay at all (a menu): no
        // inventory manager, no interact, nothing to pick up. Wakes by
        // itself the moment any of them appears.
        dormant = inventory == null && interact == null &&
            FindAnyObjectByType<PickupItem>() == null;

    }

    // Their GameManager owns three fullscreen lab windows
    // (SuckFromBottleUI / DispenseFromPipetUI / ControlUI, public fields).
    // Our table panel replaces all three: hide them for good (runtime only,
    // their scene objects untouched). Idempotent; retried by FindTeam until
    // the manager appears (scene load order).
    private bool teamWindowsHidden;
    private void HideTeamLabWindows()
    {
        if (teamWindowsHidden) return;
        if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();
        if (gameManager == null) return;
        teamWindowsHidden = true;
        HideOneTeamWindow(gameManager.SuckFromBottleUI);
        HideOneTeamWindow(gameManager.DispenseFromPipetUI);
        HideOneTeamWindow(gameManager.ControlUI);
        Debug.Log("[ChemistryHUD] Team lab windows hidden - the HUD table panel replaces them.");
    }
    private static void HideOneTeamWindow(GameObject window)
    {
        if (window == null) return;
        window.SetActive(false);
        // A window parented off in their scene keeps coming back when their
        // code calls SetActive(true): make its CanvasGroup (if any) ignore
        // raycasts forever, so even if it shows, clicks pass through.
        CanvasGroup cg = window.GetComponent<CanvasGroup>();
        if (cg == null) cg = window.AddComponent<CanvasGroup>();
        cg.blocksRaycasts = false;
        cg.interactable = false;
    }

    // Reaction toast: their BeakerController has no event, but it prints a
    // fixed log line the moment a reaction starts. Listening to the log is
    // the only way to hook it without modifying their script. (If they ever
    // reword that log line, update the string in OnLogMessage to match.)
    private void OnEnable() { Application.logMessageReceived += OnLogMessage; }
    private void OnDisable() { Application.logMessageReceived -= OnLogMessage; }

    private void OnLogMessage(string condition, string stackTrace, LogType type)
    {
        if (!showReactionToast || type != LogType.Log || string.IsNullOrEmpty(condition)) return;
        if (!condition.Contains("Phản ứng đang xảy ra")) return;   // their beaker's log text
        ShowReactionToast();
    }

    // Replaces the old inventory UI at runtime: the icons and the name text
    // the team wired into their InventoryManager are simply deactivated, and
    // anything dragged into legacyUiToHide goes with them. Runtime only -
    // their scene objects and scripts are never modified, and disabling the
    // icons for good is safe because this HUD renders its own slot icons
    // straight from each PickupItem's itemIcon sprite.
    private void HideLegacyUi()
    {
        if (legacyHidden) return;
        legacyHidden = true;

        if (hideLegacyInventoryUi && inventory != null)
        {
            if (inventory.slotIcons != null)
            {
                foreach (Image img in inventory.slotIcons)
                    if (img != null) img.gameObject.SetActive(false);
            }
            if (inventory.itemNameText != null)
                inventory.itemNameText.gameObject.SetActive(false);
        }

        if (legacyUiToHide != null)
        {
            foreach (GameObject go in legacyUiToHide)
                if (go != null) go.SetActive(false);
        }

        Debug.Log("[ChemistryHUD] Old inventory UI hidden (runtime only). " +
            "If any old boxes are still on screen, drag them into " +
            "'Legacy Ui To Hide' on the ChemistryHUD component.");
    }
    #endregion

    #region Reading the team's state

    // 'inventory' and 'currentEquippedItem' are still private on their
    // InventoryManager, so those two go through reflection;
    // 'currentEquippedIndex' is public in their newest version and is read
    // directly (see EquippedIndex).
    private void CacheReflection()
    {
        if (fInventory != null) return;
        Type t = typeof(InventoryManager);
        fInventory = t.GetField("inventory", BindingFlags.Instance | BindingFlags.NonPublic);
        fEquipped = t.GetField("currentEquippedItem", BindingFlags.Instance | BindingFlags.NonPublic);
        if ((fInventory == null || fEquipped == null) && !reflectionWarned)
        {
            reflectionWarned = true;
            Debug.LogWarning("[ChemistryHUD] Could not read InventoryManager's private slot fields " +
                "(renamed?). Equip/drop buttons still work, but the HUD cannot show what you carry.");
        }
    }

    private PickupItem[] InventorySlots()
    {
        if (inventory == null || fInventory == null) return null;
        return fInventory.GetValue(inventory) as PickupItem[];
    }

    private PickupItem Equipped()
    {
        if (inventory == null || fEquipped == null) return null;
        return fEquipped.GetValue(inventory) as PickupItem;
    }

    // Public on their newest InventoryManager: read directly, no reflection.
    private int EquippedIndex()
    {
        return inventory != null ? inventory.currentEquippedIndex : -1;
    }

    // The substance inside a carried bottle: gives the display name, the
    // formula and the color for the name card. Tools (pipet, beaker) return
    // null and simply show their item name.
    private SubstanceData SubstanceOf(PickupItem item)
    {
        BottleController bottle = item != null ? item.GetComponent<BottleController>() : null;
        return bottle != null ? bottle.Substance : null;
    }
    #endregion

    #region Per-frame updates

    private void UpdateSlots()
    {
        CacheReflection();
        PickupItem[] inv = InventorySlots();
        PickupItem equipped = Equipped();
        int equippedIndex = EquippedIndex();

        for (int i = 0; i < slots.Count && i < lastIcon.Length; i++)
        {
            SlotUi s = slots[i];
            if (s == null || s.icon == null || s.button == null) continue;   // hierarchy edited by hand

            PickupItem item = inv != null && i < inv.Length ? inv[i] : null;
            bool filled = item != null;
            bool selected = filled && equipped != null && i == equippedIndex;

            Sprite icon = filled ? item.itemIcon : null;
            if (icon != lastIcon[i])
            {
                lastIcon[i] = icon;
                s.icon.sprite = icon;
                s.icon.enabled = icon != null;
                if (icon != null)
                {
                    flash[i] = 0.6f;   // short white pop on the new item
                    PlaySound(audio.NewItemFound, "pickup");
                }
            }

            // Grayed out while empty, fully visible while filled. Custom slot
            // art is shown as drawn (no recolor); its selection reads from
            // the glow + the scale pop below.
            s.group.alpha = filled ? 1f : 0.55f;

            if (flash[i] > 0f) flash[i] -= Time.unscaledDeltaTime;

            if (slotSprite != null)
            {
                s.frame.color = Color.white;
            }
            else
            {
                Color border = selected ? accentColor : new Color(1f, 1f, 1f, filled ? 0.16f : 0.08f);
                if (flash[i] > 0f) border = Color.Lerp(border, Color.white, (flash[i] / 0.6f) * 0.8f);
                s.frame.color = border;
            }

            if (s.glow != null)
            {
                s.glow.enabled = selected;
                s.glow.color = glowSprite != null
                    ? Color.white
                    : new Color(accentColor.r, accentColor.g, accentColor.b, 0.45f);
            }

            Transform st = s.button.transform;
            Vector3 target = selected ? new Vector3(1.06f, 1.06f, 1.06f) : Vector3.one;
            st.localScale = Vector3.Lerp(st.localScale, target, Time.unscaledDeltaTime * 10f);

            if (s.number != null)
                s.number.color = selected ? accentColor : new Color(1f, 1f, 1f, filled ? 0.65f : 0.40f);
        }
    }

    private void UpdateCard()
    {
        PickupItem equipped = Equipped();

        if (equipped != cardItem)
        {
            bool hadItem = cardItem != null;
            cardItem = equipped;
            if (equipped != null)
            {
                FillCard(equipped);
                cardTimer = cardHoldTime;
                cardOpen = true;
                PlaySound(audio.PlaceItemSound, "equip");
            }
            else
            {
                cardOpen = false;
                if (hadItem) PlaySound(audio.ButtonClick, "drop");
            }
        }

        if (cardOpen)
        {
            cardTimer -= Time.unscaledDeltaTime;
            if (cardTimer <= 0f) cardOpen = false;   // slide away, screen stays clear
        }

        if (cardRect == null) return;

        // Slides between its saved open position (cardRestY) and a spot
        // fully above the screen edge. X is never written, so the card can
        // be parked anywhere horizontally by moving it in the scene.
        float targetY = cardOpen ? cardRestY : cardRect.sizeDelta.y + 26f;
        Vector2 p = cardRect.anchoredPosition;
        p.y = Mathf.Lerp(p.y, targetY, Time.unscaledDeltaTime * 10f);
        cardRect.anchoredPosition = p;
        cardGroup.alpha = Mathf.Lerp(cardGroup.alpha, cardOpen ? 1f : 0f, Time.unscaledDeltaTime * 10f);
    }

    private void FillCard(PickupItem item)
    {
        SubstanceData sub = SubstanceOf(item);
        string name = sub != null ? sub.DisplayName : item.itemName;
        string formula = sub != null ? sub.Formula : "";

        // A carried bottle also shows how much is left in it.
        BottleController bottle = item.GetComponent<BottleController>();
        if (bottle != null && bottle.CurrentVolume > 0.01f)
            formula = string.IsNullOrEmpty(formula) ? VolumeInfo(bottle.CurrentVolume)
                : formula + "   -   " + VolumeInfo(bottle.CurrentVolume);

        if (string.IsNullOrEmpty(name)) name = formula;
        if (string.IsNullOrEmpty(name)) name = "ITEM";

        bool hasFormula = !string.IsNullOrEmpty(formula);

        if (cardName != null)
        {
            cardName.text = name;
            cardName.alignment = hasFormula ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
        }
        if (cardFormula != null)
        {
            cardFormula.text = formula;
            cardFormula.gameObject.SetActive(hasFormula);
        }
        if (cardSwatch != null)
        {
            cardSwatch.gameObject.SetActive(sub != null);
            if (sub != null)
                cardSwatch.color = sub.isColorless ? new Color(0.80f, 0.88f, 0.96f) : sub.color;
        }
    }

    // The camera all screen-point raycasts go through. NEVER a stale
    // Camera.main: while the player sits at the table or the rack, the
    // team's PlayerController switches to THEIR table/rack cameras, and a
    // cached Camera.main would fire taps through the wrong one. Resolve
    // the ACTIVE camera fresh every frame instead:
    //   - while at the table/rack, the camera currently RENDERING wins
    //     (their switch methods enable one camera at a time);
    //   - walking around, the player's own camera (their PlayerController
    //     re-parents it, so any Camera.main-ish lookup is right then).
    private Camera ResolveActiveCamera()
    {
        bool seated = player != null && (player.isOnTable || player.isOnDisplayRackSide);
        if (seated)
        {
            // whichever camera actually rendered this frame is the view the
            // player is tapping in - the table cam, the rack cam, or during
            // a switch the one that just took over
            if (Camera.current != null) return Camera.current;
            Camera rendering = null;
            foreach (Camera c in Camera.allCameras)
            {
                if (c == null || !c.isActiveAndEnabled || c.targetTexture != null) continue;
                if (rendering == null || (c.depth >= rendering.depth)) rendering = c;
            }
            if (rendering != null) return rendering;
        }
        // walking (or unknown): the player's camera; their PlayerController
        // keeps it parented to the player, so fall back through
        // player.cam -> Camera.main in that order
        if (player != null)
        {
            FieldInfo fCam = typeof(PlayerController).GetField("cam",
                BindingFlags.Instance | BindingFlags.Public);
            if (fCam != null && fCam.GetValue(player) is Camera pc && pc != null) return pc;
        }
        return Camera.main;
    }

private void UpdateIndicator()
{
    viewCam = ResolveActiveCamera();
    if (viewCam == null)
    {
        indicatorAlpha = 0f;
        if (indicatorGroup != null) indicatorGroup.alpha = 0f;
        UpdateHoverOutline(null);   // NEW: no camera = nothing to highlight
        return;
    }

    float range = interact != null ? interact.interactRange : 3f;
    PickupItem target = null;
    string inspectName = null;
    string inspectInfo = null;
    inspectComponent = null;        // NEW: reset what the crosshair is on
    Ray ray = viewCam.ViewportPointToRay(new Vector2(0.5f, 0.5f));
    RaycastHit hit;
    if (Physics.Raycast(ray, out hit, range))
    {
        target = hit.collider != null ? hit.collider.GetComponent<PickupItem>() : null;
        if (target == null && hit.collider != null)
            InspectTarget(hit.collider, ref inspectName, ref inspectInfo);
    }
    if (target != null) inspectComponent = target;   // NEW: pickup items highlight too

    bool touch = IsTouchDevice;
    bool showPickup = target != null;
    bool showInspect = !showPickup && inspectName != null;
    if (indicatorName != null)
    {
        if (showPickup)
        {
            SubstanceData sub = SubstanceOf(target);
            string name = sub != null ? sub.DisplayName : target.itemName;
            BottleController bottle = target.GetComponent<BottleController>();
            if (bottle != null && bottle.CurrentVolume > 0.01f)
                name += "  -  " + VolumeInfo(bottle.CurrentVolume);
            indicatorName.text = string.IsNullOrEmpty(name) ? "Pick up" : name;
        }
        else if (showInspect)
        {
            indicatorName.text = inspectName;
        }
    }
    if (indicatorInfo != null)
        indicatorInfo.text = showInspect ? inspectInfo : "";
    if (keycapImage != null)
        keycapImage.gameObject.SetActive(showPickup && !touch);
    if (badgeImage != null)
        badgeImage.gameObject.SetActive(showPickup && touch);
    indicatorAlpha = Mathf.MoveTowards(
        indicatorAlpha, (showPickup || showInspect) ? 1f : 0f, Time.unscaledDeltaTime * 8f);
    if (indicatorGroup != null) indicatorGroup.alpha = indicatorAlpha;
    // At the table, bottles use the selection outline only.
    bool isTableBottle = player != null && player.isOnTable && inspectComponent != null
        && inspectComponent.GetComponentInParent<BottleController>() != null;
    UpdateHoverOutline(isTableBottle ? null : inspectComponent);
}

    // Chemistry objects the crosshair can rest on without them being
    // pick-up-able: reagent bottles, the mixing beaker and the pipet. They
    // get a name and a detail line.
private void InspectTarget(Collider collider, ref string name, ref string info)
{
    inspectComponent = null;
    if (collider == null) return;
    BottleController bottle = collider.GetComponentInParent<BottleController>();
    if (bottle != null)
    {
        inspectComponent = bottle;
        SubstanceData sub = bottle.Substance;
        name = sub != null ? sub.DisplayName : "Bottle";
        info = sub != null ? VolumeInfo(bottle.CurrentVolume) : "";
        return;
    }
    BeakerController beaker = collider.GetComponentInParent<BeakerController>();
    if (beaker != null)
    {
        inspectComponent = beaker;
        name = "Beaker";
        info = VolumeInfo(BeakerVolume(beaker));
        return;
    }
    PipetController pipet = collider.GetComponentInParent<PipetController>();
    if (pipet != null)
    {
        inspectComponent = pipet;
        SubstanceData held = PipetSubstance(pipet);
        name = held != null ? held.DisplayName : "Pipet";
        info = held != null ? VolumeInfo(PipetVolume(pipet)) : "empty";
    }
}

    // PipetController's held substance and volume are private; read them
    // the same way the inventory fields are read (their script is never
    // touched).
    private SubstanceData PipetSubstance(PipetController pipet)
    {
        if (pipet == null) return null;
        if (fPipetSubstance == null)
            fPipetSubstance = typeof(PipetController).GetField("heldSubstance",
                BindingFlags.Instance | BindingFlags.NonPublic);
        return fPipetSubstance != null ? fPipetSubstance.GetValue(pipet) as SubstanceData : null;
    }

    private float PipetVolume(PipetController pipet)
    {
        if (pipet == null) return 0f;
        if (fPipetVolume == null)
            fPipetVolume = typeof(PipetController).GetField("heldVolumeMl",
                BindingFlags.Instance | BindingFlags.NonPublic);
        if (fPipetVolume != null)
        {
            object v = fPipetVolume.GetValue(pipet);
            if (v is float) return (float)v;
        }
        return 0f;
    }

    private static string VolumeInfo(float volumeMl)
    {
        if (volumeMl <= 0.01f) return "empty";
        return Mathf.RoundToInt(volumeMl) + " ml";
    }

    // BeakerController's current volume is private; read it the same way the
    // inventory fields are read (their script is never touched).
    private float BeakerVolume(BeakerController beaker)
    {
        if (beaker == null) return 0f;
        if (fBeakerVolume == null)
            fBeakerVolume = typeof(BeakerController).GetField("currentVolumeMl",
                BindingFlags.Instance | BindingFlags.NonPublic);
        if (fBeakerVolume != null)
        {
            object v = fBeakerVolume.GetValue(beaker);
            if (v is float) return (float)v;
        }
        return 0f;
    }

    private void UpdateDropButton()
    {
        // Touch only: on PC the Q key drops, and the hints line says so.
        bool show = IsTouchDevice && Equipped() != null;
        dropAlpha = Mathf.MoveTowards(dropAlpha, show ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        if (dropGroup == null) return;
        dropGroup.alpha = dropAlpha;
        bool on = dropAlpha > 0.5f;
        dropGroup.interactable = on;
        dropGroup.blocksRaycasts = on;

        if (dropRect == null) return;

        // Slides up from below the screen edge to its saved position. X is
        // never written, so the button can be parked anywhere by moving it.
        Vector2 p = dropRect.anchoredPosition;
        p.y = Mathf.Lerp(-(dropRect.sizeDelta.y + 20f), dropRestY, dropAlpha);
        dropRect.anchoredPosition = p;
    }

    // The two side arrows fade in only while the player is at the lab
    // table, and fade out everywhere else so they never block clicks.
    // TRUE when the left/right arrow has somewhere to take the player.
    // The view chain is: rack <- table1 <-> table2 -> rack. So:
    // - on the rack (display): LEFT goes to table1? no - from the rack,
    //   LEFT is a no-op in their PlayerController (OnSwitchSideLeft does
    //   nothing from display), and RIGHT goes back to table1.
    // - on table1: LEFT -> display rack, RIGHT -> table2.
    // - on table2: LEFT -> table1, RIGHT -> nothing (their OnSwitchSideRight
    //   has no case for cam2: it falls through silently).
    private bool CanMoveLeft(bool? cam1, bool? cam2, bool? display)
    {
        if (player == null) return false;
        if (cam1 == true) return true;                       // table1 -> rack
        if (cam2 == true) return true;                       // table2 -> table1
        if (display == true) return false;                      // rack: no left move (their rule)
        return !player.isOnDisplayRackSide;                  // unknown state: allow
    }

    private bool CanMoveRight(bool? cam1, bool? cam2, bool? display)
    {
        if (player == null) return false;
        if (cam1 == true) return true;                       // table1 -> table2
        if (display == true) return true;                    // rack -> table1
        if (cam2 == true) return false;                      // table2: dead end
        return !player.isOnDisplayRackSide;
    }

    // PLAIN buttons, no fade machinery: an arrow is either on screen or
    // SetActive(false). A dead-end direction hides its arrow; the whole
    // layer hides while walking. The Button + Image components are the
    // only moving parts - onClick does the work, the Image draws the look.
    private void UpdateSideButtons(bool shown, bool leftAvailable, bool rightAvailable)
    {
        if (arrowLeftRect != null) arrowLeftRect.gameObject.SetActive(shown && leftAvailable);
        if (arrowRightRect != null) arrowRightRect.gameObject.SetActive(shown && rightAvailable);
    }

    // One of the arrows was clicked (by tap, click, or the team's own
    // keyboard binding forwarding here). Mirrors the team's OnScreenLeft /
    // OnScreenRight logic exactly, calling only their PUBLIC switch
    // methods; their own input bindings are never touched.
    public void OnSideArrowClicked(bool left)
    {
        if (player == null || !player.isOnTable) return;
        // one tap = one switch: swallow the EventSystem echo of this tap,
        // but only AFTER a real fire - never before (that self-cancel bug
        // is what made the arrows feel dead on touch).
        PlaySound(audio.ButtonClick, "arrow");

        bool? cam1 = null, cam2 = null, display = null;
        ReadCamState(ref cam1, ref cam2, ref display);

        if (left)
        {
            if (cam1 == true) player.SwitchToCamDisplayStand();
            else if (cam2 == true) player.SwitchToCamTable1();
            else if (player.isOnDisplayRackSide) { /* no left move from the rack */ }
            else player.SwitchToCamTable1();   // fallback: unknown table side
        }
        else
        {
            if (cam1 == true) player.SwitchToCamTable2();
            else if (display == true || player.isOnDisplayRackSide) player.SwitchToCamTable1();
            else player.SwitchToCamTable2();   // fallback: unknown table side
        }
    }

    // Reads the team's private camera flags (onCam1 / onCam2 / onDisplay).
    // Entries stay null when the fields were renamed; the arrows then fall
    // back to the public isOnDisplayRackSide flag (display <-> table still
    // works, only the two table sides become ambiguous).
    private void ReadCamState(ref bool? cam1, ref bool? cam2, ref bool? display)
    {
        if (player == null) return;
        if (fOnCam1 == null)
        {
            Type t = typeof(PlayerController);
            fOnCam1 = t.GetField("onCam1", BindingFlags.Instance | BindingFlags.NonPublic);
            fOnCam2 = t.GetField("onCam2", BindingFlags.Instance | BindingFlags.NonPublic);
            fOnDisplay = t.GetField("onDisplay", BindingFlags.Instance | BindingFlags.NonPublic);
        }
        object v1 = fOnCam1 != null ? fOnCam1.GetValue(player) : null;
        object v2 = fOnCam2 != null ? fOnCam2.GetValue(player) : null;
        object v3 = fOnDisplay != null ? fOnDisplay.GetValue(player) : null;
        if (v1 is bool b1) cam1 = b1;
        if (v2 is bool b2) cam2 = b2;
        if (v3 is bool b3) display = b3;
    }

    private void UpdateHints()
    {
        if (hintText == null || !showKeyHints) return;

        if (IsTouchDevice)
        {
            if (lastHint != "")
            {
                lastHint = "";
                hintText.text = "";
            }
            return;
        }

        // The team moved to the Input System, so the HUD cannot look the
        // real bindings up - the hint text is one editable field instead.
        string hint = string.IsNullOrEmpty(pcKeyHints) ? "" : pcKeyHints;
        if (hint != lastHint)
        {
            lastHint = hint;
            hintText.text = hint;
        }
    }

    // The reaction toast: fades in when a reaction fires, fades out a few
    // seconds later.
    private void UpdateToast()
    {
        if (toastGroup == null) return;
        if (toastTimer > 0f) toastTimer -= Time.unscaledDeltaTime;
        toastGroup.alpha = Mathf.MoveTowards(
            toastGroup.alpha, toastTimer > 0f ? 1f : 0f, Time.unscaledDeltaTime * 6f);
    }

    // Plain text toast, used by the table panel for small guidance
    // ("Chưa chọn chai!"): reuses the reaction toast's visual.
    private void ShowTextToast(string message)
    {
        if (toastGroup == null) return;
        if (toastText != null) toastText.text = message;
        toastTimer = 2f;
    }

    // A reaction just started in one of the team's beakers (their log line
    // said so). Their BeakerController logs BEFORE consuming the reactants,
    // so the beaker still holds them: look up which reaction fits and show
    // its real equation. Falls back to a plain toast if anything is missing.
    private void ShowReactionToast()
    {
        if (toastGroup == null) return;

        string equation = null;
        try { equation = FindReactionEquation(); }
        catch (Exception) { /* reflection failed somewhere - plain toast */ }

        if (toastText != null)
            toastText.text = string.IsNullOrEmpty(equation) ? "Reaction!" : equation;
        toastTimer = 4.5f;
        PlaySound(audio.PlayMixSound, "reaction");
    }

    // Reads each beaker's private contents + condition and asks their
    // ReactionDatabase which reaction fits right now. First hit wins.
    private string FindReactionEquation()
    {
        ReactionDatabase db = ReactionDatabase.Load();
        if (db == null || db.reactions == null || db.reactions.Count == 0) return null;

        if (fBeakerVolumes == null)
            fBeakerVolumes = typeof(BeakerController).GetField("substanceVolumes",
                BindingFlags.Instance | BindingFlags.NonPublic);
        if (fBeakerCondition == null)
            fBeakerCondition = typeof(BeakerController).GetField("currentCondition",
                BindingFlags.Instance | BindingFlags.NonPublic);
        if (fBeakerVolumes == null || fBeakerCondition == null) return null;

        foreach (BeakerController beaker in FindObjectsByType<BeakerController>(FindObjectsSortMode.None))
        {
            if (beaker == null) continue;
            Dictionary<SubstanceData, float> volumes =
                fBeakerVolumes.GetValue(beaker) as Dictionary<SubstanceData, float>;
            object raw = fBeakerCondition.GetValue(beaker);
            if (volumes == null || volumes.Count == 0 || !(raw is ReactionCondition)) continue;

            List<ReactionData> matches = db.GetMatches(volumes.Keys, (ReactionCondition)raw);
            if (matches != null && matches.Count > 0) return matches[0].Equation;
        }
        return null;
    }
    #endregion

    #region Input (one route for PC and mobile)
    //
    // WHY IT IS THIS SMALL: Unity's EventSystem + InputSystemUIInputModule
    // (or the legacy StandaloneInputModule) already turns mouse clicks and
    // touches into the SAME onClick calls - there is nothing mobile-only to
    // reimplement. The HUD's ONLY two jobs here:
    //   1. make sure an EventSystem exists at all (a prefab dropped into a
    //      scene with none has dead buttons), and
    //   2. catch taps that land on the 3D WORLD (select a bottle, pick an
    //      item off the rack) - but never taps that land on ANY UI element,
    //      ours or the team's.
    // Everything ignores timeScale (works while paused).

    // Runs from Update. Buttons are normal Unity Buttons wired with onClick;
    // this watches world taps AND runs the direct-click fallback (see
    // DirectClickFallback) so our canvas is usable even when the scene's
    // EventSystem is still broken by someone else's script.
    private void ProcessDirectInput()
    {
        EnsureEventSystem();

        // One primary pointer, read through whichever backend is active.
        // The old code called legacy Input.* unconditionally - in a project
        // set to Input System (New) ONLY that call THROWS every frame, which
        // aborted this whole Update loop after this point and froze the
        // HUD's remaining updates (slots, card, panel).
        if (PrimaryPointerPressedThisFrame(out Vector2 tapPos))
        {
            if (!DirectClickFallback(tapPos)) HandleWorldTap(tapPos);

            // a tap that landed OUTSIDE the amount field always drops its
            // keyboard focus: the tap went to a button, the world, or the
            // team's UI, so the field must stop eating the number keys
            if (amountFieldFocused && !PointerInsideAmountField(tapPos))
                SetAmountFocus(amountInput, false);
        }
    }

    // ---- backend-safe input reads ----
    // Every hardware read goes through compile symbols: ENABLE_INPUT_SYSTEM
    // / ENABLE_LEGACY_INPUT_MANAGER are defined by Unity for the ACTIVE
    // backend only (both in "Both" mode), so exactly the right code path
    // compiles in every project and nothing ever throws.
    // One tap source (mouse or the primary touch), whichever backend runs.
    private bool PrimaryPointerPressedThisFrame(out Vector2 pos)
    {
        pos = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Mouse m = UnityEngine.InputSystem.Mouse.current;
        if (m != null && m.leftButton.wasPressedThisFrame)
        {
            pos = m.position.ReadValue();
            return true;
        }
        UnityEngine.InputSystem.Touchscreen ts = UnityEngine.InputSystem.Touchscreen.current;
        if (ts != null && ts.primaryTouch.press.wasPressedThisFrame)
        {
            pos = ts.primaryTouch.position.ReadValue();
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetMouseButtonDown(0)) { pos = Input.mousePosition; return true; }
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch t = Input.GetTouch(i);
            if (t.phase == TouchPhase.Began) { pos = t.position; return true; }
        }
#endif
        return false;
    }

    // Typed characters for the amount field: digits + backspace only.
    // New backend: keys polled one by one; legacy backend: Input.inputString.
    private string ReadTypedCharsThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null)
        {
            for (int i = 0; i < AmountDigitKeys.Length; i++)
            {
                UnityEngine.InputSystem.Controls.KeyControl kc = kb[AmountDigitKeys[i]];
                if (kc != null && kc.wasPressedThisFrame) return AmountDigitChars[i].ToString();
            }
            if (kb.backspaceKey.wasPressedThisFrame) return "\b";
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        string s = Input.inputString;
        if (!string.IsNullOrEmpty(s)) return s;
#endif
        return "";
    }
    private bool EnterPressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) return true;
#endif
        return false;
    }
    private bool EscapePressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape)) return true;
#endif
        return false;
    }
#if ENABLE_INPUT_SYSTEM
    private static readonly UnityEngine.InputSystem.Key[] AmountDigitKeys =
    {
        UnityEngine.InputSystem.Key.Digit1, UnityEngine.InputSystem.Key.Digit2, UnityEngine.InputSystem.Key.Digit3,
        UnityEngine.InputSystem.Key.Digit4, UnityEngine.InputSystem.Key.Digit5, UnityEngine.InputSystem.Key.Digit6,
        UnityEngine.InputSystem.Key.Digit7, UnityEngine.InputSystem.Key.Digit8, UnityEngine.InputSystem.Key.Digit9,
        UnityEngine.InputSystem.Key.Digit0,
        UnityEngine.InputSystem.Key.Numpad1, UnityEngine.InputSystem.Key.Numpad2, UnityEngine.InputSystem.Key.Numpad3,
        UnityEngine.InputSystem.Key.Numpad4, UnityEngine.InputSystem.Key.Numpad5, UnityEngine.InputSystem.Key.Numpad6,
        UnityEngine.InputSystem.Key.Numpad7, UnityEngine.InputSystem.Key.Numpad8, UnityEngine.InputSystem.Key.Numpad9,
        UnityEngine.InputSystem.Key.Numpad0,
    };
    private static readonly char[] AmountDigitChars =
    {
        '1','2','3','4','5','6','7','8','9','0',
        '1','2','3','4','5','6','7','8','9','0',
    };
#endif

    // ---- THE typing engine for the amount field ----
    // The field itself is readOnly: uGUI's own keyboard path
    // (OnUpdateSelected) drains the legacy IMGUI event queue, which is EMPTY
    // in a project on the new Input System, so a "focused" field never sees
    // a single typed digit there. The HUD is the keyboard instead:
    // digits / backspace / Enter / Escape are read through the backend-safe
    // helpers above and written into the text directly.
    private void DriveAmountFieldTyping()
    {
        InputField inp = amountInput;
        if (inp == null || !TablePanelIsOpen) { amountFieldFocused = false; return; }

        // the EventSystem may have selected the field on its own (working
        // module route): adopt that as focus so typing starts no matter
        // which route delivered the click
        if (!amountFieldFocused)
        {
            bool externallyFocused = inp.isFocused
                || (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == inp.gameObject);
            if (externallyFocused) amountFieldFocused = true;
        }
        if (!amountFieldFocused) return;

        if (EscapePressedThisFrame())
        {
            inp.text = "";
            PrefillEmptyField(inp);
            SetAmountFocus(inp, false);
            return;
        }
        if (EnterPressedThisFrame())
        {
            SyncAmountsToTheirPipet();   // commit: the typed value becomes the amount
            SetAmountFocus(inp, false);   // de-focus; the value stays
            return;
        }

        string typed = ReadTypedCharsThisFrame();
        if (string.IsNullOrEmpty(typed)) return;
        for (int i = 0; i < typed.Length; i++)
        {
            char c = typed[i];
            if (c == '\b')
            {
                if (inp.text.Length > 0) inp.text = inp.text.Substring(0, inp.text.Length - 1);
            }
            else if (c >= '0' && c <= '9')
            {
                if (inp.text.Length < 4) inp.text = inp.text + c;   // cap 9999 ml
            }
        }
    }

    // Focus bookkeeping for the amount field (caret + selection feedback).
    private void SetAmountFocus(InputField inp, bool on)
    {
        amountFieldFocused = on;
        if (inp == null) return;
        if (on)
        {
            inp.ActivateInputField();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(inp.gameObject);
        }
        else
        {
            inp.DeactivateInputField();
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == inp.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }
    private bool amountFieldFocused;

    // Is the pointer over the amount field right now? (overlay and camera
    // canvases both work: a null world camera means overlay)
    private bool PointerInsideAmountField(Vector2 pos)
    {
        InputField inp = amountInput;
        RectTransform r = inp != null ? inp.transform as RectTransform : null;
        if (r == null || !TablePanelIsOpen) return false;
        return RectTransformUtility.RectangleContainsScreenPoint(r, pos, canvas != null ? canvas.worldCamera : null);
    }

    // LAST-RESORT CLICK PATH, run BEFORE world-tap handling: our own
    // canvas's GraphicRaycaster finds the Button / InputField under the
    // pointer, and we invoke it ourselves. This keeps EVERY HUD button and
    // the ml input usable even when the scene's EventSystem is broken by
    // another script (wrong module, module removed at runtime, ...). When
    // the EventSystem works, Unity's own click handling fires instead -
    // this fallback sees the press FIRST (Update order) and the EventSystem
    // click still lands on the same button, so both paths agree. Returns
    // true when it consumed the tap (a UI element was hit).
    private bool DirectClickFallback(Vector2 screenPos)
    {
        if (canvas == null) return false;
        GraphicRaycaster ray = canvas.GetComponent<GraphicRaycaster>();
        if (ray == null) return false;

        // one cached PointerEventData forever; GraphicRaycaster.Raycast only
        // needs its position. If the scene has no EventSystem at all, a tiny
        // header-only one is created ONCE just to construct the data (no
        // module: the fallback invokes buttons directly, it never needs to
        // process a module itself).
        if (clickPointerData == null)
        {
            EventSystem es = EventSystem.current;
            if (es == null)
            {
                if (clickTempEs == null)
                {
                    GameObject esGo = new GameObject("TempEventSystem");
                    clickTempEs = esGo.AddComponent<EventSystem>();
                }
                es = clickTempEs;
            }
            clickPointerData = new PointerEventData(es);
        }
        PointerEventData ped = clickPointerData;
        ped.position = screenPos;
        ped.pointerPress = null;
        ped.pointerDrag = null;
        ped.pointerEnter = null;
        clickRaycastList.Clear();
        ray.Raycast(ped, clickRaycastList);
        if (clickRaycastList.Count == 0) return false;

        // FIRST hit only: the topmost graphic decides the click
        GameObject hitGo = clickRaycastList[0].gameObject;
        InputField inputField = hitGo.GetComponentInParent<InputField>();
        if (inputField != null)
        {
            // Tap = focus the field (caret + selection). The TYPING itself
            // is driven by DriveAmountFieldTyping: under the new Input System
            // a uGUI InputField never receives typed digits on its own, so
            // the HUD feeds the keys into the text by hand.
            if (inputField == amountInput)
                SetAmountFocus(inputField, true);
            else
            {
                inputField.ActivateInputField();
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(inputField.gameObject);
            }
            return true;
        }
    Button button = hitGo.GetComponentInParent<Button>();
    if (button != null && button.interactable && button.gameObject.activeInHierarchy)
    {
        // A healthy EventSystem fires this same button on pointer-up.
        // Invoking here too would run EVERY click twice (equip toggles
        // straight back off, heat/stir toggle on then off).
        if (!EventSystemHasWorkingModule())
            button.onClick.Invoke();
        return true;
    }
        return false;   // graphic hit, but nothing interactive -> world tap can proceed
    }
    private PointerEventData clickPointerData;
    private EventSystem clickTempEs;
    private readonly List<RaycastResult> clickRaycastList = new List<RaycastResult>();

    // One tap on the world: maybe close the popup, maybe open the pickup
    // card, maybe select a bottle. All of them skip when the tap is over
    // any UI (ours or the team's) - those clicks belong to that UI.
    private void HandleWorldTap(Vector2 screenPos)
    {
        if (PointerIsOverAnyUi(screenPos)) return;
        if (PickupPopupIsOpen) ClosePickupPopup();
        if (TablePanelIsOpen) TryTapSelectBottle(screenPos);
        TryTapPickupItem(screenPos);
    }

    // The scene needs an EventSystem for ANY Button (ours or the team's) to
    // receive clicks - and the module must match the project's ACTIVE
    // input mode, not the packages it happens to have installed. A
    // StandaloneInputModule on an Input-System-only project (or the
    // reverse) processes NOTHING: every uGUI click in the game silently
    // does nothing. That mismatch is what made the arrows and the ml
    // input feel dead. Unity defines ENABLE_INPUT_SYSTEM /
    // ENABLE_LEGACY_INPUT_MANAGER per active input backend - we read
    // those instead of guessing, and we REPAIR an existing EventSystem
    // with the wrong module rather than adding a second one.
    private void EnsureEventSystem()
    {
        if (esDone) return;
        esDone = true;

        EventSystem es = FindAnyObjectByType<EventSystem>();
        if (es == null)
        {
            GameObject go = new GameObject("EventSystem");
            es = go.AddComponent<EventSystem>();
            AddModuleForActiveInputBackend(go);
            Debug.Log("[ChemistryHUD] No EventSystem in the scene - created one with the "
                + ActiveInputBackendName() + " module (UI clicks work now).");
            return;
        }

        // an EventSystem exists: make sure its module can actually process
        // the active backend (a wrong module = every click dead)
        FixEventSystemModule(es.gameObject);
    }

    // TRUE when the scene's EventSystem can actually deliver clicks with
// the ACTIVE input backend. Only then may the fallback skip its invoke.
private static bool EventSystemHasWorkingModule()
{
    EventSystem es = EventSystem.current;
    if (es == null || !es.isActiveAndEnabled) return false;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
    System.Type t = System.Type.GetType(
        "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
    Behaviour b = t != null ? es.GetComponent(t) as Behaviour : null;
    return b != null && b.enabled;
#else
    StandaloneInputModule m = es.GetComponent<StandaloneInputModule>();
    return m != null && m.enabled;
#endif
}
    private bool esDone;

    // Unity compiles ENABLE_INPUT_SYSTEM / ENABLE_LEGACY_INPUT_MANAGER per
    // the ACTIVE backend in Player Settings, so these symbols never lie -
    // unlike checking whether a package exists (it can be installed while
    // the project still runs on the old backend).
    private static string ActiveInputBackendName()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        return "Input System (new)";
#elif ENABLE_LEGACY_INPUT_MANAGER && !ENABLE_INPUT_SYSTEM
        return "Legacy Input Manager (old)";
#else
        return "Both input backends";
#endif
    }

    // Adds the input module that matches the project's ACTIVE backend.
    // With both backends enabled we use the LEGACY module: this HUD (and
    // the team's scripts it plugs into) read UnityEngine.Input, so legacy
    // is the one that must keep working.
    private static void AddModuleForActiveInputBackend(GameObject esGO)
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        // new-input-only project: the InputSystemUIInputModule is REQUIRED
        esGO.AddComponent(
            System.Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem"));
#elif ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        esGO.AddComponent<StandaloneInputModule>();
#else
        esGO.AddComponent<StandaloneInputModule>();
#endif
    }

    // A WRONG-module EventSystem is as dead as none at all: swap the
    // module component on the existing object (same GameObject, so any
    // scene wiring to it survives). A no-module EventSystem gets one.
    private static void FixEventSystemModule(GameObject esGO)
    {
        if (esGO == null) return;
        StandaloneInputModule legacy = esGO.GetComponent<StandaloneInputModule>();
        System.Type newInputModule = System.Type.GetType(
            "UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        // new input only: the legacy module (if present) processes nothing
        if (legacy != null)
        {
            Destroy(legacy);
            if (esGO.GetComponent(newInputModule) == null && newInputModule != null)
                esGO.AddComponent(newInputModule);
            Debug.Log("[ChemistryHUD] EventSystem had a legacy StandaloneInputModule on an "
                + "Input-System-only project - every UI click was dead. Swapped in "
                + "InputSystemUIInputModule (same GameObject).");
        }
        else if (newInputModule != null && esGO.GetComponent(newInputModule) == null)
            esGO.AddComponent(newInputModule);
#elif ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        // legacy (or both) active: the NEW-input module processes nothing
        if (newInputModule != null && esGO.GetComponent(newInputModule) != null)
        {
            var bad = esGO.GetComponent(newInputModule);
            if (bad != null && bad is Behaviour) Destroy(bad);
            if (esGO.GetComponent<StandaloneInputModule>() == null)
                esGO.AddComponent<StandaloneInputModule>();
            Debug.Log("[ChemistryHUD] EventSystem was running InputSystemUIInputModule while the "
                + "project runs on the LEGACY Input Manager - every UI click was dead. Swapped in "
                + "StandaloneInputModule (same GameObject).");
        }
        else if (esGO.GetComponent<StandaloneInputModule>() == null)
        {
            esGO.AddComponent<StandaloneInputModule>();
            Debug.Log("[ChemistryHUD] EventSystem had no input module - added StandaloneInputModule.");
        }
#endif
    }

    #endregion

    #region Table panel (extract-liquid UI at the lab table)
    //
    // WHAT THIS IS: the missing piece of the team's pipeline. Their scripts
    // had the whole flow - SelectBottle picks a bottle, BottleController.
    // ExtractLiquid -> PipetController.SuckFromBottle / DispenseToBeaker ->
    // BeakerController - but NOTHING ever showed a UI for it, so at the
    // table's camera the player had no way to extract or pour anything.
    // This panel is that UI: tap a bottle (outline highlight), read what is
    // in the pipet / beaker, choose an amount, SUCK / DISPENSE.
    //
    // WHERE: bottom-right, shown ONLY in table mode (isOnTable). Buttons are
    // handled by the direct-input block, like every other HUD button.

    // TRUE while the table panel is on screen (fade past half).
    private bool TablePanelIsOpen
    {
        get { return tableGroup != null && tableGroup.alpha > 0.5f; }
    }

    // ---- visibility: fade in/out with the rack view ----
    private void UpdateTablePanel(bool shown)
    {
        if (tableGroup == null) return;
        tableGroup.alpha = Mathf.MoveTowards(tableGroup.alpha, shown ? 1f : 0f, Time.unscaledDeltaTime * 8f);
        bool on = tableGroup.alpha > 0.5f;
        tableGroup.interactable = on;
        tableGroup.blocksRaycasts = on;

        if (on) UpdateTablePanelTexts();
        // the outline follows the selection while the panel is open (their
        // old script makes selections with no outline of its own)
        if (on) SyncOutlineToSelection();

        // LEAVING the rack (panel closing): clear BOTH the selection and
        // its outline - the lit-bottle bug was the outline never being
        // told the selection context ended. Also drop the selection so a
        // later visit starts clean instead of pouring from a ghost bottle.
        if (!shown && (hudSelection != null || outlinedBottle != null))
        {
            hudSelection = null;
            OutlineBottle(outlinedBottle, false);
        }
    }

    // The panel's live readout: selected bottle, pipet fill, beaker fill.
    // The widget is now just the input bar + two buttons, so there are no
    // label texts to keep up to date - but the SYNC still matters: this is
    // what reads their pipet/beaker state every frame the panel is open
    // and refreshes the input's placeholder (their defaultSuckAmount)
    // while the field is empty.
    private void UpdateTablePanelTexts()
    {
        SyncAmountsToTheirPipet();
        PrefillEmptyField(amountInput);
    }

    // While the field is EMPTY its placeholder shows their default ml
    // (defaultSuckAmount - the same default their own UI uses), so the
    // two buttons always have a visible, meaningful amount. The moment the
    // player types, their digits win; clearing the field brings the
    // placeholder back.
    private void PrefillEmptyField(InputField field)
    {
        if (field == null) return;
        float theirDefault = pipet != null ? Mathf.Max(1f, pipet.defaultSuckAmount) : 1f;
        string hint = Mathf.RoundToInt(theirDefault) + " ml";
        // writes the PLACEHOLDER label (visible only while the value is
        // empty) - never the value label, which now renders the typed
        // digits itself
        Text ph = field.placeholder as Text;
        if (ph != null && ph.text != hint) ph.text = hint;
    }

    // ---- tap a bottle in the world = select it ----
    //
    // Runs for taps that did NOT hit a HUD button (bottles sit in the 3D
    // world, not on our canvas). Works exactly like their Attack binding,
    // but from the finger position, and on PC it needs no click on the
    // panel - any click on a bottle selects it.
    private void TryTapSelectBottle(Vector2 screenPos)
    {
        if (viewCam == null) return;
        // same rule as the pickup tap: never steal clicks that are on ANY
        // UI (ours or the team's) - those belong to that UI
        if (PointerIsOverAnyUi(screenPos)) return;
        Ray ray = viewCam.ScreenPointToRay(screenPos);
        if (!Physics.Raycast(ray, out RaycastHit hit)) return;
        BottleController bottle = hit.collider.GetComponentInParent<BottleController>();
        if (bottle == null) return;

        // Prefer THEIR script so both input routes stay in sync (their
        // Attack key + this tap route the same selection state); fall back
        // to the HUD-owned selection when their script is the old version
        // or missing entirely.
        if (SelectBottleThrough(bottle)) return;
        hudSelection = bottle;
        OutlineBottle(bottle, true);
    }

    // ---- the missing rack UI: tap an item ON THE RACK, then confirm ----
    //
    // A tap on the 3D world NEVER picks anything up on its own anymore.
    // It only opens a small confirmation popup (NHẶT / BỎ QUA) centered on
    // the tapped item; NHẶT then runs their public AddItem - the same call
    // their Take key makes. Their files are never touched. Bottles WITHOUT
    // a PickupItem (spawner bottles) are still handled by
    // TryTapSelectBottle (select for the pipet flow).
    //
    // The tap is skipped entirely when the pointer is over ANY UI element
    // (ours OR the team's): clicks that land on their rack/table buttons
    // are theirs, and double-firing pickups from behind their UI was the
    // rack-mode bug.
    private void TryTapPickupItem(Vector2 screenPos)
    {
        if (inventory == null || viewCam == null) return;
        if (PointerIsOverAnyUi(screenPos)) return;

        Ray ray = viewCam.ScreenPointToRay(screenPos);
        if (!Physics.Raycast(ray, out RaycastHit hit, PickupTapRange)) return;

        PickupItem item = hit.collider != null
            ? hit.collider.GetComponentInParent<PickupItem>() : null;
        if (item == null) return;

        // their AddItem drops silently when the inventory is full: warn first
        if (!InventoryHasSpace())
        {
            ShowTextToast("Túi đồ đã đầy!");
            PlaySound(audio.ButtonClick, "pickup-full");
            return;
        }

        OpenPickupPopup(item, hit.point);
    }

    // TRUE when ANY canvas UI (ours or the team's) is under this screen
    // point. Uses the EventSystem's raycast so it sees every registered
    // GraphicRaycaster - including the team's rack and table UIs - without
    // the HUD knowing anything about their objects.
    private bool PointerIsOverAnyUi(Vector2 screenPos)
    {
        if (EventSystem.current == null) return false;
        PointerEventData ped = currentPointerData ?? new PointerEventData(EventSystem.current);
        currentPointerData = ped;
        ped.position = screenPos;
        ped.pointerDrag = null;
        ped.pointerEnter = null;
        uiRaycastList.Clear();
        EventSystem.current.RaycastAll(ped, uiRaycastList);
        // ignore non-graphic hits the event system may include (3D physics
        // "event raycasters" etc.) - only canvas graphics count as UI here
        for (int i = 0; i < uiRaycastList.Count; i++)
            if (uiRaycastList[i].module is GraphicRaycaster) return true;
        return false;
    }
    private PointerEventData currentPointerData;
    private readonly List<RaycastResult> uiRaycastList = new List<RaycastResult>();

    // ---- the pickup confirmation popup ----
    //
    // Shown by OpenPickupPopup; hidden by its buttons, by picking the item
    // up through another route (their Take key), or by tapping elsewhere.
    private void OpenPickupPopup(PickupItem item, Vector3 worldPos)
    {
        if (pickupPopupRect == null) return;
        pendingPickup = item;

        // title = their item name (falls back to a plain label)
        if (popupTitle != null)
        {
            string n = !string.IsNullOrEmpty(item.itemName) ? item.itemName : "Vật phẩm";
            if (popupTitle.text != n) popupTitle.text = n;
        }

        // place it near the tapped item's screen position (clamped on screen)
        Vector2 sp = RectTransformUtility.WorldToScreenPoint(viewCam, worldPos);
        RectTransform cr = root != null ? root : pickupPopupRect.parent as RectTransform;
        if (cr != null)
        {
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(cr, sp, viewCam, out local);
            Vector2 half = pickupPopupRect.sizeDelta * 0.5f;
            Vector2 clamped = new Vector2(
                Mathf.Clamp(local.x, cr.rect.xMin + half.x + 8f, cr.rect.xMax - half.x - 8f),
                Mathf.Clamp(local.y, cr.rect.yMin + half.y + 8f, cr.rect.yMax - half.y - 8f));
            pickupPopupRect.anchoredPosition = clamped;
        }

        popupGroup.alpha = 1f;
        popupGroup.interactable = true;
        popupGroup.blocksRaycasts = true;
        PlaySound(audio.ButtonClick, "popup");
    }

    private void ClosePickupPopup()
    {
        if (popupGroup == null) return;
        popupGroup.alpha = 0f;
        popupGroup.interactable = false;
        popupGroup.blocksRaycasts = false;
        pendingPickup = null;
    }

    // NHẶT (pick up) on the popup: their public AddItem - no file touched.
    public void OnPickupConfirmClicked()
    {
        if (pendingPickup == null) { ClosePickupPopup(); return; }
        if (!InventoryHasSpace())
        {
            ShowTextToast("Túi đồ đã đầy!");
            return;
        }
        inventory.AddItem(pendingPickup);      // their public API
        PlaySound(audio.NewItemFound, "pickup");
        ClosePickupPopup();
    }

    public void OnPickupCancelClicked()
    {
        ClosePickupPopup();
    }

    // the item waiting on the popup's NHẶT (null when the popup is closed)
    private PickupItem pendingPickup;

    // TRUE while the pickup popup is on screen (fade past half).
    private bool PickupPopupIsOpen
    {
        get { return popupGroup != null && popupGroup.alpha > 0.5f; }
    }

    // TRUE when at least one of their three slots is empty.
    private bool InventoryHasSpace()
    {
        if (inventory == null) return false;
        FieldInfo f = GetInventoryArray();
        if (f != null)
        {
            if (f.GetValue(inventory) is PickupItem[] arr)
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i] == null) return true;
            return false;
        }
        // fallback: their AddItem logs and does nothing when full; let it
        // run and rely on the player seeing the item did not disappear
        return true;
    }

    // their private field "inventory" (the PickupItem[] slots), cached
    private FieldInfo invArrayField;
    private float PickupTapRange
    {
        get { return interact != null ? interact.interactRange * 1.5f : 4.5f; }
    }

    private FieldInfo GetInventoryArray()
    {
        if (invArrayField != null || inventory == null) return invArrayField;
        invArrayField = typeof(InventoryManager).GetField("inventory",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        return invArrayField;
    }

    // ---- panel actions (both input routes end here, like EquipSlot) ----

    // Two amounts, two steppers: how much to SUCK OUT of the selected
    // bottle into the pipet, and how much to POUR from the pipet into the
    // beaker. Their SelectBottle panel had ONE InputField for both; here
    // each row shows its own value so the player sees exactly what each
    // button will do before pressing it.

    // Once per session: adopt THEIR public defaultSuckAmount as both
    // steppers' starting value (their PipetController field, public).
    // The amount comes from the ONE field the player types into. An empty
    // or invalid field falls back to their defaultSuckAmount - the same
    // default their own UI uses, never our own invented number.
    private void SyncAmountsToTheirPipet()
    {
        float theirDefault = pipet != null ? Mathf.Max(1f, pipet.defaultSuckAmount) : 1f;
        suckAmountMl = ParseField(amountInput, theirDefault);
        pourAmountMl = suckAmountMl;
    }

    // Reads a legacy InputField: typed digits win; empty/bad text = fallback.
    private static float ParseField(InputField field, float fallback)
    {
        if (field == null) return fallback;
        if (float.TryParse(field.text.Trim(), out float v) && v > 0f) return v;
        return fallback;
    }

    public void OnSuckClicked()
    {
        SyncAmountsToTheirPipet();
        BottleController sel = SelectedBottle();
        if (sel == null)
        {
            ShowTextToast("Chưa chọn chai! Tap vào một chai trước.");
            PlaySound(audio.ButtonClick, "suck");
            return;
        }

        // THEIR route first: push our ml into their TMP input field and
        // call their public handler - their parsing, their PipetController
        // calls, their logging all run as if the player used their UI.
        if (RunThroughTheirSelectBottle(sel, suckAmountMl, true)) { ClearAmountField(); return; }

        // fallback (their script missing or old version): direct call
        if (pipet == null) return;
        pipet.SuckFromBottle(sel, suckAmountMl);
        ClearAmountField();
        PlaySound(audio.PlayLiqidSound, "suck");
    }

    // Their SelectBottle clears amountInputField.text after every move;
    // the shared field does the same here (empty = default on next press).
    private void ClearAmountField()
    {
        if (amountInput != null) amountInput.text = "";
    }

    public void OnPourClicked()
    {
        SyncAmountsToTheirPipet();
        if (pipet == null || beaker == null) return;

        // THEIR route first (see OnSuckClicked); the pipet must actually
        // hold liquid, their handler has no empty-pipet toast of its own.
        if (PipetVolume(pipet) <= 0.01f)
        {
            ShowTextToast("Ống bơm trống! HÚT trước.");
            PlaySound(audio.ButtonClick, "pour");
            return;
        }
        if (RunThroughTheirSelectBottle(null, pourAmountMl, false)) { ClearAmountField(); return; }

        pipet.DispenseToBeaker(beaker, pourAmountMl);
        ClearAmountField();
        PlaySound(audio.PlayLiqidSound, "pour");
    }

    // Push an amount into their SelectBottle's TMP_InputField and call their
    // public OnSuckButtonClicked / OnDispenseButtonClicked. TRUE = their
    // code ran it. For suck, the selected bottle is pushed through their
    // private bottleController field first, so their handler works on the
    // bottle OUR panel selected. Reflection is cached once.
    private FieldInfo fTheirInputField;
    private MethodInfo mTheirSuck;
    private MethodInfo mTheirPour;
    private MethodInfo mTheirPickup;
    private bool theirHandlersCached;

    private bool RunThroughTheirSelectBottle(BottleController bottle, float amountMl, bool suck)
    {
        if (selectBottle == null) return false;
        CacheTheirHandlers();
        CacheBottleBridge();
        if (suck && mTheirSuck == null) return false;
        if (!suck && mTheirPour == null) return false;

        // their handler reads this field - set it to OUR amount
        if (fTheirInputField != null && amountMl > 0f)
        {
            object fieldObj = fTheirInputField.GetValue(selectBottle);
            if (fieldObj != null)
            {
                // TMPro TMP_InputField: .text is a public property
                PropertyInfo pText = fieldObj.GetType().GetProperty("text");
                if (pText != null) pText.SetValue(fieldObj, Mathf.RoundToInt(amountMl).ToString());
            }
        }

        if (suck)
        {
            // their handler uses THEIR private bottleController - write the
            // bottle our panel selected into it (their Attack-key route
            // reselects on every mouse click; only trust it for THIS call)
            if (bottle != null && fSelectedBottle != null)
                fSelectedBottle.SetValue(selectBottle, bottle);
            mTheirSuck.Invoke(selectBottle, null);
            return true;
        }
        mTheirPour.Invoke(selectBottle, null);
        return true;
    }

    private void CacheTheirHandlers()
    {
        if (theirHandlersCached) return;
        theirHandlersCached = true;
        Type t = typeof(SelectBottle);
        fTheirInputField = t.GetField("amountInputField",
            BindingFlags.Instance | BindingFlags.NonPublic);
        mTheirSuck = t.GetMethod("OnSuckButtonClicked",
            BindingFlags.Instance | BindingFlags.Public);
        mTheirPour = t.GetMethod("OnDispenseButtonClicked",
            BindingFlags.Instance | BindingFlags.Public);
    }

    // The +/- steppers cycle the amounts: 1,2,5,10,20,25,50 ml.
    // stepWhich: 0 = the SUCK row (bottle -> pipet), 1 = the POUR row
    // (pipet -> beaker).

    // ------------------------------------------------------------------
    // SelectBottle bridge (reflection, version-proof)
    //
    // Their SelectBottle script exists in two versions in the wild:
    //   OLD: private field "bottleController" - no public API at all
    //   NEW: public property "SelectedBottle" + public method "Select()"
    // The HUD must compile against EITHER one (the team may not have
    // replaced the file yet), so every access goes through this bridge.
    // Priority: their public API -> their private field -> HUD-owned state.
    // ------------------------------------------------------------------

    // The bottle their script considers selected, or the HUD-owned
    // selection when their script is the old version / missing.
    // The panel's selected bottle is the HUD-OWNED selection, full stop.
    // Their SelectBottle.SelectInfront fires on EVERY left mouse click
    // (their Attack binding) - reading their private bottleController showed
    // whatever bottle their ray last crossed, not what OUR panel selected.
    // Their field is written ONLY inside RunThroughTheirSelectBottle, right
    // before we call their handlers.
    private BottleController SelectedBottle()
    {
        return hudSelection;
    }

    // Push a selection into THEIR script (so their Take-key pick-up and the
    // panel agree on one bottle). TRUE when it went through; FALSE means the
    // HUD keeps the selection itself.
    private bool SelectBottleThrough(BottleController bottle)
    {
        CacheBottleBridge();
        if (selectBottle == null) return false;
        if (mSelectBottle != null)
        {
            mSelectBottle.Invoke(selectBottle, new object[] { bottle });
            hudSelection = bottle;
            return true;
        }
        if (fSelectedBottle != null)
        {
            // old script: write their private field directly. Their outline
            // code does not exist in that version, so the HUD paints it.
            fSelectedBottle.SetValue(selectBottle, bottle);
            hudSelection = bottle;
            return true;
        }
        return false;
    }

    // Finds which of the two SelectBottle APIs the compiled project has.
    private void CacheBottleBridge()
    {
        if (bottleBridgeCached) return;
        bottleBridgeCached = true;
        Type t = typeof(SelectBottle);
        mSelectBottle = t.GetMethod("Select",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (mSelectBottle == null)
            fSelectedBottle = t.GetField("bottleController",
                BindingFlags.Instance | BindingFlags.NonPublic);
    }

    // Outline painting: a REAL outline AROUND the item, not an emission
    // flood. Technique: the classic inverted-hull shell - for every
    // Renderer under the item we add a child copy with a backface-only
    // flat-color shader and push its vertices outward along their normals,
    // so the item gets a constant-width colored rim drawn BEHIND its
    // silhouette. The item's own materials are never touched (the old
    // emission approach recolored them - the 'lightbulb' bug).
    //
    // Build-safety: the shell shader source is written once into
    // Assets/Resources/ChemistryHUD/ by the Chemistry > HUD menu (menu
    // item 'Create Outline Shader'), so Shader.Find resolves it in
    // builds too. If the shader cannot be found at all, the code falls
    // back to the screen-space bracket markers - never to emission.
private void OutlineBottle(BottleController bottle, bool on)
{
    if (bottle == null) return;
    if (on && bottle == outlinedBottle) return;    // already on
    if (!on && bottle != outlinedBottle) return;   // not the outlined one
    if (on && outlinedBottle != null && !SharesOutlineTarget(outlinedBottle, hoverOutlined))
        SetItemOutline(outlinedBottle, false);
    if (!SharesOutlineTarget(bottle, hoverOutlined))
        SetItemOutline(bottle, on);
    outlinedBottle = on ? bottle : null;
}


// Outlines whatever chemistry object the crosshair rests on (bottle,
// beaker, pipet, pickup). Separate from the selection outline; never
// removes shells that the selection still needs.
private void UpdateHoverOutline(Component c)
{
    Component previous = hoverOutlined;
    hoverOutlined = c;
    if (previous == c || SharesOutlineTarget(previous, c)) return;

    if (!SharesOutlineTarget(previous, outlinedBottle))
        SetItemOutline(previous, false);
    if (!SharesOutlineTarget(c, outlinedBottle))
        SetItemOutline(c, true);
}

    private static bool SharesOutlineTarget(Component first, Component second)
    {
        return first != null && second != null && first.gameObject == second.gameObject;
    }

    // The item to outline for a BottleController is the whole bottle object;
    // for the popup's pending PickupItem it is the item's own object.
    private void SetItemOutline(Component item, bool on)
    {
        if (item == null) return;
        if (on) ShowShellOutline(item.gameObject);
        else HideShellOutline(item.gameObject);
    }

    // ---- shell outline implementation ----

    // Adds/updates the shell copies under every Renderer of the object.
    // Each shell: a child GameObject holding the SAME mesh, drawn with the
    // backface-only flat-color shell material, scaled up a touch so the
    // rim shows around the silhouette. The item's own renderers and
    // materials are untouched.
    private void ShowShellOutline(GameObject target)
    {
        if (shellShader == null) TryLoadShellShader();
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            Transform shellT = r.transform.Find("HudOutlineShell");
            if (shellT != null) continue;   // already outlined

            MeshFilter targetMf = r.GetComponent<MeshFilter>();
            if (shellShader == null || targetMf == null || targetMf.sharedMesh == null)
            {
                ShowBracketOutline(r);   // shader-less / mesh-less fallback
                continue;
            }

            GameObject s = new GameObject("HudOutlineShell");
            s.transform.SetParent(r.transform, false);
            s.transform.localPosition = Vector3.zero;
            s.transform.localRotation = Quaternion.identity;
            s.transform.localScale = Vector3.one * (1f + outlineWidth);
            MeshFilter mf = s.AddComponent<MeshFilter>();
            mf.sharedMesh = targetMf.sharedMesh;
            MeshRenderer mr = s.AddComponent<MeshRenderer>();
            mr.sharedMaterial = shellMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
    }

    private void HideShellOutline(GameObject target)
    {
        foreach (Renderer r in target.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            Transform shellT = r.transform.Find("HudOutlineShell");
            if (shellT != null) Destroy(shellT.gameObject);
        }
        HideBracketOutline(target);
    }

    // the shell shader + material, loaded once
    private Shader shellShader;
    private Material shellMaterial;
    [Tooltip("Width of the item outline (shell growth + bracket size). 0.04 reads well on bottles at table distance.")]
    public float outlineWidth = 0.04f;
    [Tooltip("Color of the item outline around the selected bottle / pending pickup.")]
    public Color outlineColor = new Color(0.35f, 0.95f, 0.55f);

    private void TryLoadShellShader()
    {
        if (shellMaterial != null) return;
        shellShader = Shader.Find("ChemistryHUD/OutlineShell");
        if (shellShader == null) shellShader = Shader.Find("Sprites/Default");   // last-resort fallback: still an outline-ish rim, never emission
        if (shellShader != null)
        {
            shellMaterial = new Material(shellShader);
            shellMaterial.color = outlineColor;
            // flat color, backfaces only, behind everything else of the item
            if (shellMaterial.HasProperty("_Color")) shellMaterial.SetColor("_Color", outlineColor);
            shellMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            shellMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            shellMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Front);   // FRONT = show the BACK faces = the hull behind the item
            shellMaterial.SetInt("_ZWrite", 0);
        }
    }

    // ---- fallback outline: screen-space brackets around the item ----
    //
    // When the shell shader is unavailable (URP project without the
    // built-in shader, or a renderer without a MeshFilter), the HUD draws
    // four corner brackets on the canvas around the renderer's screen
    // bounds instead. Still an outline AROUND the item - never a lightbulb.
    // Built with the UI; one Image set driven every frame while active.
    private void ShowBracketOutline(Renderer r)
    {
        if (bracketGroup == null || r == null) return;
        bracketTarget = r;
        bracketGroup.alpha = 1f;
    }

    private void HideBracketOutline(GameObject target)
    {
        if (bracketGroup == null) return;
        // only hide when the shells for THIS target are gone (the group is
        // shared between all bracket fallbacks)
        if (bracketTarget != null && target != null &&
            bracketTarget.transform.IsChildOf(target.transform)) return;   // still used by another renderer of the same item
        bracketTarget = null;
        bracketGroup.alpha = 0f;
    }

    // Positions the four bracket Images around the tracked renderer's
    // screen-space bounds; called from Update while the fallback is shown.
    private void UpdateBracketOutline()
    {
        if (bracketGroup == null) return;
        if (bracketTarget == null || viewCam == null || !bracketTarget.gameObject.activeInHierarchy ||
            !bracketTarget.isVisible)
        {
            bracketGroup.alpha = Mathf.MoveTowards(bracketGroup.alpha, 0f, Time.unscaledDeltaTime * 8f);
            return;
        }
        bracketGroup.alpha = Mathf.MoveTowards(bracketGroup.alpha, 1f, Time.unscaledDeltaTime * 8f);

        Bounds b = bracketTarget.bounds;
        Vector3[] corners =
        {
            viewCam.WorldToScreenPoint(new Vector3(b.min.x, b.min.y, b.min.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.max.x, b.min.y, b.min.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.min.x, b.max.y, b.min.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.max.x, b.max.y, b.min.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.min.x, b.min.y, b.max.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.max.x, b.min.y, b.max.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.min.x, b.max.y, b.max.z)),
            viewCam.WorldToScreenPoint(new Vector3(b.max.x, b.max.y, b.max.z)),
        };
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < corners.Length; i++)
        {
            if (corners[i].z <= 0f) return;   // behind the camera: hide this frame
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                root, new Vector2(corners[i].x, corners[i].y), viewCam, out local);
            minX = Mathf.Min(minX, local.x); maxX = Mathf.Max(maxX, local.x);
            minY = Mathf.Min(minY, local.y); maxY = Mathf.Max(maxY, local.y);
        }
        float pad = 8f, len = 22f, thick = 4f;
        PositionBracket(bracketRects[0], minX - pad, maxY + pad, 1, 1);   // top-left
        PositionBracket(bracketRects[1], maxX + pad, maxY + pad, -1, 1);  // top-right
        PositionBracket(bracketRects[2], minX - pad, minY - pad, 1, -1); // bottom-left
        PositionBracket(bracketRects[3], maxX + pad, minY - pad, -1, -1);// bottom-right
    }

    // Places one corner bracket Image (an L shape made of two thin Images).
    private void PositionBracket(RectTransform rt, float x, float y, int sx, int sy)
    {
        if (rt == null) return;
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(22f, 22f);
    }

    // the bracket fallback state (built in BuildUiNow with the other parts)
    private CanvasGroup bracketGroup;
    private Renderer bracketTarget;
    private RectTransform[] bracketRects;

    // Builds the four bracket Images under a dedicated group on the root.
    private void BuildBracketOutline(Transform parent)
    {
        GameObject go = new GameObject("OutlineBrackets");
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        bracketGroup = go.AddComponent<CanvasGroup>();
        bracketGroup.alpha = 0f;
        bracketGroup.blocksRaycasts = false;   // NEVER eats clicks

        bracketRects = new RectTransform[4];
        Vector2[] corners = { new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0) };
        for (int i = 0; i < 4; i++)
        {
            GameObject b = new GameObject("Bracket" + i);
            RectTransform brt = b.AddComponent<RectTransform>();
            brt.SetParent(rt, false);
            brt.anchorMin = corners[i];
            brt.anchorMax = corners[i];
            brt.pivot = corners[i];
            brt.sizeDelta = new Vector2(22f, 22f);
            Image img = b.AddComponent<Image>();
            img.color = outlineColor;
            img.raycastTarget = false;
            // simple L-bracket: the Image is a quarter-pie via a generated
            // sprite; RoundedSprite(6) reads fine at 4px thickness
            img.sprite = BracketSprite();
            bracketRects[i] = brt;
        }
    }

    // A generated L-shaped bracket sprite (two legs, 22x22): drawn with
    // the same texture builder as the other generated art, so no asset is
    // needed on disk.
    private Sprite BracketSprite()
    {
        // reuse the rounded-rect generator with a heavy corner: visually a
        // bracket, no import step
        return RoundedSprite(6);
    }

    // Keeps the HUD-painted outline on whatever bottle is selected right
    // now (their new script paints its own; this one only makes sure a
    // selection made through ANY route is visibly outlined).
    private void SyncOutlineToSelection()
    {
        BottleController sel = SelectedBottle();
        if (sel == outlinedBottle) return;
        OutlineBottle(sel, true);
    }

    #endregion

    #region Actions (equip / drop / sounds)
    //
    // Keyboard input is NOT here: the team's own scripts keep the keyboard
    // bindings; this region is only what a click on one of our buttons does.
    // Every button is a normal Unity Button wired with onClick - one input
    // route for PC and mobile alike.

    private void EquipSlot(int index)
    {
        if (inventory == null) return;
        // Same call the 1/2/3 keys make. Tapping the already-equipped slot
        // unequips it (their code toggles).
        inventory.EquipItem(index);
    }

    private void DropFromHand()
    {
        if (inventory == null) return;
        inventory.DropCurrentItem();
    }

// ---- onClick re-wiring ----
// AddListener creates RUNTIME listeners: they are NOT saved into the
// scene or prefab. A hierarchy built by the editor menu therefore has
// EMPTY onClick after every domain reload (entering Play). This runs
// at Start and attaches every handler again, no matter how the
// hierarchy was created (menu, prefab, or runtime build).
private void WireAllButtons()
{
    for (int i = 0; i < slots.Count; i++)
    {
        SlotUi s = slots[i];
        if (s == null || s.button == null) continue;
        int index = i;
        s.button.onClick.RemoveAllListeners();
        s.button.onClick.AddListener(delegate { EquipSlot(index); });
    }
    WireButton(dropRect, DropFromHand);
    WireButton(arrowLeftRect, delegate { OnSideArrowClicked(true); });
    WireButton(arrowRightRect, delegate { OnSideArrowClicked(false); });
    WireButton(suckRect, OnSuckClicked);
    WireButton(pourRect, OnPourClicked);
    WireButton(pickupConfirmRect, OnPickupConfirmClicked);
    WireButton(pickupCancelRect, OnPickupCancelClicked);
    WireChildButton(conditionPanelRect, "BtnHeat", OnConditionHeatClicked);
    WireChildButton(conditionPanelRect, "BtnElectrolysis", OnConditionElectrolysisClicked);
    WireChildButton(conditionPanelRect, "BtnStir", OnConditionStirClicked);

    // these two delegates are also runtime-only and vanish on reload
    if (amountInput != null)
    {
        amountInput.onValidateInput = delegate (string text, int charIndex, char addedChar)
        {
            return (addedChar >= '0' && addedChar <= '9') ? addedChar : '\0';
        };
        amountInput.onSubmit.RemoveAllListeners();
        amountInput.onSubmit.AddListener(delegate { amountInput.DeactivateInputField(); });
    }
}

private static void WireButton(RectTransform rt, UnityEngine.Events.UnityAction action)
{
    if (rt == null) return;
    Button b = rt.GetComponent<Button>();
    if (b == null) return;
    b.onClick.RemoveAllListeners();
    b.onClick.AddListener(action);
}

private static void WireChildButton(RectTransform parent, string childName,
    UnityEngine.Events.UnityAction action)
{
    if (parent == null) return;
    WireButton(parent.Find(childName) as RectTransform, action);
}

    // One safe wrapper around the team's sound methods: their AudioManager
    // does not null-check its clips, so one unassigned clip would throw
    // every time it fired. A failure switches sounds off for this session
    // instead of spamming errors.
    private void PlaySound(Action sound, string what)
    {
        if (!playSounds || audio == null || sound == null) return;
        try
        {
            sound();
        }
        catch (Exception)
        {
            if (!soundWarned)
            {
                soundWarned = true;
                Debug.LogWarning("[ChemistryHUD] Playing the '" + what + "' sound failed - probably " +
                    "an unassigned clip on the AudioManager. HUD sounds are off until the next Play.");
            }
            playSounds = false;
        }
    }
    #endregion

    #region Building the UI hierarchy

    /// Creates the whole UI hierarchy under this object. Works in the editor
    /// (the Chemistry > HUD menu and the context menu) and at runtime (the
    /// fallback when the component was added by hand). Positions are the
    /// DEFAULTS; afterwards every part is a real scene object that can be
    /// moved in the scene view.
    [ContextMenu("Build UI (create the hierarchy)")]
    public void BuildUiNow() { BuildUiNow(true); }

    public void BuildUiNow(bool registerUndo)
    {
        if (canvas != null) return;   // already built

        slots.Clear();
        LoadCustomSprites();
        uiFont = GetUiFont();
        if (uiFont == null && Application.isPlaying)
            Debug.LogWarning("[ChemistryHUD] No builtin font found, HUD text will be missing.");

        Vector3 ls = transform.lossyScale;
        if (ls.x != 1f || ls.y != 1f || ls.z != 1f)
            Debug.LogWarning("[ChemistryHUD] The object carrying the HUD is scaled (" + ls +
                ") - the UI can render distorted. Keep the HUD on an unscaled object " +
                "(the menu item creates exactly that).");

        // Everything lives under a HUDCanvas child of THIS object, so the
        // whole HUD moves, duplicates, prefabs and hides as one unit.
        GameObject canvasGO = new GameObject("HUDCanvas");
        canvasGO.transform.SetParent(transform, false);
        canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = canvasSortOrder;   // 500 = above the team's windows (400)

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();

        // Event system only at runtime: in the editor the scene keeps
        // whatever event system the team already set up. The module must
        // match the project's ACTIVE input backend (compile symbols, not
        // package presence) - a mismatched module = every UI click dead.
        if (Application.isPlaying && EventSystem.current == null)
        {
            GameObject esGO = new GameObject("EventSystem");
            esGO.AddComponent<EventSystem>();
            AddModuleForActiveInputBackend(esGO);
        }
        else if (Application.isPlaying)
        {
            FixEventSystemModule(EventSystem.current != null ? EventSystem.current.gameObject : null);
        }

        GameObject rootGO = new GameObject("Root");
        root = rootGO.AddComponent<RectTransform>();
        root.SetParent(canvasGO.transform, false);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        rootGroup = rootGO.AddComponent<CanvasGroup>();
        rootGroup.alpha = 0f;   // Update fades it in; nothing flashes on load

        // Main HUD layer: fades out as one unit while the player sits at
        // the lab table. The toast and the side arrows stay OUTSIDE it so
        // they keep working there.
        GameObject mainGo = new GameObject("MainHud");
        RectTransform mainRect = mainGo.AddComponent<RectTransform>();
        mainRect.SetParent(rootGO.transform, false);
        mainRect.anchorMin = Vector2.zero;
        mainRect.anchorMax = Vector2.one;
        mainRect.offsetMin = Vector2.zero;
        mainRect.offsetMax = Vector2.zero;
        mainGroup = mainGo.AddComponent<CanvasGroup>();

        BuildSlots(mainRect);
        BuildCard(mainRect);
        BuildIndicator(mainRect);
        BuildDropButton(mainRect);
        BuildHints(mainRect);
        BuildToast(root);
        BuildSideSwitch(root);
        BuildConditionPanel(root);
        BuildTablePanel(root);   // the compact card IS the input + HÚT/BƠM group now
        BuildPickupPopup(root);
        BuildBracketOutline(root);

#if UNITY_EDITOR
        if (registerUndo && !Application.isPlaying)
        {
            RegisterTreeForUndo(canvasGO.transform);
            EditorUtility.SetDirty(this);   // the serialized references save with the scene
        }
#endif
    }

    /// Deletes the current hierarchy and builds a fresh one with the default
    /// layout (settings on this component are kept). Use after deleting the
    /// HUDCanvas by accident, or to undo layout experiments.
    [ContextMenu("Rebuild UI (recreate the hierarchy)")]
    public void RebuildUiNow()
    {
        if (canvas != null)
        {
#if UNITY_EDITOR
            if (Application.isPlaying) Destroy(canvas.gameObject);
            else Undo.DestroyObjectImmediate(canvas.gameObject);
#else
            Destroy(canvas.gameObject);
#endif
        }
    canvas = null;
    BuildUiNow();
    if (Application.isPlaying)
    {
        RefreshBuiltVisuals();
        WireAllButtons();
        CaptureRestPositions();
    }
}

    // The card and the drop button are BUILT at their open/shown positions
    // so the editor shows exactly where they appear; Play snaps them off
    // screen until they are needed, and the animations slide them back to
    // the positions saved in the scene.
    private void CaptureRestPositions()
    {
        if (cardRect != null)
        {
            cardRestY = cardRect.anchoredPosition.y;
            cardRect.anchoredPosition = new Vector2(
                cardRect.anchoredPosition.x, cardRect.sizeDelta.y + 26f);   // hidden above the edge
        }
        if (cardGroup != null) cardGroup.alpha = 0f;
        if (dropRect != null)
        {
            dropRestY = dropRect.anchoredPosition.y;
            dropRect.anchoredPosition = new Vector2(
                dropRect.anchoredPosition.x, -(dropRect.sizeDelta.y + 20f));   // hidden below the edge
        }
        if (dropGroup != null)
        {
            dropGroup.alpha = 0f;
            dropGroup.interactable = false;
            dropGroup.blocksRaycasts = false;
        }
    }

    // Re-applies fonts, sprites and palette colors to the existing
    // hierarchy. Needed at startup because Unity cannot save the built-in
    // font or the procedurally generated sprites into the scene file - after
    // a project reload the editor shows them as empty until this runs. Also
    // picks up custom sprites assigned after the hierarchy was built.
    private void RefreshBuiltVisuals()
    {
        if (canvas == null) return;
        LoadCustomSprites();
        if (uiFont == null) uiFont = GetUiFont();

        for (int i = 0; i < slots.Count; i++)
        {
            SlotUi s = slots[i];
            if (s == null) continue;
            if (s.frame != null)
            {
                ApplySprite(s.frame, slotSprite, RoundedSprite(12), new Color(1f, 1f, 1f, 0.08f));
                s.frame.raycastTarget = true;   // it is the Button's target graphic
            }
            if (s.fill != null)
                ApplySprite(s.fill, slotFillSprite, RoundedSprite(10), new Color(0.04f, 0.06f, 0.08f, 0.62f));
            if (s.glow != null)
                ApplySprite(s.glow, glowSprite, GlowSprite(), new Color(1f, 1f, 1f, 0f));
        }
        if (cardBg != null)
            ApplySprite(cardBg, cardSprite, RoundedSprite(16), new Color(0.03f, 0.05f, 0.07f, 0.72f));
        if (cardBar != null)
        {
            cardBar.sprite = RoundedSprite(2);
            cardBar.type = Image.Type.Sliced;
            cardBar.color = accentColor;
        }
        if (cardSwatch != null && cardSwatch.sprite == null) cardSwatch.sprite = CircleSprite();
        if (keycapImage != null)
            ApplySprite(keycapImage, keycapSprite, RoundedSprite(8), new Color(0.97f, 0.97f, 0.97f, 0.96f));
        if (badgeImage != null)
            ApplySprite(badgeImage, pickupBadgeSprite, RoundedSprite(10),
                new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f));
            if (dropImage != null)
    {
        ApplySprite(dropImage, dropButtonSprite, RoundedSprite(14),
            new Color(dangerColor.r, dangerColor.g, dangerColor.b, 0.88f));
        dropImage.raycastTarget = true;   // ApplySprite turns it off; DROP needs it
    }
        if (toastBg != null)
            ApplySprite(toastBg, null, RoundedSprite(12), new Color(0.05f, 0.09f, 0.08f, 0.80f));
        if (arrowLeftImage != null)
            ApplySprite(arrowLeftImage, arrowSpriteLeft, ArrowSprite(true), Color.white);
        if (arrowRightImage != null)
            ApplySprite(arrowRightImage, arrowSpriteRight, ArrowSprite(false), Color.white);

        // One pass fixes every text whose font was lost with the scene save.
        if (uiFont != null)
            foreach (Text txt in canvas.GetComponentsInChildren<Text>(true))
                if (txt != null && txt.font == null) txt.font = uiFont;
        RefreshExtraPanelSprites();
    }
    private void RefreshExtraPanelSprites()
    {
        // 1. Nền 2 nút mũi tên SideSwitch
        RestoreRounded(arrowLeftRect, 24);
        RestoreRounded(arrowRightRect, 24);

        // 2. TablePanel (AmountInput, HÚT, BƠM)
        if (amountInput != null) RestoreRounded(amountInput.transform, 10);
        if (suckButtonImage != null) { suckButtonImage.sprite = RoundedSprite(12); suckButtonImage.type = Image.Type.Sliced; }
        if (pourButtonImage != null) { pourButtonImage.sprite = RoundedSprite(12); pourButtonImage.type = Image.Type.Sliced; }

        // 3. PickupPopup (nền card + 2 nút)
        RestoreRounded(pickupPopupRect, 14);
        RestoreRounded(pickupConfirmRect, 12);
        RestoreRounded(pickupCancelRect, 12);

        // 4. ConditionPanel (nền + icon 3 nút)
        if (conditionPanelRect != null)
        {
            RefreshConditionButton("BtnHeat", heatSprite);
            RefreshConditionButton("BtnElectrolysis", electrolysisSprite);
            RefreshConditionButton("BtnStir", stirSprite);
        }
    }

    private void RestoreRounded(Transform target, int radius)
    {
        if (target == null) return;
        Image img = target.GetComponent<Image>();
        if (img != null)
        {
            img.sprite = RoundedSprite(radius);
            img.type = Image.Type.Sliced;
        }
    }

    private void RefreshConditionButton(string btnName, Sprite customIcon)
    {
        Transform btn = conditionPanelRect.Find(btnName);
        if (btn == null) return;
        RestoreRounded(btn, 12);

        // Tìm GameObject con chứa icon (đổi "Icon" nếu trong BuildConditionButton bạn đặt tên khác)
        Transform iconTf = btn.Find("Icon");
        if (iconTf != null)
        {
            Image iconImg = iconTf.GetComponent<Image>();
            if (iconImg != null)
                iconImg.sprite = customIcon != null ? customIcon : ConditionIconSprite(btnName);
        }
    }
    // Right-click the component header > Reset Layout To Defaults: puts
    // every part back at its shipped position. In the editor the new
    // positions save with the scene; in Play mode it is a preview only.
    [ContextMenu("Reset Layout To Defaults")]
    private void ResetLayout()
    {
        if (canvas == null)
        {
            Debug.LogWarning("[ChemistryHUD] No UI built yet - use Build UI first.");
            return;
        }

        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null && slots[i].rect != null)
                slots[i].rect.anchoredPosition = new Vector2((i - 1) * 98f, 12f);
        if (cardRect != null) cardRect.anchoredPosition = new Vector2(0f, -14f);
        if (indicatorRect != null) indicatorRect.anchoredPosition = new Vector2(0f, -66f);
        if (keycapImage != null) keycapImage.rectTransform.anchoredPosition = new Vector2(0f, -16f);
        if (badgeImage != null) badgeImage.rectTransform.anchoredPosition = new Vector2(0f, -16f);
        if (dropRect != null) dropRect.anchoredPosition = new Vector2(-20f, 20f);
        if (arrowLeftRect != null) arrowLeftRect.anchoredPosition = new Vector2(40f, 0f);
        if (arrowRightRect != null) arrowRightRect.anchoredPosition = new Vector2(-40f, 0f);
        if (hintText != null)
        {
            RectTransform rt = hintText.transform as RectTransform;
            if (rt != null) rt.anchoredPosition = new Vector2(16f, 16f);
        }
        if (Application.isPlaying) CaptureRestPositions();   // animations follow the new positions
        Debug.Log("[ChemistryHUD] Layout reset to the defaults.");
    }

#if UNITY_EDITOR
    // Registers every created object so one Ctrl+Z removes (and one redo
    // restores) the whole hierarchy. The menu collapses the group into a
    // single undo step.
    private static void RegisterTreeForUndo(Transform t)
    {
        Undo.RegisterCreatedObjectUndo(t.gameObject, "Build Chemistry HUD");
        for (int i = 0; i < t.childCount; i++) RegisterTreeForUndo(t.GetChild(i));
    }
#endif

    private void BuildSlots(Transform parent)
    {
        // Three 84px slots, 14px gaps, sitting just above the screen bottom.
        // Their top edge (96px) stays below the lab station's walk-up prompt
        // (which starts at 96px) so the two never overlap.
        for (int i = 0; i < 3; i++)
        {
            GameObject go = new GameObject("Slot" + (i + 1));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2((i - 1) * 98f, 12f);
            rt.sizeDelta = new Vector2(84f, 84f);

            SlotUi s = new SlotUi();
            s.rect = rt;
            s.group = go.AddComponent<CanvasGroup>();

            // Border frame - the image this script recolors.
            GameObject frameGO = new GameObject("Frame");
            frameGO.transform.SetParent(go.transform, false);
            RectTransform frameRect = frameGO.AddComponent<RectTransform>();
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            s.frame = frameGO.AddComponent<Image>();
            ApplySprite(s.frame, slotSprite, RoundedSprite(12), new Color(1f, 1f, 1f, 0.08f));
            s.frame.raycastTarget = true;   // it is the Button's target graphic

            // Dark frosted fill.
            GameObject fillGO = new GameObject("Fill");
            fillGO.transform.SetParent(go.transform, false);
            RectTransform fillRect = fillGO.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            s.fill = fillGO.AddComponent<Image>();
            ApplySprite(s.fill, slotFillSprite, RoundedSprite(10), new Color(0.04f, 0.06f, 0.08f, 0.62f));

            // Soft glow behind the selected slot.
            GameObject glowGO = new GameObject("Glow");
            glowGO.transform.SetParent(go.transform, false);
            RectTransform glowRect = glowGO.AddComponent<RectTransform>();
            glowRect.anchorMin = glowRect.anchorMax = new Vector2(0.5f, 0.5f);
            glowRect.sizeDelta = new Vector2(150f, 150f);
            s.glow = glowGO.AddComponent<Image>();
            ApplySprite(s.glow, glowSprite, GlowSprite(), new Color(1f, 1f, 1f, 0f));
            s.glow.enabled = false;

            // Item icon.
            GameObject iconGO = new GameObject("Icon");
            iconGO.transform.SetParent(go.transform, false);
            RectTransform iconRect = iconGO.AddComponent<RectTransform>();
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(54f, 54f);
            s.icon = iconGO.AddComponent<Image>();
            s.icon.raycastTarget = false;
            s.icon.preserveAspect = true;
            s.icon.enabled = false;

            // Slot number, top-left corner.
            GameObject numGO = new GameObject("Number");
            numGO.transform.SetParent(go.transform, false);
            RectTransform numRect = numGO.AddComponent<RectTransform>();
            numRect.anchorMin = numRect.anchorMax = new Vector2(0f, 1f);
            numRect.pivot = new Vector2(0f, 1f);
            numRect.anchoredPosition = new Vector2(5f, -4f);
            numRect.sizeDelta = new Vector2(26f, 20f);
            s.number = MakeText(numGO.transform, (i + 1).ToString(), 13,
                new Color(1f, 1f, 1f, 0.40f), TextAnchor.UpperLeft);

            s.button = go.AddComponent<Button>();
            s.button.targetGraphic = s.frame;
            s.button.transition = Selectable.Transition.ColorTint;
            int index = i;
            s.button.onClick.AddListener(delegate { EquipSlot(index); });

            slots.Add(s);
        }
    }

    private void BuildCard(Transform parent)
    {
        GameObject go = new GameObject("ItemNameCard");
        go.transform.SetParent(parent, false);
        cardRect = go.AddComponent<RectTransform>();
        cardRect.anchorMin = cardRect.anchorMax = new Vector2(0.5f, 1f);
        cardRect.pivot = new Vector2(0.5f, 1f);
        cardRect.anchoredPosition = new Vector2(0f, -14f);   // OPEN position (editor preview); Play hides it above the edge
        cardRect.sizeDelta = new Vector2(460f, 92f);
        cardGroup = go.AddComponent<CanvasGroup>();
        cardGroup.alpha = 0f;
        cardGroup.blocksRaycasts = false;

        GameObject bgGO = new GameObject("Bg");
        bgGO.transform.SetParent(go.transform, false);
        RectTransform bgRect = bgGO.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        cardBg = bgGO.AddComponent<Image>();
        ApplySprite(cardBg, cardSprite, RoundedSprite(16), new Color(0.03f, 0.05f, 0.07f, 0.72f));

        // Accent bar on the left edge.
        GameObject bar = new GameObject("AccentBar");
        bar.transform.SetParent(go.transform, false);
        RectTransform barRect = bar.AddComponent<RectTransform>();
        barRect.anchorMin = new Vector2(0f, 0f);
        barRect.anchorMax = new Vector2(0f, 1f);
        barRect.pivot = new Vector2(0f, 0.5f);
        barRect.anchoredPosition = new Vector2(10f, 0f);
        barRect.sizeDelta = new Vector2(5f, -16f);
        cardBar = bar.AddComponent<Image>();
        cardBar.sprite = RoundedSprite(2);
        cardBar.type = Image.Type.Sliced;
        cardBar.color = accentColor;
        cardBar.raycastTarget = false;

        // Name (top line) and formula (bottom line).
        GameObject nameGO = new GameObject("Name");
        nameGO.transform.SetParent(go.transform, false);
        RectTransform nameRect = nameGO.AddComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0f, 0.52f);
        nameRect.anchorMax = new Vector2(1f, 1f);
        nameRect.offsetMin = new Vector2(30f, 2f);
        nameRect.offsetMax = new Vector2(-48f, -8f);
        cardName = MakeText(nameGO.transform, "", 25, Color.white, TextAnchor.UpperLeft);
        if (cardName != null) cardName.horizontalOverflow = HorizontalWrapMode.Wrap;

        GameObject formulaGO = new GameObject("Formula");
        formulaGO.transform.SetParent(go.transform, false);
        RectTransform formulaRect = formulaGO.AddComponent<RectTransform>();
        formulaRect.anchorMin = new Vector2(0f, 0f);
        formulaRect.anchorMax = new Vector2(1f, 0.52f);
        formulaRect.offsetMin = new Vector2(30f, 6f);
        formulaRect.offsetMax = new Vector2(-48f, 0f);
        cardFormula = MakeText(formulaGO.transform, "", 19, accentColor, TextAnchor.UpperLeft);

        // Substance color swatch on the right.
        GameObject swatchGO = new GameObject("Swatch");
        swatchGO.transform.SetParent(go.transform, false);
        RectTransform swatchRect = swatchGO.AddComponent<RectTransform>();
        swatchRect.anchorMin = swatchRect.anchorMax = new Vector2(1f, 0.5f);
        swatchRect.sizeDelta = new Vector2(18f, 18f);
        swatchRect.anchoredPosition = new Vector2(-24f, 0f);
        cardSwatch = swatchGO.AddComponent<Image>();
        cardSwatch.sprite = CircleSprite();
        cardSwatch.raycastTarget = false;
        cardSwatch.enabled = false;
    }

    private void BuildIndicator(Transform parent)
    {
        GameObject go = new GameObject("PickupIndicator");
        go.transform.SetParent(parent, false);
        indicatorRect = go.AddComponent<RectTransform>();
        indicatorRect.anchorMin = indicatorRect.anchorMax = new Vector2(0.5f, 0.5f);
        indicatorRect.anchoredPosition = new Vector2(0f, -66f);   // just below the crosshair
        indicatorRect.sizeDelta = new Vector2(420f, 124f);        // roomy: name on the midline, button below it
        indicatorGroup = go.AddComponent<CanvasGroup>();
        indicatorGroup.alpha = 0f;
        indicatorGroup.interactable = false;
        indicatorGroup.blocksRaycasts = false;

        // Item name above the keycap/badge.
        GameObject nameGO = new GameObject("Name");
        nameGO.transform.SetParent(go.transform, false);
        RectTransform nameRect = nameGO.AddComponent<RectTransform>();
        nameRect.anchorMin = new Vector2(0f, 0.5f);
        nameRect.anchorMax = new Vector2(1f, 1f);
        indicatorName = MakeText(nameGO.transform, "", 17, Color.white, TextAnchor.LowerCenter);
        if (indicatorName != null)
        {
            Outline o = indicatorName.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(1.2f, -1.2f);
        }

        // Small info line for inspected chemistry objects (remaining ml,
        // compound description) - sits in the lower half, where the
        // keycap/badge would be. Shown only while inspecting.
        GameObject infoGO = new GameObject("Info");
        infoGO.transform.SetParent(go.transform, false);
        RectTransform infoRect = infoGO.AddComponent<RectTransform>();
        infoRect.anchorMin = new Vector2(0f, 0f);
        infoRect.anchorMax = new Vector2(1f, 0.42f);
        indicatorInfo = MakeText(infoGO.transform, "", 15, new Color(1f, 1f, 1f, 0.66f),
            TextAnchor.UpperCenter);
        if (indicatorInfo != null) indicatorInfo.horizontalOverflow = HorizontalWrapMode.Wrap;

        // PC: an "LMB" keycap, DOORS-style. Both variants exist in the
        // hierarchy; the HUD enables the right one per device and target
        // (so a scene saved on a PC also works on a phone and back).
        // Indicator only (raycastTarget false everywhere): the team's Attack
        // action is already bound to mouse click and touch tap, so the input
        // itself goes through their system - a click handler here would
        // trigger the pickup twice.
        GameObject cap = new GameObject("LmbCap");
        cap.transform.SetParent(go.transform, false);
        RectTransform capRect = cap.AddComponent<RectTransform>();
        capRect.anchorMin = capRect.anchorMax = new Vector2(0.5f, 0.5f);
        capRect.pivot = new Vector2(0.5f, 1f);
        capRect.anchoredPosition = new Vector2(0f, -16f);   // gap below the item name (editable: move the object)
        capRect.sizeDelta = new Vector2(64f, 34f);
        keycapImage = cap.AddComponent<Image>();
        ApplySprite(keycapImage, keycapSprite, RoundedSprite(8), new Color(0.97f, 0.97f, 0.97f, 0.96f));
        MakeText(cap.transform, "LMB", 16, new Color(0.10f, 0.10f, 0.12f), TextAnchor.MiddleCenter);

        GameObject badge = new GameObject("PickupBadge");
        badge.transform.SetParent(go.transform, false);
        RectTransform badgeRect = badge.AddComponent<RectTransform>();
        badgeRect.anchorMin = badgeRect.anchorMax = new Vector2(0.5f, 0.5f);
        badgeRect.pivot = new Vector2(0.5f, 1f);
        badgeRect.anchoredPosition = new Vector2(0f, -16f);   // gap below the item name (editable: move the object)
        badgeRect.sizeDelta = new Vector2(132f, 44f);
        badgeImage = badge.AddComponent<Image>();
        ApplySprite(badgeImage, pickupBadgeSprite, RoundedSprite(10),
            new Color(accentColor.r, accentColor.g, accentColor.b, 0.95f));
        MakeText(badge.transform, "PICK UP", 18, new Color(0.05f, 0.10f, 0.10f), TextAnchor.MiddleCenter);
        badge.SetActive(false);   // enabled per device at runtime
    }

    private void BuildDropButton(Transform parent)
    {
        GameObject go = new GameObject("DropButton");
        go.transform.SetParent(parent, false);
        dropRect = go.AddComponent<RectTransform>();
        dropRect.anchorMin = dropRect.anchorMax = new Vector2(1f, 0f);
        dropRect.pivot = new Vector2(1f, 0f);
        dropRect.anchoredPosition = new Vector2(-20f, 20f);   // SHOWN position (editor preview); Play hides it below the edge
        dropRect.sizeDelta = new Vector2(168f, 62f);
        dropGroup = go.AddComponent<CanvasGroup>();
        dropGroup.alpha = 0f;
        dropGroup.interactable = false;
        dropGroup.blocksRaycasts = false;

        dropImage = go.AddComponent<Image>();
        ApplySprite(dropImage, dropButtonSprite, RoundedSprite(14),
            new Color(dangerColor.r, dangerColor.g, dangerColor.b, 0.88f));
        dropImage.raycastTarget = true;   // it is the Button's target graphic

        MakeText(go.transform, "DROP ITEM", 20, Color.white, TextAnchor.MiddleCenter);

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = dropImage;
        btn.transition = Selectable.Transition.ColorTint;
        btn.onClick.AddListener(DropFromHand);
    }

    private void BuildHints(Transform parent)
    {
        GameObject go = new GameObject("KeyHints");
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(16f, 16f);
        rt.sizeDelta = new Vector2(720f, 24f);
        hintText = MakeText(go.transform, "", 14, new Color(1f, 1f, 1f, 0.62f), TextAnchor.LowerLeft);
        if (hintText != null)
        {
            hintText.fontStyle = FontStyle.Normal;
            Outline o = hintText.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.80f);
            o.effectDistance = new Vector2(1f, -1f);
        }
    }

    private void BuildToast(Transform parent)
    {
        GameObject go = new GameObject("ReactionToast");
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -118f);   // just below the item name card
        rt.sizeDelta = new Vector2(660f, 44f);
        toastGroup = go.AddComponent<CanvasGroup>();
        toastGroup.alpha = 0f;
        toastGroup.interactable = false;
        toastGroup.blocksRaycasts = false;

        GameObject bgGO = new GameObject("Bg");
        bgGO.transform.SetParent(go.transform, false);
        RectTransform bgRect = bgGO.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;
        toastBg = bgGO.AddComponent<Image>();
        ApplySprite(toastBg, null, RoundedSprite(12), new Color(0.05f, 0.09f, 0.08f, 0.80f));
        toastBg.raycastTarget = false;

        toastText = MakeText(go.transform, "", 19, accentColor, TextAnchor.MiddleCenter);
        if (toastText != null)
        {
            Outline o = toastText.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.80f);
            o.effectDistance = new Vector2(1f, -1f);
        }
    }
    #endregion

    #region Small helpers

    private Text MakeText(Transform parent, string text, int size, Color color, TextAnchor anchor)
    {
        if (uiFont == null) return null;
        GameObject go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        Text t = go.AddComponent<Text>();
        t.font = uiFont;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.alignment = anchor;
        t.color = color;
        t.raycastTarget = false;
        return t;
    }

    // Keeps the HUD inside the notch / cutout area on phones.
    // The two side arrows: round buttons at the screen edges, shown only
    // while the player sits at the lab table (UpdateSideButtons). They are
    // normal scene objects - move them, resize them, swap their sprites.
    // THE CONDITION PANEL - the team's new reaction-condition scripts given
    // a UI: HEAT (their HeatLamp.TurnLight + ConditionController heat
    // toggle), ELECTROLYSIS (their SetConditionElectrolysis) and STIR
    // (their StirStick.StartStirring). Three small square icon buttons in
    // a row at the bottom-LEFT corner - opposite the extract widget so the
    // two never collide - shown ONLY while the player is at the beaker
    // table (that is where heating/stirring happens). Sprites are
    // serialized: drag ANY image onto heatSprite/electrolysisSprite/
    // stirSprite (or drop Heat.png/Electrolysis.png/Stir.png into
    // Assets/Resources/ChemistryHUD/) to replace the built-in icons.
    private void BuildConditionPanel(Transform parent)
    {
        GameObject host = new GameObject("ConditionPanel");
        RectTransform rt = host.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(20f, 44f);
        float btn = Mathf.Clamp(conditionButtonSize, 40f, 120f);
        float gap = 10f;
        rt.sizeDelta = new Vector2(btn * 3f + gap * 2f, btn);
        conditionPanelRect = rt;

        BuildConditionButton(rt, "BtnHeat", btn + gap, btn, heatSprite, OnConditionHeatClicked);
        BuildConditionButton(rt, "BtnElectrolysis", (btn + gap) * 2f, btn, electrolysisSprite, OnConditionElectrolysisClicked);
        BuildConditionButton(rt, "BtnStir", 0f, btn, stirSprite, OnConditionStirClicked);
    }

    // One square condition icon button. Sprite set = custom image; empty
    // = the generated fallback icon. Label text sits under the icon.
    private void BuildConditionButton(RectTransform parent, string name, float x, float size,
        Sprite custom, UnityEngine.Events.UnityAction onClick)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(x, 0f);
        rt.sizeDelta = new Vector2(size, size);

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(12);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.09f, 0.14f, 0.2f, 0.92f);
        bg.raycastTarget = true;

        // the ICON: custom sprite or the generated fallback, on top
        GameObject icon = new GameObject("Icon");
        RectTransform iconRt = icon.AddComponent<RectTransform>();
        iconRt.SetParent(go.transform, false);
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 0.5f);
        iconRt.sizeDelta = new Vector2(size * 0.46f, size * 0.46f);
        iconRt.anchoredPosition = new Vector2(0f, size * 0.14f);
        Image iconImg = icon.AddComponent<Image>();
        iconImg.sprite = custom != null ? custom : ConditionIconSprite(name);
        iconImg.color = Color.white;
        iconImg.raycastTarget = false;

        // tiny label under the icon (HEAT / ĐIỆN / KHUẤY)
        string label = name == "BtnHeat" ? "NHIỆT" : name == "BtnElectrolysis" ? "ĐIỆN" : "KHUẤY";
        Text txt = MakeText(go.transform, label, Mathf.Clamp(Mathf.RoundToInt(size * 0.2f), 10, 16),
            new Color(0.75f, 0.85f, 0.95f), TextAnchor.LowerCenter);
        if (txt != null)
        {
            RectTransform tr = txt.rectTransform;
            tr.anchorMin = new Vector2(0f, 0f);
            tr.anchorMax = new Vector2(1f, 0f);
            tr.pivot = new Vector2(0.5f, 0f);
            tr.anchoredPosition = new Vector2(0f, 4f);
            tr.sizeDelta = new Vector2(0f, size * 0.3f);
        }

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        btn.onClick.AddListener(onClick);
    }

    // ---- their new condition scripts, called by REFLECTION so this HUD
    // compiles with or without them (their StirStick has a NUnit using
    // that may not even compile in their project - reflection never cares).
    private void OnConditionHeatClicked()
    {
        PlaySound(audio.ButtonClick, "condition");
        HeatLamp lamp = FindAnyObjectByType<HeatLamp>();
        if (lamp != null) lamp.TurnLight();
        else CallTheirMethod("ConditionController", "SetConditionHeat");
        ShowTextToast("Đã bật/tắt đèn nhiệt");
    }

    private void OnConditionElectrolysisClicked()
    {
        PlaySound(audio.ButtonClick, "condition");
        CallTheirMethod("ConditionController", "SetConditionElectrolysis");
        ShowTextToast("Đã bật/tắt điện phân");
    }

    private void OnConditionStirClicked()
    {
        PlaySound(audio.ButtonClick, "condition");
        // STIR starts their StirStick coroutine (it toggles the condition
        // on and off itself when done). (fallback: no StirStick in the
        // scene -> toggle the condition direct)
        if (CallTheirMethod("StirStick", "StartStirring") != true)
            CallTheirMethod("ConditionController", "SetConditionStir");
        ShowTextToast("Đã bắt đầu khuấy");
    }

    // Finds an object of their class by NAME in the scene and invokes a
    // public method with no arguments. Returns whether it ran. Their new
    // scripts are NOT referenced at compile time: if they are missing or
    // renamed, this silently no-ops instead of breaking the build.
    private bool? CallTheirMethod(string className, string methodName)
    {
        System.Type t = System.Type.GetType(className + ", Assembly-CSharp");
        if (t == null) return null;
        // fully qualified: bare 'Object' is ambiguous between
        // UnityEngine.Object and System.Object (this file has both usings)
    UnityEngine.Object found = FindAnyObjectByType(t, FindObjectsInactive.Include);
        if (found == null) return null;
        System.Reflection.MethodInfo m = t.GetMethod(methodName,
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        if (m == null) return null;
        m.Invoke(found, null);
        return true;
    }
    // Same as CallTheirMethod's lookup, but ALSO finds inactive objects
    // (a lamp that starts switched off is inactive in the scene).
    private static readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>();

    private static Type FindTypeByName(string className)
    {
        Type cached;
        if (typeCache.TryGetValue(className, out cached)) return cached;

        Type t = Type.GetType(className + ", Assembly-CSharp");
        if (t == null)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                t = asm.GetType(className);
                if (t != null) break;
            }
        }
        typeCache[className] = t;
        return t;
    }

    private static UnityEngine.Object FindSceneObject(string className)
    {
        Type t = FindTypeByName(className);
        if (t == null) return null;
        return FindAnyObjectByType(t, FindObjectsInactive.Include);
    }

    // Their HeatLamp caches the Light in Start(). If the lamp object was
    // inactive at scene load, Start never ran and TurnLight lit nothing.
    // Force the real Light to match their isLight flag ourselves.
    private void ForceLampLight(UnityEngine.Object lamp)
    {
        Component comp = lamp as Component;
        if (comp == null) return;
        Type t = lamp.GetType();
        FieldInfo fIs = t.GetField("isLight", BindingFlags.Instance | BindingFlags.NonPublic);
        bool on = fIs == null || (bool)fIs.GetValue(lamp);

        // bring the lamp object back so their Start/wiring runs from now on
        if (on && !comp.gameObject.activeSelf) comp.gameObject.SetActive(true);

        Light l = comp.GetComponentInChildren<Light>(true);
        if (l != null)
        {
            // if the Light sits on the SAME object as the script, only
            // disable the component - never deactivate the script object
            if (l.gameObject != comp.gameObject) l.gameObject.SetActive(on);
            l.enabled = on;
        }

        // their TurnLight only forwards to ConditionController when its
        // Start ran; if it did not, toggle the condition here instead
        FieldInfo fCond = t.GetField("condition", BindingFlags.Instance | BindingFlags.NonPublic);
        if (fCond != null && fCond.GetValue(lamp) == null)
            CallTheirMethod("ConditionController", "SetConditionHeat");
    }
    // ---- visibility: condition buttons show ONLY at the beaker table ----
    private void UpdateConditionPanel(bool shown, bool stirOnly)
    {
        if (conditionPanelRect == null) return;
        conditionPanelRect.gameObject.SetActive(shown && showConditionButtons);
        if (!shown || !showConditionButtons) return;

        Transform heatButton = conditionPanelRect.Find("BtnHeat");
        if (heatButton != null && heatButton.gameObject.activeSelf == stirOnly)
            heatButton.gameObject.SetActive(!stirOnly);

        Transform electrolysisButton = conditionPanelRect.Find("BtnElectrolysis");
        if (electrolysisButton != null && electrolysisButton.gameObject.activeSelf == stirOnly)
            electrolysisButton.gameObject.SetActive(!stirOnly);
    }

    private void BuildSideSwitch(Transform parent)
    {
        GameObject go = new GameObject("SideSwitch");
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        BuildArrow(rt, "ArrowLeft", true, new Vector2(40f, 0f), new Vector2(0f, 0.5f));
        BuildArrow(rt, "ArrowRight", false, new Vector2(-40f, 0f), new Vector2(1f, 0.5f));
    }

    private void BuildArrow(Transform parent, string name, bool left, Vector2 offset, Vector2 anchor)
    {
        // plain Button + Image under the SideSwitch container: no fade
        // layer, no CanvasGroup - SetActive decides visibility, onClick
        // does the work. Swap arrowSpriteLeft/arrowSpriteRight in the
        // inspector for your own image; the built-in chevron is default.
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = offset;
        rt.sizeDelta = new Vector2(Mathf.Max(28f, arrowButtonSize), Mathf.Max(28f, arrowButtonSize));

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(24);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.03f, 0.05f, 0.07f, 0.72f);
        bg.raycastTarget = true;   // plain Button: the Image is its target graphic

        GameObject icon = new GameObject("Arrow");
        RectTransform iconRect = icon.AddComponent<RectTransform>();
        iconRect.SetParent(go.transform, false);
        iconRect.anchorMin = new Vector2(0.5f, 0.5f);
        iconRect.anchorMax = new Vector2(0.5f, 0.5f);
        iconRect.sizeDelta = new Vector2(Mathf.Max(18f, arrowButtonSize * 0.55f), Mathf.Max(18f, arrowButtonSize * 0.55f));
        Image img = icon.AddComponent<Image>();
        img.sprite = left
            ? (arrowSpriteLeft != null ? arrowSpriteLeft : ArrowSprite(true))
            : (arrowSpriteRight != null ? arrowSpriteRight : ArrowSprite(false));
        img.color = Color.white;
        img.raycastTarget = false;

        if (left)
        {
            arrowLeftRect = rt;
            arrowLeftImage = img;
        }
        else
        {
            arrowRightRect = rt;
            arrowRightImage = img;
        }

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(delegate { OnSideArrowClicked(left); });
    }

    // The table panel: selected bottle + pipet/beaker readout + TWO amount
    // steppers + the HÚT / BƠM buttons. Built with the rest of the UI
    // (BuildUiNow); sits in the hierarchy faded out until the player enters
    // the table camera.
    //
    // LAYOUT: computed row bands, top to bottom, so nothing can overlap:
    //   band 0   title (bottle name)           h 30
    //   band 1   info readout (ml lines)        h 72
    //   band 2   HÚT row: label [-] amount [+]  h 40
    //   band 3   BƠM row: label [-] amount [+]  h 40
    //   band 4   [ HÚT ]  [ BƠM ] big buttons  h 46
    // Panel: 300 wide, bands + padding = 250 tall.
    // THE extract/dispense widget, compact in the bottom-right corner:
    // ONE ml input field on top, HÚT + BƠM side by side under it, sitting
    // just above the DROP button. One card, one shared field, two buttons -
    // their SelectBottle's exact design, at corner size.
    // THE extract/dispense widget - the user's sketch, exactly:
    //   [====== ml input ======]
    //   [ HÚT ]  [ BƠM ]
    // Three boxes in the bottom-right corner, ABOVE the DROP button. No
    // card around them, no title, no readout. SMALL default sizes: the
    // big 140px squares were complained about ("TOO FUCKING BIG"), so the
    // pair now defaults to 76px squares - every size is a serialized field.
    private void BuildTablePanel(Transform parent)
    {
        GameObject host = new GameObject("TablePanel");
        RectTransform rt = host.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        // above DROP: DROP sits at y=20, height 62 -> widget starts 92.
        rt.anchoredPosition = new Vector2(-20f, 92f);
        float barW = Mathf.Max(120f, inputBarWidth);
        float barH = Mathf.Max(28f, inputBarHeight);
        float btn = Mathf.Clamp(actionButtonSize, 40f, 160f);
        float gap = Mathf.Max(6f, actionButtonGap);
        float pairW = btn * 2f + gap;
        float panelW = Mathf.Max(barW, pairW);

        rt.sizeDelta = new Vector2(panelW, barH + 14f + btn);
        tablePanelRect = rt;
        tableGroup = host.AddComponent<CanvasGroup>();
        tableGroup.alpha = 0f;
        tableGroup.interactable = false;
        tableGroup.blocksRaycasts = false;

        // THE ml INPUT BAR - full width, on top. The player TYPES the
        // number; both HÚT and BƠM read it. Empty shows their default
        // (defaultSuckAmount) as the placeholder. Digits only (both the
        // ContentType AND a validate guard), Enter commits, Escape clears.
        GameObject box = new GameObject("AmountInput");
        RectTransform br = box.AddComponent<RectTransform>();
        br.SetParent(rt, false);
        br.anchorMin = new Vector2(0f, 1f);
        br.anchorMax = new Vector2(1f, 1f);
        br.pivot = new Vector2(0.5f, 1f);
        br.anchoredPosition = new Vector2(0f, 0f);
        br.sizeDelta = new Vector2(0f, barH);

        Image fieldBg = box.AddComponent<Image>();
        fieldBg.sprite = RoundedSprite(10);
        fieldBg.type = Image.Type.Sliced;
        fieldBg.color = new Color(0.09f, 0.12f, 0.16f, 0.97f);
        fieldBg.raycastTarget = true;   // clicking the bar focuses it (fallback path)

        InputField inp = box.AddComponent<InputField>();
        inp.targetGraphic = fieldBg;
        inp.contentType = InputField.ContentType.IntegerNumber;   // digits only
        inp.caretColor = Color.white;
        inp.selectionColor = new Color(0.29f, 0.67f, 1f, 0.55f);
        inp.caretBlinkRate = 1.2f;   // visible blink = visible focus feedback
        // double guard: ContentType AND validate - some IMEs/keyboards
        // slip non-digits past ContentType alone
        inp.onValidateInput = delegate (string text, int charIndex, char addedChar)
        {
            return (addedChar >= '0' && addedChar <= '9') ? addedChar : '\0';
        };
        inp.textComponent = MakeText(box.transform, "", 22, new Color(0.92f, 0.96f, 1f), TextAnchor.MiddleCenter);
        if (inp.textComponent != null)
        {
            RectTransform tx = inp.textComponent.rectTransform;
            tx.anchorMin = new Vector2(0f, 0f);
            tx.anchorMax = new Vector2(1f, 1f);
            tx.offsetMin = new Vector2(14f, 0f);
            tx.offsetMax = new Vector2(-14f, 0f);
            tx.pivot = new Vector2(0.5f, 0.5f);
        }
        // the hint is its OWN label: uGUI disables the placeholder while the
        // value is non-empty, so making the placeholder the SAME graphic as
        // the value label (the old design) hid the typed digits
        float hintDefault = Mathf.Max(1f, pipet != null ? pipet.defaultSuckAmount : 1f);
        Text hintLabel = MakeText(box.transform, Mathf.RoundToInt(hintDefault) + " ml",
            22, new Color(0.55f, 0.62f, 0.7f), TextAnchor.MiddleCenter);
        if (hintLabel != null)
        {
            RectTransform hr = hintLabel.rectTransform;
            hr.anchorMin = new Vector2(0f, 0f);
            hr.anchorMax = new Vector2(1f, 1f);
            hr.offsetMin = new Vector2(14f, 0f);
            hr.offsetMax = new Vector2(-14f, 0f);
            hr.pivot = new Vector2(0.5f, 0.5f);
        }
        inp.placeholder = hintLabel;
        // the field NEVER edits itself: its own key chain (OnUpdateSelected)
        // drains the legacy IMGUI event queue, which is empty in an
        // Input-System-only project - DriveAmountFieldTyping is the keyboard
        inp.readOnly = true;
        amountInput = inp;
        // Enter = commit the typed number (de-focus, keep the value);
        // Escape = clear back to the hint default. Both are handled by
        // DriveAmountFieldTyping (the old onEndEdit listener called legacy
        // Input.GetKeyDown, which THROWS in an Input-System-only project).
        inp.onSubmit.AddListener(delegate { inp.DeactivateInputField(); });

        // HÚT + BƠM: two SMALL square buttons side by side under the bar.
        // The pair spans the bar's width: 2*btn + gap <= barW centers them.
        float leftX = (panelW - pairW) * 0.5f;
        suckRect = BuildSquareActionButton(rt, "BtnSuck", "HÚT", leftX, btn);
        pourRect = BuildSquareActionButton(rt, "BtnPour", "BƠM", leftX + btn + gap, btn);
    }

    // One of the two square action buttons. x = left edge from the group's
    // left side; size = the square's width AND height (serialized field).
    private RectTransform BuildSquareActionButton(RectTransform parent, string name, string label, float x, float size)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(x, 0f);
        rt.sizeDelta = new Vector2(size, size);

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(12);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.18f, 0.42f, 0.24f, 0.95f);
        bg.raycastTarget = true;

        int labelSize = Mathf.Clamp(Mathf.RoundToInt(size * 0.28f), 14, 34);
        MakeText(go.transform, label, labelSize, Color.white, TextAnchor.MiddleCenter);

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.ColorTint;
        if (name == "BtnSuck")
        {
            suckButtonImage = bg;
            btn.onClick.AddListener(delegate { OnSuckClicked(); });
        }
        else
        {
            pourButtonImage = bg;
            btn.onClick.AddListener(delegate { OnPourClicked(); });
        }
        return rt;
    }


    // One button for the panel: steppers are 40x40 squares, the two big
    // action buttons 132x46. Height is a parameter so each row's buttons
    // stay inside that row's band - nothing overlaps.
    private GameObject BuildPanelButton(RectTransform parent, string name, string label,
        Vector2 pos, float width, float height)
    {
        GameObject go = new GameObject(name);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(width, height);

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(12);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.14f, 0.18f, 0.22f, 0.95f);
        bg.raycastTarget = true;

        Text t = MakeText(rt, label, 17, Color.white, TextAnchor.MiddleCenter);
        if (t != null) t.raycastTarget = false;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        if (name == "BtnPickupConfirm") btn.onClick.AddListener(delegate { OnPickupConfirmClicked(); });
        if (name == "BtnPickupCancel") btn.onClick.AddListener(delegate { OnPickupCancelClicked(); });

        return go;
    }

    // ---- the pickup confirmation popup (built once, hidden by default) ----
    //
    // A small two-button card that appears next to a tapped rack item:
    //   NHẶT   (pick it up - their public AddItem)
    //   BỎ QUA (dismiss)
    // 220x84, built at the panel's build time so it exists in the
    // hierarchy like every other HUD part (movable, editable).
    private void BuildPickupPopup(Transform parent)
    {
        GameObject go = new GameObject("PickupPopup");
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(220f, 84f);
        pickupPopupRect = rt;
        popupGroup = go.AddComponent<CanvasGroup>();
        popupGroup.alpha = 0f;
        popupGroup.interactable = false;
        popupGroup.blocksRaycasts = false;

        Image bg = go.AddComponent<Image>();
        bg.sprite = RoundedSprite(14);
        bg.type = Image.Type.Sliced;
        bg.color = new Color(0.03f, 0.05f, 0.07f, 0.92f);
        bg.raycastTarget = false;

        // title band (top 32px of the card)
        popupTitle = MakeText(rt, "Vật phẩm", 16, new Color(1f, 0.95f, 0.7f), TextAnchor.MiddleCenter);
        if (popupTitle != null)
        {
            RectTransform tr = popupTitle.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.anchoredPosition = new Vector2(0f, -8f);
            tr.sizeDelta = new Vector2(-20f, 30f);
            popupTitle.raycastTarget = false;
        }

        // two buttons, 92 wide each, one 10px gutter, 12 side margins (fits 220)
        GameObject confirm = BuildPanelButton(rt, "BtnPickupConfirm", "NHẶT",
            new Vector2(-51f, -57f), 92f, 38f);
        GameObject cancel = BuildPanelButton(rt, "BtnPickupCancel", "BỎ QUA",
            new Vector2(51f, -57f), 92f, 38f);
        pickupConfirmRect = confirm != null ? confirm.GetComponent<RectTransform>() : null;
        pickupCancelRect = cancel != null ? cancel.GetComponent<RectTransform>() : null;

        // the two buttons get their accent colors after BuildPanelButton
        // made them (confirm green, cancel neutral)
        if (confirm != null)
        {
            Image ci = confirm.GetComponent<Image>();
            if (ci != null) ci.color = new Color(0.16f, 0.36f, 0.22f, 0.95f);
        }
        if (cancel != null)
        {
            Image ci = cancel.GetComponent<Image>();
            if (ci != null) ci.color = new Color(0.20f, 0.24f, 0.28f, 0.95f);
        }
    }

    // Finds a child of the panel by name (used right after building it).
    private RectTransform FindInPanel(string childName)
    {
        if (tablePanelRect == null) return null;
        Transform t = tablePanelRect.Find(childName);
        return t != null ? t as RectTransform : null;
    }

    private void ApplySafeArea()
    {
        if (root == null || Screen.width <= 0 || Screen.height <= 0) return;
        Rect sa = Screen.safeArea;
        root.anchorMin = new Vector2(sa.x / Screen.width, sa.y / Screen.height);
        root.anchorMax = new Vector2((sa.x + sa.width) / Screen.width, (sa.y + sa.height) / Screen.height);
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
    }
    #endregion

    #region Custom sprites (optional overrides)

    // Fills any empty custom-sprite field from Assets/Resources/ChemistryHUD/.
    // File names are fixed so a HUD with nothing to drag onto (auto-spawned
    // or prefab) can still get custom art; manually dragged sprites win.
    private void LoadCustomSprites()
    {
        if (!loadSpritesFromResources) return;

        if (slotSprite == null)         slotSprite = Resources.Load<Sprite>("ChemistryHUD/Slot");
        if (slotFillSprite == null)     slotFillSprite = Resources.Load<Sprite>("ChemistryHUD/SlotFill");
        if (keycapSprite == null)       keycapSprite = Resources.Load<Sprite>("ChemistryHUD/Keycap");
        if (pickupBadgeSprite == null)  pickupBadgeSprite = Resources.Load<Sprite>("ChemistryHUD/PickupBadge");
        if (dropButtonSprite == null)   dropButtonSprite = Resources.Load<Sprite>("ChemistryHUD/DropButton");
        if (cardSprite == null)         cardSprite = Resources.Load<Sprite>("ChemistryHUD/Card");
        if (glowSprite == null)         glowSprite = Resources.Load<Sprite>("ChemistryHUD/Glow");
        if (arrowSpriteLeft == null)    arrowSpriteLeft = Resources.Load<Sprite>("ChemistryHUD/ArrowLeft");
        if (arrowSpriteRight == null)   arrowSpriteRight = Resources.Load<Sprite>("ChemistryHUD/ArrowRight");
        if (heatSprite == null)          heatSprite = Resources.Load<Sprite>("ChemistryHUD/Heat");
        if (electrolysisSprite == null)  electrolysisSprite = Resources.Load<Sprite>("ChemistryHUD/Electrolysis");
        if (stirSprite == null)          stirSprite = Resources.Load<Sprite>("ChemistryHUD/Stir");
    }

    // Applies a custom sprite if set, otherwise the generated fallback.
    // Custom art is shown exactly as drawn (white tint); only the generated
    // fallbacks get the palette colors. Sliced only when the sprite actually
    // has a border (a custom sprite without 9-slicing stays Simple so it is
    // not mangled).
    private static void ApplySprite(Image img, Sprite custom, Sprite fallback, Color fallbackColor)
    {
        img.sprite = custom != null ? custom : fallback;
        bool sliced = custom == null || custom.border != Vector4.zero;
        img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        img.color = custom != null ? Color.white : fallbackColor;
        img.raycastTarget = false;
    }
    #endregion

    #region Generated sprites (fallback art)

    private static readonly Dictionary<int, Sprite> roundedCache = new Dictionary<int, Sprite>();

    // Rounded white rectangle with a sliced border, generated per radius so
    // every UI part gets its own corner size without any asset on disk.
    // Fallback icons for the condition buttons when no custom sprite is
    // set: a flame (HEAT), a bolt (ELECTROLYSIS), a swirl (STIR) - drawn
    // into a texture like every other generated fallback in this HUD.
    private static readonly Dictionary<string, Sprite> conditionIconCache = new Dictionary<string, Sprite>();

    private static Sprite ConditionIconSprite(string name)
    {
        Sprite cached;
        if (conditionIconCache.TryGetValue(name, out cached) && cached != null)
            return cached;

        int s = 64;
        Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color clear = new Color(0, 0, 0, 0);
        Color hot = new Color(1f, 0.55f, 0.15f);
        Color bolt = new Color(0.55f, 0.8f, 1f);
        Color swirl = new Color(0.6f, 0.9f, 0.7f);

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                Color col = clear;
                if (name == "BtnHeat")
                {
                    // yy = 0 ở đỉnh, yy = 1 ở đáy để ngọn lửa nhọn lên trên
                    float cx = s * 0.5f;
                    float w = Mathf.Abs(x - cx) / (float)s;
                    float yy = 1f - y / (float)s;
                    if (yy > 0.12f && yy < 0.90f && w < (yy - 0.1f) * 0.42f) col = hot;
                    if (yy > 0.35f && yy < 0.88f && w < (yy - 0.35f) * 0.18f) col = new Color(1f, 0.85f, 0.4f);
                }
                else if (name == "BtnElectrolysis")
                {
                    float cx = s * 0.5f;
                    bool inBolt = (x > cx - 6 && x < cx + 6 && y > s * 0.75f)
                               || (x > cx + 4 && x < cx + 16 && y > s * 0.45f && y < s * 0.75f)
                               || (x > cx - 8 && x < cx + 4 && y > s * 0.25f && y < s * 0.45f)
                               || (x > cx - 6 && x < cx + 6 && y < s * 0.25f);
                    if (inBolt) col = bolt;
                }
                else
                {
                    float dx = x - s * 0.5f, dy = y - s * 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx);
                    float spiral = Mathf.Sin((r / s * 12f + a * 2f) * Mathf.PI);
                    if (r < s * 0.42f && spiral > 0.55f) col = swirl;
                }
                tex.SetPixel(x, y, col);
            }
        }
        tex.Apply();
        tex.name = "ChemistryHUD_" + name + "_icon";

        Sprite sp = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 64f);
        conditionIconCache[name] = sp;
        return sp;
    }

    private static Sprite RoundedSprite(int radius)
    {
        radius = Mathf.Clamp(radius, 1, 30);
        Sprite sp;
        if (roundedCache.TryGetValue(radius, out sp) && sp != null) return sp;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color fill = Color.white;
        Color empty = new Color(1f, 1f, 1f, 0f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int nx = Mathf.Min(x, size - 1 - x);
                int ny = Mathf.Min(y, size - 1 - y);
                bool inside;
                if (nx >= radius || ny >= radius) inside = true;
                else
                {
                    int dx = radius - nx;
                    int dy = radius - ny;
                    inside = dx * dx + dy * dy <= radius * radius;
                }
                tex.SetPixel(x, y, inside ? fill : empty);
            }
        }
        tex.Apply();

        sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f),
            100f, 0u, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        roundedCache[radius] = sp;
        return sp;
    }

    private static Sprite circleSprite;

    // Hard circle with a soft edge, for the substance color swatch.
    private static Sprite CircleSprite()
    {
        if (circleSprite != null) return circleSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - (size - 1) * 0.5f;
                float dy = y - (size - 1) * 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.5f);
                float a = d <= 0.90f ? 1f : Mathf.Clamp01((1f - d) / 0.10f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();

        circleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return circleSprite;
    }

    private static Sprite generatedGlowSprite;

    // Radial falloff, for the soft glow behind the selected slot.
    private static Sprite GlowSprite()
    {
        if (generatedGlowSprite != null) return generatedGlowSprite;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - (size - 1) * 0.5f;
                float dy = y - (size - 1) * 0.5f;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.5f));
                float a = 1f - d;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        tex.Apply();

        generatedGlowSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return generatedGlowSprite;
    }

    private static Sprite leftArrowSprite;
    private static Sprite rightArrowSprite;

    // A solid triangle for the side arrows (points left or right). White,
    // tinted by the Image; edges are 2x2 supersampled so they stay smooth.
    private static Sprite ArrowSprite(bool left)
    {
        Sprite cached = left ? leftArrowSprite : rightArrowSprite;
        if (cached != null) return cached;

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        float apexX = left ? 12f : 52f;
        float baseX = left ? 52f : 12f;
        Vector2 a = new Vector2(apexX, 32f);
        Vector2 b = new Vector2(baseX, 11f);
        Vector2 c = new Vector2(baseX, 53f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float coverage = 0f;
                for (int sx = 0; sx < 2; sx++)
                    for (int sy = 0; sy < 2; sy++)
                        if (PointInTriangle(new Vector2(x + 0.25f + 0.5f * sx, y + 0.25f + 0.5f * sy), a, b, c))
                            coverage += 0.25f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, coverage));
            }
        }
        tex.Apply();

        Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        if (left) leftArrowSprite = sp; else rightArrowSprite = sp;
        return sp;
    }

    private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
        float d2 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
        float d3 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
        bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
        bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hasNeg && hasPos);
    }

    private static Font GetUiFont()
    {
        Font f = null;
        try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (f == null)
        {
            try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        }
        return f;
    }
    #endregion
}
