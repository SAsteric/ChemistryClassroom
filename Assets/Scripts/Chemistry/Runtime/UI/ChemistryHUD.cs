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
/// FILE MAP - one class, split into partial files (same ChemistryHUD class,
/// same serialized fields; ChemistryHUD.cs keeps the name Unity serializes,
/// so nothing in any scene or prefab needs re-wiring):
///   THIS FILE (ChemistryHUD.cs): inspector settings, UI references, team
///                             links, runtime state, lifecycle, reading
///                             the team's state
///   ChemistryHUD.Updates.cs : per-frame updates - slots, card, indicator,
///                             drop button, side arrows, toasts
///   ChemistryHUD.Input.cs   : the one input route for PC + mobile (Event-
///                             System repair, world taps, ml typing)
///   ChemistryHUD.TablePanel.cs : extract/dispense UI - bottle selection,
///                             pickup popup, SUCK / BƠM amounts
///   ChemistryHUD.Outline.cs : selection + hover outlines (shell + brackets)
///   ChemistryHUD.Actions.cs : equip / drop / onClick re-wiring / sounds
///   ChemistryHUD.Build.cs   : BuildUiNow + the core Build* methods
///   ChemistryHUD.Widgets.cs : condition panel / side arrows / table panel
///                             / popup builders + small helpers
///   ChemistryHUD.Sprites.cs : custom sprite loading + generated art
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


[AddComponentMenu("Chemistry/Chemistry HUD")]
[DisallowMultipleComponent]
public partial class ChemistryHUD : MonoBehaviour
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
    [Tooltip("Crosshair ở giữa màn hình. HUD tự ẩn nó khi vào bàn (isOnTable) và hiện lại khi rời bàn. Bỏ trống = tự tìm object tên 'CrossHair'.")]
    public GameObject crosshair;
    [Tooltip("Ẩn crosshair khi ngồi ở bàn pha chế (mặc định BẬT). Tắt nếu team đã tự quản lý crosshair của họ.")]
    public bool hideCrosshairAtTable = true;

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
    [SerializeField] private RectTransform takeRect;      // LẤY button (take the selected bottle back into the inventory)
    [SerializeField] private Image takeButtonImage;       // the LẤY button's Image (swap its sprite here)
    [SerializeField] private RectTransform placeRect;     // ĐẶT button (place the equipped inventory item onto the display rack)
    [SerializeField] private Image placeButtonImage;      // the ĐẶT button's Image (swap its sprite here)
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
    private BeakerController hudBeakerSelection;  // the tapped beaker (outline target)
    private Component outlinedBeaker;             // beaker selection outline painted by the HUD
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
    private FieldInfo fOnEquipment;        // PlayerController.onEquipment (machine zoom, side arrows)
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
    private bool? prevCam1, prevCam2, prevCamDisplay;   // view-switch detection (ends selection highlights)
    private bool machineZoom;      // camera is on the heatlamp / electrolysis close-up: the inventory hides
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

        ChemistryHUD[] all = FindObjectsByType<ChemistryHUD>(FindObjectsInactive.Include);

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
        bool? cam1 = null, cam2 = null, display = null, equipment = null;
        ReadCamState(ref cam1, ref cam2, ref display, ref equipment);

        // Machine close-up (the heatlamp / the electrolysis machine): the
        // inventory hides itself until the view leaves the machine. The
        // left arrow (back to cam2) brings it straight back.
        machineZoom = equipment == true;

        // A view switch - their keyboard arrows, our HUD arrows, the
        // machine zoom - is "another action" too: every selection
        // highlight ends with it. Only HÚT / BƠM (extract / dispense)
        // keep a selection alive.
        if (prevCam1 != null &&
            (cam1 != prevCam1 || cam2 != prevCam2 || display != prevCamDisplay))
        {
            ClearBottleSelection();
            ClearBeakerSelection();
        }
        prevCam1 = cam1; prevCam2 = cam2; prevCamDisplay = display;

        UpdateSideButtons(showSideButtons && onTable && !dormant,
            CanMoveLeft(cam1, cam2, display, equipment), CanMoveRight(cam1, cam2, display, equipment));

        SyncCrosshairToTableState(onTable);

        bool atRack = player != null && player.isOnDisplayRackSide;
        // Show the extract/dispense panel at the display rack and table 1
        // (hidden on table2 and while zoomed on its machines).
        UpdateTablePanel(onTable && !dormant && cam2 != true && equipment != true);
        // condition buttons where the BEAKER is: any table seat except the
        // display rack (bottom-left corner, opposite the extract widget)
        UpdateConditionPanel(onTable && !dormant && !atRack, stirOnly: cam1 == true);

        if (player != null && !player.isOnTable && !player.isOnDisplayRackSide)
        {
            if (hudSelection != null || outlinedBottle != null) ClearBottleSelection();
            if (hudBeakerSelection != null || outlinedBeaker != null) ClearBeakerSelection();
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
        fInventory = t.GetField("inventory", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        fEquipped = t.GetField("currentEquippedItem", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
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

}
