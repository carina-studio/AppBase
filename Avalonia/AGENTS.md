# Avalonia

**Package**: `CarinaStudio.AppBase.Avalonia`
**Namespace**: `CarinaStudio`
**Targets**: `net8.0` – `net11.0`
**AOT**: Yes
**Depends on**: `MacOS`, `Avalonia 11.0.10`, `Microsoft.Extensions.Logging.Abstractions`

Avalonia UI controls, extensions, and utilities — framework-level additions that are not tied to the AppBase `IApplication` abstraction.

## Key Areas

| Directory / File | Purpose |
|---|---|
| `Controls/` | Custom Avalonia controls and attached properties |
| `Collections/` | Observable collections integrated with Avalonia's binding system |
| `Data/` | Data binding helpers and converters |
| `Input/` | Command and gesture utilities |
| `Media/` | Brush, color, and image utilities |
| `Theme/` | Theme resource helpers |
| `Threading/` | Avalonia dispatcher integration |
| `VIsualTree/` | Visual tree traversal helpers |
| `AvaloniaObjectExtensions.cs` | Extension methods for `AvaloniaObject` |
| `CachedResource.cs` | Cached resource lookup by key |
| `FormattedString.cs` | Runtime-formatted string observable |

## Notes

- `InternalsVisibleTo` is granted from `Core` — use internal Core APIs where needed
- MacOS dependency is for native Avalonia rendering hints on macOS
- On macOS, `Controls/Window.cs` chains the modal dialogs of an owner natively: each dialog becomes the native parent of the dialog shown after it (reflection on `IWindowImpl.SetParent`), the dialogs shown before the last one are disabled (`IWindowImpl.SetEnabled`), and input received by the disabled owner or an older dialog is redirected to the last dialog (`IWindowImpl.GotInputWhenDisabled`). This works around an Avalonia.Native focus loop: a modal dialog activates itself again right after becoming key window, so two modal dialogs which become key window in the same run-loop pass keep taking key window from each other. The reflection lookups fail fast if an Avalonia upgrade removes those members.
- The same chain is also built with AppKit child windows (`addChildWindow:ordered:`), because Avalonia keeps owned windows above their owners only by window level and by ordering them again after a click: without it, clicking the owner brings it above its dialogs for a moment and the windows flicker. AppKit moves child windows with their parents, so the dialogs shown before the last one are made unmovable (`setMovable:`) until they become the last one again. A window is detached from its AppKit parent when it is no longer owned, and AppKit removes closed child windows by itself. Since the window server keeps child windows above their parents, ordering owned windows to front again when the owner is activated is no longer needed, but the last remaining dialog is still activated after another dialog is closed, because the owner cannot become key window while it has a modal dialog.
- A disabled window which extends its client area into the title bar can still be moved on macOS. Avalonia.Native starts moving such a window from managed code (`WindowImpl.ChromeHitTest`, then `BeginMoveDrag`), but drops the input of a disabled window before it reaches managed code and raises only `GotInputWhenDisabled`. The handler of that event therefore reads `[NSApp currentEvent]`, and for a left-button press in the window hit-tests its location with the same rule (nothing hit-test visible, or an element whose `WindowDecorationProperties.ElementRole` is `TitleBar`) and sends `performWindowDragWithEvent:` to the window before activating the last dialog. The dialogs move with the window because they are its AppKit child windows. Double-clicking does not zoom the window, the same as its disabled zoom button. Check `ChromeHitTest` when upgrading Avalonia, since the rule is copied from it.
