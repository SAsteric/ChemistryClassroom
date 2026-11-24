using UnityEngine;
using UnityEngine.SceneManagement;

// NOTE: keep this file in a RUNTIME folder (anywhere except "Editor").
// If it lands in an Editor folder it is stripped from builds and the
// auto-spawn would only work in the editor.

/// OPTIONAL auto-spawn for the ChemistryHUD. OFF by default.
///
/// With Enabled = false (the default) this script does nothing at all: the
/// HUD only exists in scenes where YOU put it - via the menu item
/// "Chemistry > HUD > Add HUD To Current Scene", by dragging the prefab in,
/// or by adding the component by hand.
///
/// If you prefer zero-setup behavior instead - every scene that contains an
/// InventoryManager, a PlayerInteract or a PickupItem gets the HUD
/// automatically when it loads (menu scenes are skipped) - set Enabled below
/// to true. A manually placed HUD (prefab or otherwise, active or not)
/// always counts as "already there", so the auto-spawn never creates a
/// second copy next to one.
public static class ChemistryHudAutoSpawn
{
    /// Flip to true to auto-create the HUD in every gameplay scene.
    /// (readonly, not const: a const true/false makes the guard below dead
    /// code and the compiler flags it CS0162.)
    private static readonly bool Enabled = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (!Enabled) return;

        // sceneLoaded covers every scene loaded later (map changes); the
        // direct call covers the scene that is already loaded right now.
        SceneManager.sceneLoaded += OnSceneLoaded;
        TrySpawn();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TrySpawn();
    }

    private static void TrySpawn()
    {
        // Never create a second one: a manually placed HUD (prefab or
        // otherwise) counts too, whether it is active or not.
        if (Object.FindAnyObjectByType<ChemistryHUD>(FindObjectsInactive.Include) != null) return;

        // Gameplay detection: anything the HUD works with. A menu scene
        // has none of these, so nothing spawns there.
        bool gameplay =
            Object.FindAnyObjectByType<InventoryManager>(FindObjectsInactive.Include) != null ||
            Object.FindAnyObjectByType<PlayerInteract>(FindObjectsInactive.Include) != null ||
            Object.FindAnyObjectByType<PickupItem>(FindObjectsInactive.Include) != null;
        if (!gameplay) return;

        GameObject go = new GameObject("ChemistryHUD (auto)");
        go.AddComponent<ChemistryHUD>();
        Debug.Log("[ChemistryHUD] Auto-spawned in scene '" +
            SceneManager.GetActiveScene().name + "'. Prefer adding the HUD by hand? " +
            "Set ChemistryHudAutoSpawn.Enabled back to false.");
    }
} 