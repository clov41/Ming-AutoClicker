<div align="center">

[简体中文](README.md) | [English](README.en.md)

# Ming AutoClicker — Windows Auto Clicker &amp; Macro Recorder

> **Modified derivative notice (2026-12-19)**: This repository is a modified version of [vigosss/AutoMouseClicker](https://github.com/vigosss/AutoMouseClicker), not an official upstream release. The upstream project is maintained by M-ing and licensed under [GPL-3.0-only](LICENSE). This version modifies image-search time budgets, failure skipping and multi-window recovery, image-matching performance, the UI theme, and macro ordering. See [MODIFICATIONS.md](MODIFICATIONS.md) for details and dates. All original license, third-party notice, and attribution files are retained.

![License](https://img.shields.io/github/license/clov41/Ming-AutoClicker)
![Stars](https://img.shields.io/github/stars/clov41/Ming-AutoClicker)
![Language](https://img.shields.io/github/languages/top/clov41/Ming-AutoClicker)
![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)

**Windows Auto Clicker, Mouse &amp; Keyboard Macro Recorder, and Image Recognition Automation Tool**

Ming AutoClicker is a WPF and OpenCV desktop automation tool with continuous clicking, mouse and keyboard recording/playback, editable macros, image recognition, coordinate clicks, and per-item global hotkeys.

Current version: **v1.2.0 (modified derivative)** · [GitHub repository](https://github.com/clov41/Ming-AutoClicker) · [Download the latest release](https://github.com/clov41/Ming-AutoClicker/releases/latest)

</div>

---

## Features

### Auto Clicker

- Left, middle, and right mouse buttons
- Configurable interval from 10 ms to 60,000 ms
- Live click counter
- Configurable global start/stop hotkey (`F8` by default)

### Mouse &amp; Keyboard Recorder

- Records mouse movement, clicks, wheel input, and keyboard actions
- Click “Start recording” and the same button becomes “Finish recording”. You can also finish and save with the global hotkey while the pointer stays on your target
- Card menus provide hotkey assignment, optimization, renaming, and deletion; JSON import/export is supported
- Fixed two-row footer: controls above; status and elapsed time on the left below, with speed slider and loop settings on the right
- Select a recording to start and stop playback with the same button. The next run starts at the first action
- Shows completed and total actions for the current loop, loop number and elapsed time. Selecting another recording resets progress
- Per-recording global hotkeys
- Virtual-desktop coordinate mapping when the display layout changes

### Macro Editor

- Create, edit, duplicate, and delete macros
- Arrange steps with the Move Up and Move Down buttons
- Supports Find Image, Find Color, Wait, Click, four-direction Scroll, keyboard actions, and calls or jumps to other macros
- Optional notes for each step
- Fixed-count or infinite loops with a configurable interval
- Step-level loop blocks: wrap one or more selected steps and give them their own count and interval, nestable
- JSON storage with atomic writes to reduce the risk of interrupted writes corrupting data
- The main window and the editor remember the size you last set and reopen with it; on first use they open to the available screen height

### Image Recognition

- Template matching powered by Emgu CV (OpenCV)
- Cached templates, grayscale images, and scaled variants, invalidated when template files change
- Automatic 0.5x–2.0x uniform-scale search with local refinement; no scaling checkbox
- Grayscale candidates verified against color and structure; ambiguous or uninformative targets do not click
- Advanced correlation threshold (0.8 by default; this is not a probability)
- The configured threshold is never automatically lowered to accept a match
- Full-screen region capture or local image upload
- Desktop, fixed-region, or visible-window scopes with optional relative client-area selection
- Click anchors selected on the preview, ignored dynamic areas, transparency, and alternate appearances
- New actions wait up to 30 seconds or search once; a match is clicked at its recorded point even if the page changes afterwards, with optional fresh-frame verification before clicking
- Multi-monitor, negative-coordinate, and DPI-aware capture
- Cancellable recognition-only tests display candidates and click points on the actual matched frame

### Region Capture

- Full-screen capture overlay
- Drag to select a target region
- Eight handles for adjusting the selection
- Live selection dimensions

### Low Overhead & Power-Saving Operation

- Parallel multi-scale image matching, cached template/scale data, and reused capture buffers reduce repeated computation and screen-copy overhead
- **Measured on this machine (1920×1080, 96×80 template, Release build)**: typical match: original 89.7–93.2 ms → 39 ms cold / 24 ms cached (about 2.3–3.7×); 1.33× scaled target: original 241–1372 ms and failed → 33 ms and found (about 7–42×); absent target: original 243–1376 ms → 39 ms cold / 21 ms cached (about 6–65×). Actual gains vary with resolution, template size, and scene
- Each search has a 10-second time budget, while lower repeated computation keeps CPU and battery use down during long sessions
- Suitable for long or overnight sessions in Windows power-saving mode; actual power use varies with display settings, search region, scale range, and system policy

### Modern Light UI

- Light macOS / Fluent-style theme with consistent canvas, cards, buttons, lists, and scrollbars
- Resizable main window and macro editor, drag-and-drop ordering, and layouts checked at common display scales
- Live execution status in the bottom status bar
- Simplified Chinese and English, with system-language detection and instant switching in Settings

---

## Interface Overview

### Auto Clicker

![Auto Clicker view](docs/images/en/auto-clicker.png)

Configure the mouse button and interval, then start or stop with the global hotkey.

### Mouse Macros

![Macro list view](docs/images/en/macro-list.png)

Create and manage automation macros, with an optional hotkey for each macro.

### Macro Editor

![Macro editor view](docs/images/en/macro-editor.png)

Combine Find Image, Find Color, Wait, Click, Scroll, and Keyboard actions, and configure each step in its properties panel.

### Recording and Playback

![Recording and playback view](docs/images/en/recording-playback.png)

Manage recordings and use the fixed two-row footer to view status, adjust speed, and configure loops.

### Settings

![Settings window](docs/images/en/settings.png)

Change the interface language and configure the global start/stop hotkey. The same window offers **Skip the failed step instead of stopping**: when enabled, anything that would otherwise stop the macro — an unfinished search, a left-closed bound window, a failed image or color search, an invalid template or region, or an action error — skips only the current step and continues with the next one. If multiple windows match the bound window at once, all matching windows are closed and the macro restarts from the first step. Off by default; once enabled, only the stop hotkey ends the run.

---

## Requirements and Installation

- Windows 11 (Windows 10 is best-effort and is not part of the supported test matrix)
- Self-contained .NET 10 build; installing a separate runtime is not required
- Download the latest ZIP package from [GitHub Releases](https://github.com/clov41/Ming-AutoClicker/releases)
- Extract the complete archive, then run `Ming-AutoClicker.exe`
- Global hotkeys or simulated mouse input may require running the application as administrator in some environments
- Locking the screen, a UAC prompt or Ctrl+Alt+Del switches Windows to the secure desktop, which also rejects mouse input. That state clears itself: the app pauses, waits, and continues once you are back on the desktop
- When the target program runs as administrator (Lenovo PC Manager, game launchers and driver tools, for example), Windows rejects mouse and keyboard input from a standard-permission process and reports “Could not move the cursor to (x, y)”. Restart this app as administrator from **Settings → Run permissions**

This build never checks for updates by default: an official release would overwrite the local changes, and the forced-update prompt makes the app unusable. To re-enable the check, set `CheckForUpdates` to `true` in `%LOCALAPPDATA%\Ming-AutoClicker\settings.json`.

---

## Source Layout

`Views` is organized by feature. Each XAML file stays beside its `.xaml.cs` file, and namespaces match the folders.

| Directory | Contents |
|---|---|
| `Views/AutoClick` | Auto-clicker page |
| `Views/Macros` | Macro list and editor |
| `Views/Recordings` | Recording, playback, optimization and renaming |
| `Views/ImageMatching` | Region/window selection, match results, template editing and preview |
| `Views/Shared` | Common dialogs, coordinate picker and per-item hotkeys |
| `Views/Settings` | Global hotkey and language settings |
| `Views/Updates` | Update window |

Place new views in their feature folder and reusable cross-feature windows in `Shared`. The application entry point and main window remain at the project root; common styles live in `Styles`.

---

## Usage

### Auto Clicker

1. Open the **Auto Clicker** tab.
2. Choose the left, middle, or right mouse button.
3. Set the click interval in milliseconds.
4. Move the pointer to the target position.
5. Press the configured global hotkey (`F8` by default) to start, and press it again to stop.

### Mouse Macros

1. Open the **Mouse Macros** tab.
2. Select **Create Macro**, then choose **Edit**.
3. Click **Add action** above the action list, then choose Find, Find color, Wait, Click, Scroll, Keyboard, Run another macro, or Loop block.
4. Configure each action and reorder steps with Move Up and Move Down.
5. Save the macro.
6. Select it and click **Start**, or press the configured global hotkey.

### Run Another Macro

Select a target under **Add action → Run another macro**. The target can run without a hotkey and its reference survives renames and hotkey changes. The target may be the current macro itself: jumping to it starts over from step one, while calling it nests one more level.

- **Call and return** runs the target’s steps once, then continues with the next step in the caller. A macro can call multiple levels deep or call the same target twice. Two macros may also call each other (A calls B, B calls A) as long as one of them has a step that lets the flow stop; without an exit condition the nesting grows until it reaches 1000 levels, then stops with a message.
- **Jump to target** discards the rest of the current macro and any waiting callers. The target starts at its first step with its own loop count and interval. Two macros can jump to each other, and a macro can jump to itself. The global stop hotkey stops the entire session.

### Loop Blocks

Select one or more steps in the action list (Ctrl-click for separate steps, Shift-click for a range), then choose **Add action → Loop block**. The selected steps are wrapped in a matching Loop start / Loop end pair. With nothing selected, an empty pair is inserted so you can add steps between the markers afterwards (new steps still append to the end of the list; use Move Up to bring them inside).

- Only the steps between the two markers repeat. A count of 0 loops until you stop the macro or it reaches the macro’s own run limit.
- The interval is the wait after each full pass, in milliseconds, and is independent of the macro’s own loop interval.
- Loop blocks can be nested, and each inner block always finishes its own count. They also work inside a called macro, where each call starts counting again.
- The count and interval live on the **Loop start** step; selecting **Loop end** points you to it.
- Deleting either marker removes the loop and keeps its steps.
- An unpaired marker (one deleted marker, or a block moved out of bounds) is reported with its step number when saving and before running.

### Scroll and Keyboard Actions

- **Scroll**: choose up, down, left, or right and a positive number of notches; the default is one notch down. Each notch represents 120 Windows wheel units. The system and target application determine the distance; horizontal scrolling requires support in the target application.
- Scroll at the current pointer position, or select screen coordinates with the coordinate picker. Negative coordinates on multiple monitors are supported. The pointer remains at the specified position after scrolling.
- **Keyboard**: choose a main key and optional Ctrl, Alt, Shift, or Win modifiers. Each step presses and releases the combination once. Letters, digits, F1–F24, arrow / navigation / editing keys, and the numeric keypad are supported; holding keys and inserting text blocks are outside this feature.
- Keys go to the foreground window. Add a preceding Click action to focus the intended control and Wait actions where a delay is needed. Release physically held modifiers and the target key before the keyboard step runs; the macro remains stoppable while waiting for release.
- If a key step matches an active control hotkey, startup identifies the macro and step. To run the assigned macro, change the step to **Run another macro**. To send the keystroke to the foreground app, change the control hotkey.
- This version opens existing macros. Macros containing **Run another macro** require a version that supports the action.

### Find Color

Choose **Add action → Find color → Pick screen color**. Move the crosshair to preview the pixel in the swatch beside its hex value, then click to select it. You can also enter a `#RRGGBB` value. The default tolerance of 5 allows each RGB channel to differ by up to 5. Use 0 for an exact match.

On a Windows extended desktop, **Entire desktop** searches the primary display and all external displays. With **Select region**, you can draw a box on any display or across displays as long as the whole rectangle falls on visible screen space. **Test** marks the first matching pixel, scanning each row from left to right, starting at the top.

New Find color steps default to **Left click**. You can also choose **Right click** or **Move mouse to**. The step acts once when it finds the color. The default wait is 30 seconds. Use 0 to search once. A missing color can stop the macro, skip the step, or end the round.

Existing **Remember position** steps keep their saved names. Later Click steps in the same macro and round can still use those coordinates. You can change an existing step to a click or a move. Steps with a saved window scope keep searching that window until you select a new scope.

To keep clicking a green button until it disappears, loop a macro containing one Find color step. Choose **Left click**, set the wait to 0, select **Stop execution** when missing, and set the macro’s loop interval to the delay between clicks.

### Find Image Action

| Option | Description |
|---|---|
| Capture / Upload | Capture a screen region or import a local template image |
| Target position | Pick a point in the preview. It defaults to the center and scales with the match |
| Operation | Choose Left click, Right click, or Move mouse to. Use Move mouse to for a hover action at the target position |
| Wait time | New actions default to 30 seconds; 0 requests one bounded search |
| When image is missing | Stop execution (default), skip this step, end the main macro’s round and wait its loop interval, or end only the called macro and continue after the call |
| Verify before clicking | Off by default: the click uses the recorded point, so a page change that hides the template does not stop the macro. On: a fresh screenshot is checked first and a missing target follows the “When image is missing” policy |
| Advanced: threshold | Grayscale correlation threshold; color and structure must also pass verification |
| Advanced: scope | Visible desktop, fixed screen region, or selected window and relative client region |
| Advanced: multiple targets | Reject ambiguity by default, or explicitly select the Nth result sorted by Y then X |
| Edit template | Select the target position, mark ignored areas, reset to center, or clear ignored areas |
| Alternate appearances | Additional templates for the same step, each with its own anchor and ignored areas |

To dismiss an optional popup, set the wait to 0 and choose **Skip this step**. **End this round** counts the round toward the main macro’s loop limit. The last or only round ends immediately. **End the called macro** aborts only the current call and resumes the main macro at the step after the call; inside the main macro it behaves like **End this round**. Invalid templates, incomplete searches, ambiguous matches, and targets that change before the click stop execution and report the cause. With **Skip the failed step instead of stopping** enabled in Settings, these failures — including unfinished searches, misconfigured windows and action errors — skip the current step and continue with the next one; when multiple windows match the bound window, all matching windows are closed and the macro restarts from the first step.

Legacy macros retain their waiting behavior and fixed-pixel X/Y offsets until a new click anchor is selected. Both legacy `AdaptiveScale` values now use automatic matching. An unavailable explicit scope never falls back to other windows. Window matching requires a non-minimized target. If the bound window is not open, that step is skipped and the macro continues with the next one instead of stopping. Overlapping windows no longer abort the search: the covered part contributes whatever the screen actually shows, so a fully covered target is usually treated as not found. When part of the window lies off-screen, only the pixels still on screen are searched. Uniform scaling is supported; arbitrary rotation, nonuniform stretching, and layout changes are not guaranteed to match.

### Settings and Hotkeys

Open **Settings** in the lower-right corner to choose **Follow system**, **简体中文**, or **English**, and to configure the global start/stop hotkey.

Supported hotkeys are `F1`–`F12`, or `Ctrl` / `Alt` / `Shift` combined with a letter or number. Letters and numbers cannot be used alone to prevent accidental activation while typing.

| Key | Action |
|---|---|
| Configured global hotkey (`F8` by default) | Start or stop the current auto-clicker/macro mode |
| `ESC` | Close or cancel capture, coordinate picker, and match-result overlays |

---

## Data and Compatibility

- Macros are saved as JSON files and remain compatible across language changes.
- Template images are stored in the application screenshot data folder.
- Language and hotkey preferences are stored per Windows user and survive application updates.
- Macro names, step notes, filenames, and release notes are shown exactly as written and are not automatically translated.

---

## Changelog

### v1.2.0

- **Derivative edition**: extended the per-attempt image-search budget from 5 to 10 seconds; “Skip the failed step instead of stopping” turns unfinished searches, missing targets, window-binding issues, and other failures into a skipped step; when multiple windows match a bound window, all matching windows are closed and the macro restarts from step one.
- **Performance and power**: parallel image matching, cached template/scale data, and reused capture buffers lower CPU and battery usage for long or overnight sessions in Windows power-saving mode. Measured on 1920×1080 against the original implementation: about 2.3–3.7× in typical matches and up to about 65× in scaled/absent cases with cache hits.
- **UI refresh**: light macOS / Fluent-style interface with drag-and-drop ordering for macros and editor steps.
- **Release note**: GPL-3.0 derivative of vigosss/AutoMouseClicker; release packages include LICENSE, THIRD_PARTY_NOTICES.md, SOURCE_INFORMATION.md, and BUILD_INFO.json. See SOURCE_INFORMATION.md for third-party native dependency source notes and outstanding checks.
- Added Find color. Pick a color across multiple displays, search with an RGB tolerance, and click the matching pixel or move the pointer to it.
- Macros can call another macro and return, or jump directly to it. Startup checks flag missing targets, invalid steps and unpaired loop blocks.
- Find image now supports moving the pointer to a match. Both image and color searches can stop the macro, skip the step, or end the current round when the target is missing.
- Start and finish a recording with the same button. The saved recording omits the button input or hotkey used to finish, so playback skips that input.

### v1.1.0

- Added four-direction Scroll, single-key, and keyboard shortcut macro actions, with checks for control-hotkey conflicts before execution.
- Made scaled image search automatic, with color and structure verification, multiple-target handling, window / region scopes, and verification before clicking.
- Added template click anchors, ignored regions, and alternate appearances, with cancellable recognition previews and configurable timeouts.
- Improved playback progress, pause timing, input cleanup on stop, and state transitions, with a fixed two-row recording footer.
- Wait for playback to release keys and mouse buttons before exiting, and preserve potentially referenced templates when a macro file fails to load.
- Unified the retro pixel interface, corrected bundled-font resolution and icon scaling, and improved Chinese and English layouts at common display scales.
- Added automated regression checks and release-attachment validation; release packages include licenses, third-party notices, and source/build information.
