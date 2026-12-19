# Pause menu and Runtime UI organization

## Using the menu

- In Map, press **Esc** (keyboard), **Start** (gamepad), or click the small **PAUSE** button with the cursor unlocked/touch.
- **Resume** restores the time scale, audio pause state, cursor lock, and visibility from before the pause.
- **Settings** has independent Music and Sound effects sliders (0–100%) with live numeric percentage labels and a Back button. Escape/Start also returns to the main pause page.
- The sliders reuse the title screen's `MusicVolume` and `SFXVolume` PlayerPrefs keys and the existing AudioManager. Changes update connected sources and lab loops immediately, and are saved on leaving Settings or resuming. A volume of 0% is silent. Moving a slider clears the corresponding legacy mute toggle.
- Audio references, scenes, and clip assignments are intentionally unchanged. The sliders remain safe and retain their settings while source/clip slots are empty. After wiring music and sound effects to the existing AudioManager in the Inspector, their playback uses the chosen volumes. As before, gameplay audio is paused while the pause menu is open; listen after resuming.
- **Return to title** opens a confirmation, then loads the existing MainMenu build scene.
- **Quit to desktop** opens a confirmation; in the Unity Editor, confirmation exits Play Mode.
- Escape previously left the lab table; it now pauses. The existing **X** button still exits table/sink/equipment views without pausing.
- The pause menu creates itself only in a scene containing PlayerController. No new scene or prefab setup is needed.
- Hold-to-pump actions are released on pause to prevent stuck input; time-scaled reactions are not restarted or cleared.

## Runtime UI

| File | Responsibility |
| --- | --- |
| ChemistryHUD.cs | Serialized fields, state, core lifecycle |
| ChemistryHUD.Build.cs | Layout, widgets, sprites and fonts |
| ChemistryHUD.Input.cs | Input routing, inventory actions, table interactions |
| ChemistryHUD.Lifecycle.cs | Equipment, gas, sink, navigation |
| ChemistryHUD.Updates.cs | Per-frame visual updates, feedback and outlines |
| ChemistryHUDAutoSpawn.cs | Original optional HUD installer |
| PauseMenu.cs | Independent modal and gameplay pause state |

The partial classes still compile as the same ChemistryHUD type. The original ChemistryHUD.cs and its .meta remain; no scene/prefab GUID references were found for the removed partials. Existing serialized fields are preserved.

## Unity Play Mode checklist

- Open Map and verify the new PAUSE button. Press Escape in the standing view.
- Confirm the camera does not turn and E/Q/1/2/3/F do not interact or change the inventory during pause.
- Resume and verify cursor lock/movement.
- Enter table view, select a bottle, pause, then resume; selection, camera and cursor mode should be unchanged.
- Pause during an electrolysis or heat reaction; verify it freezes, then resumes without resetting.
- Pause at the sink, resume, and verify the X button still exits the interaction.
- Open Settings. Drag Music to 35% and Sound effects to 70%; check both percentage labels, the teal fills, and independent changes. Use Back and Escape to return to the pause menu.
- Reopen Settings, then return to title and enter Map again; the volumes should remain 35% and 70%.
- With audio sources and clips wired, verify that both channels respect the settings after resuming, including lab loops at 0% and after increasing the volume. With empty references, moving sliders should not cause errors.
- Verify keyboard/gamepad up/down navigation moves between sliders and Back; horizontal input adjusts the selected slider.
- Confirm that title/quit cancellation keeps the lab session open; title confirmation loads MainMenu.
- Verify desktop quit in a standalone build, or confirm Exit Play Mode in the Editor.
- Check that existing inventory, gas, sink, condition, collection, camera, outline and mission HUD interactions still work.
- Test gamepad Start and a touch/unlocked cursor at different Game view aspect ratios.

This branch is statically reviewed; Unity compilation and Play Mode verification must be performed in the project's editor.
