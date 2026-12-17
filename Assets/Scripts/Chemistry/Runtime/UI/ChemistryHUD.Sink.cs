using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public partial class ChemistryHUD : MonoBehaviour
{
    // Existing inspector fields are retained for compatibility.
    [Header("Bồn rửa / Rửa dụng cụ")]
    [SerializeField] private bool showSinkWashButton = true;
    [SerializeField] private LabTapWater sinkTapOverride;
    [SerializeField] private BeakerController sinkBeakerOverride;
    [SerializeField] private Vector2 sinkWashButtonSize = new Vector2(168f, 64f);
    [SerializeField] private Vector2 sinkWashButtonPosition = new Vector2(-20f, 92f);
    [SerializeField] private Sprite sinkWashButtonSprite;
    [SerializeField] private bool hideLegacySinkWashButtons = true;
    [SerializeField] private GameObject[] legacySinkWashControls;
    [Tooltip("Bỏ trống để tự tìm vùng trigger BottleInSink gần vòi nước.")]
    [SerializeField] private Collider sinkZoneOverride;
    [Tooltip("Khoảng cách tối thiểu giữa các dụng cụ khi đặt xuống (m).")]
    [SerializeField, Min(.05f)] private float sinkItemSpacing = .10f;

    private RectTransform sinkWashPanel;
    private Button sinkDropAll, sinkWashButton, sinkPickupAll;
    private Text sinkWashLabel;
    private LabTapWater sinkActiveTap;
    private Collider sinkZone;
    private bool sinkWasOpen, sinkBatchWashing, sinkAwaitingWash;
    private float sinkNextScan;
    private readonly List<PickupItem> sinkItems = new List<PickupItem>();
    private readonly Queue<Component> sinkWashQueue = new Queue<Component>();
    private int sinkWashedCount, sinkSkippedCount;

    private bool SinkMode => showSinkWashButton && player != null && player.isUsingSink && !dormant;
    private bool SinkBusy => sinkBatchWashing || (sinkActiveTap != null && sinkActiveTap.IsWashing);
    private void UpdateSinkControls()
    {
        // Complete an in-progress rinse even if the player exits the view;
        // cancel the remaining queue rather than washing unattended items.
        if (!SinkMode || canvas == null)
        {
            if (sinkWashPanel != null) sinkWashPanel.gameObject.SetActive(false);
            sinkWasOpen = false;
            sinkWashQueue.Clear();
            sinkBatchWashing = false;
            sinkAwaitingWash = false;
            return;
        }
        Transform parent = root != null ? (Transform)root : canvas.transform;
        if (sinkWashPanel == null || sinkWashPanel.parent != parent) BuildSinkWashButton(parent);
        if (sinkWashPanel == null) return;
        if (!sinkWasOpen)
        {
            sinkWasOpen = true;
            sinkNextScan = 0f;
            if (hideLegacySinkWashButtons) HideOldSinkWashButtons();
        }
        if (Time.unscaledTime >= sinkNextScan)
        {
            sinkNextScan = Time.unscaledTime + .2f;
            if (!SinkBusy) ResolveSinkWashTargets();
            ScanSinkItems();
        }
        TickSinkBatch();
        int carried = CountCarriedSinkItems();
        int washable = 0;
        foreach (PickupItem item in sinkItems) if (WashableItem(item) != null) washable++;
        // The existing scene also supports stationary beakers in the sink.
        foreach (BeakerController candidate in FindObjectsByType<BeakerController>())
            if (candidate != null && candidate.gameObject.scene == gameObject.scene &&
                candidate.isAtSinkArea && candidate.GetComponentInParent<PickupItem>() == null &&
                IsContainerInSink(candidate,sinkZone)) washable++;
        bool ready = sinkZone != null;
        bool busy = SinkBusy;
        if (busy && PickupPopupIsOpen) ClosePickupPopup();
        sinkDropAll.interactable = ready && !busy && carried > 0;
        sinkWashButton.interactable = ready && !busy && sinkActiveTap != null &&
            sinkActiveTap.IsConfigured && washable > 0;
        sinkPickupAll.interactable = ready && !busy && sinkItems.Count > 0 && InventoryHasSpace();
        sinkWashLabel.text = busy ? "ĐANG RỬA..." : "RỬA TẤT CẢ";
        // No inventory/sink counters and no extra status box.
        // Only the original button labels remain; errors use the existing toast.
        if (!sinkWashPanel.gameObject.activeSelf) sinkWashPanel.gameObject.SetActive(true);
    }
    private void BuildSinkWashButton(Transform parent)
    {
        if (uiFont == null) uiFont = GetUiFont();
        if (uiFont == null) return;
        if (sinkWashPanel != null) Destroy(sinkWashPanel.gameObject);
        // Preserve the old SinkWashPanel anchor, exact size and wash-button sprite.
        GameObject go = new GameObject("SinkWashPanel", typeof(RectTransform));
        sinkWashPanel = (RectTransform)go.transform;
        sinkWashPanel.SetParent(parent, false);
        sinkWashPanel.anchorMin = sinkWashPanel.anchorMax = new Vector2(1f, 0f);
        sinkWashPanel.pivot = new Vector2(1f, 0f);
        sinkWashPanel.anchoredPosition = sinkWashButtonPosition;
        sinkWashPanel.sizeDelta = new Vector2(Mathf.Max(100f, sinkWashButtonSize.x),
            Mathf.Max(40f, sinkWashButtonSize.y));
        sinkWashButton = CreateSinkButton("BtnWashBeaker", "RỬA TẤT CẢ", 0f, OnSinkWashClicked, out sinkWashLabel);
        // Two new buttons use the same sprite and colors as the existing wash button.
        sinkDropAll = CreateSinkButton("BtnDropSinkAll", "ĐẶT TẤT CẢ", 0f, OnSinkDropAll, out _);
        sinkPickupAll = CreateSinkButton("BtnPickupSinkAll", "NHẶT TẤT CẢ", 0f, OnSinkPickupAll, out _);
        // A compact two-column row immediately above the original wash button.
        RectTransform drop = (RectTransform)sinkDropAll.transform;
        RectTransform pickup = (RectTransform)sinkPickupAll.transform;
        float h = sinkWashPanel.sizeDelta.y;
        drop.anchorMin = new Vector2(0f,1f); drop.anchorMax = new Vector2(.5f,1f);
        drop.offsetMin = new Vector2(0f,6f); drop.offsetMax = new Vector2(-3f,6f+h);
        pickup.anchorMin = new Vector2(.5f,1f); pickup.anchorMax = new Vector2(1f,1f);
        pickup.offsetMin = new Vector2(3f,6f); pickup.offsetMax = new Vector2(0f,6f+h);
        go.SetActive(false);
    }
    private Button CreateSinkButton(string name, string label, float x,
        UnityEngine.Events.UnityAction action, out Text text)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(sinkWashPanel,false);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(x,0f); rt.offsetMax = new Vector2(x,0f);
        Image bg = go.GetComponent<Image>();
        ApplySprite(bg,sinkWashButtonSprite,RoundedSprite(12),new Color(.16f,.34f,.52f,.95f));
        bg.raycastTarget = true;
        Button button = go.GetComponent<Button>();
        button.targetGraphic = bg;
        button.transition = Selectable.Transition.ColorTint;
        button.onClick.AddListener(action);
        text = MakeText(rt,label,20,Color.white,TextAnchor.MiddleCenter);
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 10; text.resizeTextMaxSize = 20;
        text.rectTransform.offsetMin = new Vector2(8f,4f);
        text.rectTransform.offsetMax = new Vector2(-8f,-4f);
        return button;
    }
    private void ResolveSinkWashTargets()
    {
        if (player == null || SinkBusy) return;
        Vector3 pos = player.cam != null ? player.cam.transform.position : player.transform.position;
        sinkActiveTap = sinkTapOverride;
        if (sinkActiveTap == null)
        {
            float best = float.PositiveInfinity;
            foreach (LabTapWater tap in FindObjectsByType<LabTapWater>())
            {
                if (tap == null || tap.gameObject.scene != gameObject.scene || !tap.isActiveAndEnabled || !tap.IsConfigured) continue;
                float d = (tap.transform.position - pos).sqrMagnitude;
                if (d < best) { best = d; sinkActiveTap = tap; }
            }
        }
        sinkZone = sinkZoneOverride;
        if (sinkZone == null)
        {
            Vector3 target = sinkActiveTap != null ? sinkActiveTap.transform.position : pos;
            float best = float.PositiveInfinity;
            foreach (GameObject go in GameObject.FindGameObjectsWithTag("BottleInSink"))
            {
                if (go.scene != gameObject.scene) continue;
                foreach (Collider zone in go.GetComponentsInChildren<Collider>())
                {
                    if (!zone.enabled || !zone.isTrigger) continue;
                    float d = (zone.bounds.center - target).sqrMagnitude;
                    if (d < best) { best = d; sinkZone = zone; }
                }
            }
        }
    }
    private static bool IsContainerInSink(Component target, Collider zone)
    {
        if (target == null || zone == null || !zone.enabled || !target.gameObject.activeInHierarchy) return false;
        PickupItem item = target.GetComponentInParent<PickupItem>();
        Transform holder = item != null ? item.transform : target.transform;
        foreach (Collider c in holder.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger || !c.bounds.Intersects(zone.bounds)) continue;
            // Exact overlap for the convex trigger and pickup colliders in Map.
            if (Physics.ComputePenetration(zone,zone.transform.position,zone.transform.rotation,
                c,c.transform.position,c.transform.rotation,out _,out _)) return true;
        }
        return false;
    }
    private static Component WashableItem(PickupItem item)
    {
        if (item == null) return null;
        var bk = item.GetComponentInChildren<BeakerController>(true);
        if (bk != null) return bk;
        var sample = item.GetComponentInChildren<SampleReceive>(true);
        return sample != null && (sample.CompareTag("SampleDish") || sample.CompareTag("SampleGasBottle")) ? sample : null;
    }
    private bool InInventory(PickupItem item)
    {
        PickupItem[] slots = InventorySlots();
        if (slots == null || item == null) return false;
        foreach (var slot in slots) if (slot == item) return true;
        return false;
    }
    private int CountCarriedSinkItems()
    {
        int count = 0;
        var slots = InventorySlots();
        if (slots != null) foreach (var item in slots) if (WashableItem(item) != null) count++;
        return count;
    }
    private void ScanSinkItems()
    {
        sinkItems.Clear();
        if (sinkZone == null) return;
        foreach (PickupItem item in FindObjectsByType<PickupItem>())
        {
            if (item == null || item.gameObject.scene != gameObject.scene || InInventory(item)) continue;
            Component target = WashableItem(item);
            if (target != null && IsContainerInSink(target, sinkZone)) sinkItems.Add(item);
        }
    }
    private bool TryFindSinkDropPoint(List<Vector3> occupied, out Vector3 point)
    {
        point = Vector3.zero;
        if (sinkZone == null) return false;
        Bounds b = sinkZone.bounds;
        // First try the true center of BottleInSink, then symmetric offsets.
        // Never start at the corner of the 3x3 grid.
        Vector3 center = b.center;
        float dx = Mathf.Min(sinkItemSpacing, b.extents.x * .55f);
        float dz = Mathf.Min(sinkItemSpacing, b.extents.z * .55f);
        var offsets = new[] { Vector2.zero, new Vector2(-dx,0), new Vector2(dx,0),
            new Vector2(0,-dz), new Vector2(0,dz), new Vector2(-dx,-dz),
            new Vector2(dx,dz), new Vector2(-dx,dz), new Vector2(dx,-dz) };
        foreach (Vector2 offset in offsets)
        {
            Vector3 p = center + new Vector3(offset.x,0f,offset.y);
            if ((sinkZone.ClosestPoint(p)-p).sqrMagnitude > .0001f) continue;
            bool free = true;
            foreach (Vector3 previous in occupied)
            {
                Vector2 delta = new Vector2(p.x-previous.x,p.z-previous.z);
                if (delta.sqrMagnitude < sinkItemSpacing*sinkItemSpacing*.90f) { free=false; break; }
            }
            if (!free) continue;
            p.y = b.max.y + .04f; // drop just above the basin trigger, let gravity settle it
            point = p;
            return true;
        }
        return false;
    }
    private void OnSinkDropAll()
    {
        if (!SinkMode || SinkBusy || inventory == null) return;
        ResolveSinkWashTargets();
        ScanSinkItems();
        if (sinkZone == null) { ShowTextToast("Chưa tìm thấy vùng bồn rửa."); return; }
        var occupied = new List<Vector3>();
        foreach (PickupItem item in sinkItems) occupied.Add(item.transform.position);
        PickupItem[] slots = InventorySlots();
        if (slots == null) return;
        int dropped = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            PickupItem item = slots[i];
            if (WashableItem(item) == null) continue;
            if (!TryFindSinkDropPoint(occupied, out Vector3 pos)) break;
            // Use the existing inventory API so slot icons, hand and pickup state
            // are updated normally, instead of mutating the private slot array.
            if (inventory.currentEquippedIndex != i || inventory.GetEquippedGameObject() != item.gameObject)
                inventory.EquipItem(i);
            if (inventory.GetEquippedGameObject() != item.gameObject) continue;
            inventory.DropCurrentItem(pos);
            if (InInventory(item)) continue;
            Rigidbody body = item.GetComponent<Rigidbody>();
            if (body == null) body = item.GetComponentInChildren<Rigidbody>();
            // Account for an off-center mesh/pivot so the actual container sits at
            // the chosen basin point, rather than its transform origin doing so.
            Physics.SyncTransforms();
            Bounds bounds = new Bounds(item.transform.position, Vector3.zero);
            bool found = false;
            foreach (Collider c in item.GetComponentsInChildren<Collider>())
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                if (!found) { bounds = c.bounds; found = true; } else bounds.Encapsulate(c.bounds);
            }
            if (found)
            {
                Vector3 shift = new Vector3(pos.x-bounds.center.x, pos.y-bounds.min.y, pos.z-bounds.center.z);
                item.transform.position += shift;
            }
            if (body != null)
            {
                body.isKinematic = false;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            occupied.Add(pos);
            dropped++;
        }
        if (dropped == 0) ShowTextToast("Bồn không còn chỗ trống.");
        sinkNextScan = 0f;
        ClearBottleSelection(); ClearBeakerSelection();
        ClosePickupPopup();
        if (audio != null) PlaySound(audio.ButtonClick,"sink-drop");
    }
    private void OnSinkWashClicked()
    {
        if (!SinkMode || SinkBusy) return;
        ResolveSinkWashTargets(); ScanSinkItems();
        if (sinkActiveTap == null || sinkZone == null || !sinkActiveTap.IsConfigured) return;
        sinkWashQueue.Clear();
        var unique = new HashSet<Component>();
        foreach (PickupItem item in sinkItems)
        {
            Component target = WashableItem(item);
            if (target != null && unique.Add(target)) sinkWashQueue.Enqueue(target);
        }
        if (sinkBeakerOverride != null && sinkBeakerOverride.isAtSinkArea &&
            !InInventory(sinkBeakerOverride.GetComponentInParent<PickupItem>()) &&
            IsContainerInSink(sinkBeakerOverride,sinkZone) && unique.Add(sinkBeakerOverride))
            sinkWashQueue.Enqueue(sinkBeakerOverride);
        // Keep the original support for a beaker not owned by the inventory.
        foreach (BeakerController candidate in FindObjectsByType<BeakerController>())
            if (candidate != null && candidate.gameObject.scene == gameObject.scene && candidate.isAtSinkArea &&
                !InInventory(candidate.GetComponentInParent<PickupItem>()) &&
                IsContainerInSink(candidate,sinkZone) && unique.Add(candidate)) sinkWashQueue.Enqueue(candidate);
        if (sinkWashQueue.Count == 0) { ShowTextToast("Đặt cốc hoặc khay mẫu vào bồn trước."); return; }
        sinkWashedCount = sinkSkippedCount = 0;
        sinkAwaitingWash = false;
        sinkBatchWashing = true;
        ClosePickupPopup();
        if (audio != null) PlaySound(audio.ButtonClick,"sink-wash");
        TickSinkBatch();
    }
    private void TickSinkBatch()
    {
        if (!sinkBatchWashing) return;
        if (sinkActiveTap == null || !sinkActiveTap.isActiveAndEnabled)
        { sinkWashQueue.Clear(); sinkBatchWashing = sinkAwaitingWash = false; ShowTextToast("Vòi nước không khả dụng."); return; }
        if (sinkActiveTap.IsWashing) return;
        if (sinkAwaitingWash)
        {
            if (sinkActiveTap.LastWashSucceeded) sinkWashedCount++; else sinkSkippedCount++;
            sinkAwaitingWash = false;
        }
        while (sinkWashQueue.Count > 0)
        {
            Component target = sinkWashQueue.Dequeue();
            if (target == null || !IsContainerInSink(target, sinkZone)) { sinkSkippedCount++; continue; }
            if (target is SampleReceive dish)
            {
                dish.ClearSample();
                sinkWashedCount++;
                continue;
            }
            if (target is BeakerController bk && sinkActiveTap.TryWash(bk))
            { sinkAwaitingWash = true; return; }
            sinkSkippedCount++;
        }
        sinkBatchWashing = false;
        if (sinkSkippedCount > 0) ShowTextToast("Một số dụng cụ chưa được rửa.");
        sinkNextScan = 0f;
    }
    private void OnSinkPickupAll()
    {
        if (!SinkMode || SinkBusy || inventory == null) return;
        ResolveSinkWashTargets(); ScanSinkItems();
        int taken = 0;
        foreach (PickupItem item in sinkItems.ToArray())
        {
            if (item == null || !InventoryHasSpace()) break;
            if (InInventory(item)) continue;
            inventory.AddItem(item);
            if (InInventory(item)) taken++;
        }
        if (taken == 0) ShowTextToast("Túi đồ đã đầy hoặc không có dụng cụ.");
        ClosePickupPopup(); ClearBottleSelection(); ClearBeakerSelection();
        sinkNextScan = 0f;
        if (audio != null) PlaySound(audio.ButtonClick,"sink-pickup");
    }
    private void HideOldSinkWashButtons()
    {
        foreach (Button btn in FindObjectsByType<Button>(FindObjectsInactive.Include))
        {
            if (btn == null || btn.transform.IsChildOf(sinkWashPanel) || btn.gameObject.scene != gameObject.scene) continue;
            for (int i = 0; i < btn.onClick.GetPersistentEventCount(); i++)
            {
                Object target = btn.onClick.GetPersistentTarget(i);
                string method = btn.onClick.GetPersistentMethodName(i);
                if ((target is BeakerController && method == "PourHorizontalTilt") ||
                    (target is LabTapWater && method == "Toggle"))
                { CanvasGroup group = btn.GetComponent<CanvasGroup>();
                    if (group == null) group = btn.gameObject.AddComponent<CanvasGroup>();
                    group.alpha = 0f; group.interactable = false; group.blocksRaycasts = false;
                    btn.gameObject.SetActive(false); break; }
            }
        }
        if (legacySinkWashControls != null)
            foreach (GameObject old in legacySinkWashControls)
                if (old != null && old != gameObject && !sinkWashPanel.IsChildOf(old.transform)) old.SetActive(false);
    }
}
