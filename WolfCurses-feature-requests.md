# WolfCurses feature requests (from BskySniffer)

You are working in the **WolfCurses** repository (github.com/Maxwolf/WolfCurses, C# / .NET 11, library in `src/`, tests in `tests/WolfCurses.Tests/`). This brief lists changes requested by the author of WolfCurses after building a real app on it (BskySniffer, a Bluesky account tool, on NuGet `WolfCurses` 2026.11.17.3). Each item says what's missing, how the app works around it today, what to add, and how to know it's done.

## Ground rules

- **Nothing changes for existing apps unless they opt in.** Every new option defaults to today's behaviour, and every existing public signature stays. Add overloads or optional parameters rather than changing ones that exist.
- **Follow the codebase's style:** full `///` doc comments that explain *why*, like the ones already in `Window.cs` and `MenuLayout.cs`.
- **Add tests** in `tests/WolfCurses.Tests/` for every item. The headless pattern used elsewhere in the tests applies: set `InputManager.ReadsConsoleInput = false` and `SceneGraph.AutoPresent = false`, feed keys with `InputManager.SendConsoleKey`, and read `SceneGraph.ScreenBuffer`.
- **One item at a time.** Build and run the full test suite after each, and keep the items in separate commits so any one can be dropped.
- Items are in priority order. Items 1 to 4 are the ones BskySniffer works around today; 5 to 10 are smaller or optional.

---

## 1. Let a window choose how many columns its menu uses

**Problem.** `MenuLayout.ComputeColumnCount(itemCount, availableRows, totalWidth)` only reflows a menu into columns when it is taller than the free rows (`Window.MenuAvailableRows()`). A 20-item menu in a normal 30+ row terminal is always one long column, and a window has no way to ask for two. `RenderMenuCommands`, `MenuAvailableRows` and `StepMenuColumn` are private, `OnRenderWindow` isn't virtual, and `MenuLayout` is internal.

**Workaround today.** BskySniffer registers *no* menu commands with the base window. It draws its own two-column menu as a form (`MainMenuForm`) and puts that form back from `OnFormChange` whenever another form closes (deferred, see item 6). It reimplements typed numbers, Up/Down, Left/Right between columns, ENTER on the highlight, and remembering the highlight. All of that is what WolfCurses already does for its own menu.

**Add.**
- A protected virtual setting on `Window<TCommands, TData>`, for example:
  ```csharp
  /// <summary>Fewest columns the menu is laid out in (1: only reflow when it doesn't fit, as before).</summary>
  protected virtual int MenuMinColumns => 1;
  ```
- Pass it into the layout. Use a new overload `ComputeColumnCount(itemCount, availableRows, totalWidth, minColumns)` whose result is `Math.Max(minColumns, neededByHeight)`, still clamped by `fitByWidth` so a narrow console falls back to fewer columns rather than unreadable ones. `MinItemsToReflow` should not block an explicit `minColumns > 1`.
- `RenderMenuCommands` and `StepMenuColumn` must both use the same column count (the existing comment on `MenuAvailableRows` explains why: arrows must step through the grid that's on screen). Route both through one private method.
- **Column width.** `ComposeColumns` currently splits the *whole* console width evenly, so on a 200-column terminal two columns sit 100 characters apart. Make each cell `min(longest item + 2, even share)`, so columns sit next to each other and only shrink (with the existing `…` from `Fit`) when the console is too narrow. Keep `ColumnGap`.

**Done when.**
- A window overriding `MenuMinColumns => 2` with 20 items in an 80×40 console renders 1–10 down the left and 11–20 down the right (column-major, as now), with nothing truncated if the labels fit.
- Up/Down walk 1→20 in order; Left/Right move between columns on the same row, and the edges are walls.
- Typed numbers and ENTER-on-highlight work as before.
- In a console too narrow for two readable columns it drops to one.
- With the default (`1`), output is byte-for-byte what it is today (add a test that pins this).

---

## 2. ESC cancels the built-in dialogs

**Problem.** `MessageBox`, `TextInputDialog` and `SelectList` don't react to ESC. A text prompt cancels on a blank ENTER, a pick list on typing `C`, and a message box needs a button. Users expect ESC to back out of any dialog.

**Workaround today.** The app turns off WolfCurses' own key reading so it can see ESC first. When a dialog has focus it fakes that dialog's typed cancel:

```csharp
// BskySniffer SnifferApp.SendKey / CancelDialog
if (key.Key == ConsoleKey.Escape && CancelDialog()) return;
InputManager.SendConsoleKey(key);

var command = WindowManager.FocusedWindow switch
{
    SelectListWindow => "C",     // pick list: cancel
    TextInputWindow => "",       // text prompt: blank ENTER cancels
    MessageBoxWindow => "N",     // yes/no: No; OK box: any answer is OK
    _ => null
};
InputManager.ClearBuffer();
InputManager.AppendToInputBuffer(command);
InputManager.SendInputBufferAsCommand();
```

**Add.**
- In each dialog's form (`MessageBoxForm`, `TextInputForm`, `SelectListForm`), handle `ConsoleKey.Escape` in `OnKeyPressed`. ESC is a key press that reaches the form; only ENTER and BACKSPACE are consumed by `InputManager`.
- What ESC means for each dialog:
  - **Text prompt:** cancel. Call `onCancelled`, exactly like a blank ENTER.
  - **Pick list (single or multi):** cancel, exactly like `C`.
  - **Message box:** the "negative" answer. That's `No` for `YesNo`, `Cancel` for `YesNoCancel`, and `Ok` (dismiss) for `Ok`.
- An opt-out for apps that use ESC for something else, for example a `public bool EscapeCancelsDialogs { get; set; } = true;` on `SimulationApp`.
- Update the prompt texts that mention how to cancel so they include ESC.

**Done when.** Each of the three dialogs closes on ESC with the same callback its existing cancel path fires (tests for each, including the multi-select pick list and each message box button set). With the opt-out set to false, ESC does nothing in a dialog, as today.

---

## 3. Choose which button a message box starts on

**Problem.** A yes/no `MessageBox.Confirm` always highlights the first button (Yes), so a stray ENTER confirms. For destructive questions ("Unfollow 200 accounts?") the safe default is No.

**Workaround today.** After opening a Yes/No box, the app watches each tick until the box reports `MessageBoxData.Initialized` and focus is on it. Then it injects a Right Arrow key press to move the highlight to No:

```csharp
if (WindowManager.FocusedWindow is MessageBoxWindow w &&
    ((IWindow)w).UserData is MessageBoxData { Initialized: true, Buttons: MessageBoxButtonsEnum.YesNo })
    InputManager.SendKeyPress(ConsoleKey.RightArrow);
```

**Add.** An optional default-button parameter:
- `MessageBox.Confirm(simulation, message, onYes, onNo = null, MessageBoxResultEnum defaultButton = MessageBoxResultEnum.Yes)`
- the same on the general `Show(simulation, message, buttons, onResult, ...)` overload

`MessageBoxData.Initialize` stores it and the form starts its highlight there. An invalid default for the button set (for example `No` on an OK box) falls back to the first button.

**Done when.** `Confirm(..., defaultButton: No)` followed by ENTER calls `onNo`; the default call followed by ENTER still calls `onYes`.

---

## 4. Opening a dialog while another is open or closing

**Problem.** Only one dialog may be open at a time. Opening another while one is showing *or still closing* throws `InvalidOperationException("A message box is already open or closing…")` (the same for `SelectList` and `TextInputDialog`). This is very common: a dialog's own callback wants to show the next dialog (a confirm, then "Done!"), and at that moment the first one is still mid-close. Callers have to know to wait until `WindowManager.HasPendingRemovals` is false.

**Workaround today.** The app has its own UI queue (see item 5). It only drains when `!WindowManager.HasPendingRemovals`. It catches the exception by *matching its message text* and retries the same action on a later tick:

```csharp
catch (InvalidOperationException ex) when (ex.Message.Contains("already open"))
{
    _uiQueue.AddFirst(next); // try again next tick, keeping the order
    return;
}
```

**Add.** Pick one and document it:
- **(Recommended)** Opening a dialog while one is open or closing *queues* it. It opens automatically, in order, once the current one is gone. No exception for this case. Callbacks of earlier dialogs still fire before later dialogs open.
- **Or, at minimum:** a dedicated exception type (for example `DialogBusyException : InvalidOperationException`, so existing catches still work), plus a `public bool CanOpenDialog` on `WindowManager` or `SimulationApp`, so callers can check instead of string-matching.

**Done when.** Calling `MessageBox.Show` from inside another message box's `onDismissed` shows the second box after the first closes, with no exception (or, with the minimal option, throws the typed exception and `CanOpenDialog` is false at that moment). Three dialogs opened back-to-back appear in order.

---

## 5. Run code on the UI thread from background work

**Problem.** WolfCurses is single-threaded on the tick, but real apps do network and disk work on background tasks and then need to update the UI. There's no supported way to hand work back to the tick thread.

**Workaround today.** The app keeps its own locked `LinkedList<Action>` (`Post(Action)`). It drains that queue at the start of each tick, stopping while `HasPendingRemovals`, and the queue also carries the dialog retry from item 4.

**Add.** On `SimulationApp`:
```csharp
/// <summary>Runs an action on the tick thread at the next safe moment. Safe to call from any thread.</summary>
public void Post(Action action);
```
- Drain it once per tick, before windows tick and render. Run in FIFO order.
- Pause draining while a window is pending removal, so an action can't act on a half-closed window.
- If item 4's queueing is done, dialog opens from `Post` just work.
- An exception thrown by a posted action should go wherever unhandled tick exceptions go today (don't swallow it silently).
- Actions posted after `Destroy()` are dropped.

**Done when.** Actions posted from 10 threads at once all run exactly once on the tick thread (assert the thread id) in per-thread order, and none run while a window is pending removal.

---

## 6. Hooks for apps that want their own menu or screen handling

These are small changes that would have made item 1's workaround cleaner, and that any app replacing the built-in menu will want.

- **`OnFormChange` fires with a transient null form during `SetForm`.** `SetForm` calls `ClearForm()` first, which sets `Form = null` and calls `OnFormChange()`, and then `SetForm` attaches the new form and calls `OnFormChange()` again. An override that reacts to "no form" (for example to show a default form) sees a state that lasts only one call. Calling `SetForm` from there would be overwritten without `OnFormClosing`. BskySniffer has to defer to the next tick and re-check.
  - **Fix:** add a `protected virtual void OnFormChanged(IForm previous, IForm current)` that fires once per real change: from `SetForm` with both old and new forms, and from a plain `ClearForm` with `current == null`. Keep the old `OnFormChange()` for compatibility.
- **A default form.** Optionally, `protected virtual Type DefaultForm => null;`. When non-null, the window shows it whenever no other form is open (after `ClearForm` and at creation), and it's what "back to the menu" means. This makes "replace the built-in menu with my own form" a supported pattern.
- **Menu rendering hook.** Alternatively or additionally, make the menu body overridable: `protected virtual string RenderMenu()`, which by default returns what `RenderMenuCommands` builds today, called from `OnRenderWindow`.

**Done when.**
- A window with `DefaultForm = typeof(X)` shows X at start and after any `ClearForm()`.
- `SetForm(typeof(Y))` from X closes X (with `OnFormClosing`) and shows Y.
- `OnFormChanged` fires once per change with the right arguments.

---

## 7. Option to hide the debug status line

**Problem.** `SceneGraph.OnRender` always prints `[ | ] - Window(1): MainWindow(MainMenuForm) - ` at the top of every frame. It's useful while developing but looks like noise in a finished app, and it shares a line with `OnPreRender()`'s text.

**Workaround today.** The app starts its `OnPreRender` text with a newline so its own header sits on a clean line under the debug status.

**Add.** On `SimulationApp`, a `public bool ShowDebugStatus { get; set; } = true;` (or a protected virtual). When false, the spinner and window/form names are omitted and `OnPreRender()` starts the frame. Consider keeping just the spinner as a separate option, since it signals "not frozen".

**Done when.** With it off, the first line of `ScreenBuffer` is the first line of `OnPreRender()`; with it on, output is unchanged.

---

## 8. Tell a form how much room it has

**Problem.** A form that fills the screen (a paged table, a picture plus a list) has to know how many rows it can use. That's the console height minus:
- the status line,
- the app's `OnPreRender` lines,
- the prompt line,
- the bottom row, which the presenter never draws on (writing there scrolls the terminal).

None of these are exposed, so apps hard-code them.

**Workaround today.** BskySniffer has a hand-counted constant in its list screen, which has to be updated by hand whenever any of that chrome changes:

```csharp
/// <summary>Lines the form can't use: the window's title bar, the app's status line and a gap above it,
/// and the console's bottom row, which WolfCurses never draws on.</summary>
private const int WindowChromeRows = 4;
```

**Add.** A read-only way to get the body area for the current frame, for example `public (int Rows, int Columns) FormArea` on the window or the scene graph. It's computed from `AnsiConsole.SafeWindowHeight/Width()`, the status line (item 7), the line count of the last `OnPreRender()`, whether a prompt line is shown, and the reserved bottom row. Document exactly what it subtracts.

**Done when.** A form that renders exactly `FormArea.Rows` lines fills the screen without scrolling, in tests at several console sizes and with and without the status line and prompt.

---

## 9. Ship the XML docs in the NuGet package

**Problem.** The source has thorough `///` comments, but the package has no `WolfCurses.xml`, so IntelliSense in apps shows nothing. Consumers end up reading the source on GitHub or reflecting over the DLL.

**Add.** `<GenerateDocumentationFile>true</GenerateDocumentationFile>` in `src/WolfCurses.csproj`, so the XML file is packed next to the DLL. Missing-comment warnings (CS1591) can be suppressed with `<NoWarn>$(NoWarn);CS1591</NoWarn>` if needed.

**Done when.** `dotnet pack` produces a `.nupkg` containing `lib/net11.0/WolfCurses.xml`.

---

## 10. (Optional, larger) WebP in the built-in image decoder

**Problem.** `BuiltInImageDecoder` handles JPEG, PNG and GIF. Many web image sources serve WebP by default; Bluesky's avatar CDN is one.

**Workaround today.** BskySniffer rewrites every avatar URL to the CDN's `avatar_thumbnail/...@jpeg` form so it gets a baseline JPEG.

**Add.** A WebP decoder in `src/Graphics/Decoding/`, registered in the built-in decoder: lossy (VP8), lossless (VP8L) and alpha. It's a substantial piece of work, so it can be skipped. The library's `IImageDecoder` seam already lets an app plug one in, so at minimum document that seam with a short example.

**Done when.** Decoding small lossy, lossless and alpha WebP test images gives the expected pixel dimensions and closely matching colours against reference PNGs.

---

## After implementing

- Bump the package version and note each change in the changelog or README, including the new options and their defaults.
- Items 1 to 4 let BskySniffer delete code: its `MainMenuForm`, the ESC-to-dialog mapping in `SendKey`/`CancelDialog`, the Right-Arrow default-No trick, and the "already open" retry. Mention in the release notes which version adds each, so the app can be moved over.
