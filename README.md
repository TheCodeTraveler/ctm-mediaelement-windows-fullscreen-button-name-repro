# MediaElement full-screen button has no accessible name or tooltip (Windows)

On Windows, the full-screen button of `CommunityToolkit.Maui.MediaElement` has no accessible name and no tooltip. Narrator announces only "app bar button", and hovering shows nothing. WinUI names and tooltips every other transport button (Play, Mute, Rewind and the rest).

## Run it

On Windows 10 or 11 (x64), with the .NET SDK from `global.json` and the MAUI workload (`dotnet workload install maui`), in a desktop session:

```powershell
powershell -ExecutionPolicy Bypass -File eng\repro.ps1
```

It builds the app, clicks the real full-screen button twice through its automation peer's Invoke pattern (the call a screen reader makes) and reads the buttons from outside the app, the way Narrator does. It runs three scenarios and prints a table for each. The command exits with code 0 only when the bug scenario shows the bug and the other two are clean.

## Run it by hand

1. Build and start the app:
   ```powershell
   dotnet build -c Release -r win-x64 -o bin\Release\app
   .\bin\Release\app\FullScreenButtonNameRepro.exe
   ```
2. Turn on Narrator (Ctrl+Win+Enter).
3. Click the player, press Tab into the transport controls and move to the rightmost button.
4. Narrator announces only "app bar button". Hovering over the button shows no tooltip.
5. Move to the volume button. Narrator says "Mute, app bar button", and hovering shows "Mute".
6. Press Enter on the full-screen button. The player goes full screen and the icon changes, but Narrator still says only "app bar button".

You can also check with Accessibility Insights for Windows or Inspect.exe: `Name` is empty.

| | Observed | Expected |
|---|---|---|
| Narrator on the full-screen button | "app bar button" | "Full Screen, app bar button" |
| Tooltip on hover | none | "Full Screen" |
| After entering full screen | "app bar button" | "Exit Full Screen, app bar button", tooltip "Exit Full Screen" |

## What each CI job proves

Every job runs on `windows-2025`. Green run: [47471879032](https://github.com/TheCodeTraveler/ctm-mediaelement-windows-fullscreen-button-name-repro/actions/runs/47471879032) (all runs: [Actions page](https://github.com/TheCodeTraveler/ctm-mediaelement-windows-fullscreen-button-name-repro/actions)). Each clicks the full-screen button twice and records three states: before the first click, in full screen, and after the second click. The button works and its icon changes in all three, so the missing name is not a dead control.

| Job | Proves |
|---|---|
| Reproduce the bug | The full-screen button has an empty name (in the app and through UI Automation), no tooltip, and Narrator announces only "app bar button". UI Automation names Play "Play" and Mute "Mute". It is the only visible transport button with no name and no tooltip, in all three states. |
| Control | WinUI's own Play and Mute buttons have a name and a tooltip through all three readings, so the readings work when a name exists. |
| Workaround | The app can give the button WinUI's own wording, "Full Screen" and "Exit Full Screen", loaded from WinUI's translations (tr-TR and de-DE are checked), and UI Automation then reads it. |

The run is green only when the first job shows the bug and the other two are clean. Each job uploads `results.json`, the UI Automation readings and the versions as an artifact.

## Versions

- CommunityToolkit.Maui.MediaElement 12.0.0 (tag `12.0.0-mediaelement`, commit `52c000a37c43a32b9acf040e207f0cd89c018cfb`), the latest release. `main` at `795741aa43838eee97f4589ed1147da48410bed9` has the same gap.
- Microsoft.Maui.Controls 11.0.0, which brings Microsoft.WindowsAppSDK 2.5.1 (Microsoft.WindowsAppSDK.WinUI 2.3.9).
- .NET SDK 11.0.100, target `net11.0-windows10.0.19041.0`, unpackaged.
- The exact resolved versions of each CI run are in its `results/versions.txt`.

## Root cause

- The toolkit's template declares the button with no `Label`, `AutomationProperties.Name` or `ToolTip`: [ResourceDictionary.windows.xaml#L781-L787](https://github.com/CommunityToolkit/Maui/blob/52c000a37c43a32b9acf040e207f0cd89c018cfb/src/CommunityToolkit.Maui.MediaElement/ResourceDictionary.windows.xaml#L781-L787).
- The toolkit makes the template's `FullWindowButton` visible and handles its click, but never names it: [CustomTransportControls.windows.cs#L21-L27](https://github.com/CommunityToolkit/Maui/blob/52c000a37c43a32b9acf040e207f0cd89c018cfb/src/CommunityToolkit.Maui.MediaElement/Primitives/CustomTransportControls.windows.cs#L21-L27).
- Its click swaps only the icon: [#L30-L42](https://github.com/CommunityToolkit/Maui/blob/52c000a37c43a32b9acf040e207f0cd89c018cfb/src/CommunityToolkit.Maui.MediaElement/Primitives/CustomTransportControls.windows.cs#L30-L42). On `main`, `UpdateFullScreenButtonIcon` also sets only the icon: [#L17-L20](https://github.com/CommunityToolkit/Maui/blob/795741aa43838eee97f4589ed1147da48410bed9/src/CommunityToolkit.Maui.MediaElement/Primitives/CustomTransportControls.windows.cs#L17-L20).
- WinUI names and tooltips Play when it applies its template: [MediaTransportControls_partial.cpp#L822-L829](https://github.com/microsoft/microsoft-ui-xaml/blob/ba3a8d59e6de4e2b86ca4f61c78bc26ccf129afd/src/dxaml/xcp/dxaml/lib/MediaTransportControls_partial.cpp#L822-L829).
- The same code for the full-window button is switched off with `#if false // DISABLE_FULL_WINDOW`: [#L839-L848](https://github.com/microsoft/microsoft-ui-xaml/blob/ba3a8d59e6de4e2b86ca4f61c78bc26ccf129afd/src/dxaml/xcp/dxaml/lib/MediaTransportControls_partial.cpp#L839-L848), and so is the switch to "Exit Full Screen": [#L3241-L3276](https://github.com/microsoft/microsoft-ui-xaml/blob/ba3a8d59e6de4e2b86ca4f61c78bc26ccf129afd/src/dxaml/xcp/dxaml/lib/MediaTransportControls_partial.cpp#L3241-L3276).
- An `AppBarButton`'s automation name is `AutomationProperties.Name`, else its `Label`: [AppBarButtonAutomationPeer_Partial.cpp#L97-L114](https://github.com/microsoft/microsoft-ui-xaml/blob/ba3a8d59e6de4e2b86ca4f61c78bc26ccf129afd/src/dxaml/xcp/dxaml/lib/AppBarButtonAutomationPeer_Partial.cpp#L97-L114). A tooltip does not become the name ([FrameworkElementAutomationPeer_partial.cpp#L440-L475](https://github.com/microsoft/microsoft-ui-xaml/blob/ba3a8d59e6de4e2b86ca4f61c78bc26ccf129afd/src/dxaml/xcp/dxaml/lib/FrameworkElementAutomationPeer_partial.cpp#L440-L475)), so a fix sets both.

## Workaround

[`SelfTest.cs`](SelfTest.cs) (`ApplyWorkaround`) and [`WinUIStrings.cs`](WinUIStrings.cs) set `AutomationProperties.Name` and a tooltip on the button. They load WinUI's own texts for "Full Screen" and "Exit Full Screen" with `LoadString` on `Microsoft.ui.xaml.dll`, and fall back to English. The two string ids are internal to WinUI, so a Windows App SDK update could renumber them.

## Issue

[CommunityToolkit/Maui#3499](https://github.com/CommunityToolkit/Maui/issues/3499)
