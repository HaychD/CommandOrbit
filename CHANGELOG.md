# Changelog

## 1.2.5

### Changed

- Adding a NuGet package fades in a "Downloading" panel over the window with a spinner, the package being
  fetched, how many are left, and a Cancel button that stays in place (<kbd>Esc</kbd> also cancels).

### Fixed

- <kbd>Tab</kbd> and <kbd>Enter</kbd> didn't insert the selected completion; the list just closed.
- The search results flashed white while a NuGet package downloaded.
- Packages that ship Windows-specific DLLs (under `runtimes/win`) now get those instead of the
  generic ones, so they work when the feature runs. Dependencies are still downloaded with every package.

## 1.2.0

### Added

- Code completion in the editor: members after `.`, namespaces after `using`, and variables, methods,
  types and keywords in scope. <kbd>Ctrl</kbd>+<kbd>Space</kbd> opens it; the selected item shows its
  signature and documentation.
- References: add a local DLL or a NuGet package to a feature from the editor's **References** button.
- The `{holes}` in interpolated strings (`$"…"`, `$@"…"`, `$"""…"""`) have their own colour.
- Per-monitor DPI support. Windows open on the monitor under the mouse and shrink to fit small screens.

### Changed

- The global shortcut brings the editor forward while it's open instead of opening the launcher.
- Text is sharper: ClearType is enabled in every window and glyphs snap to whole pixels.

### Fixed

- Status messages no longer run under the buttons; long ones are shortened with the full text in a tooltip.
- The editor's starfield now animates when "Extra animations" is on.
- <kbd>Enter</kbd> after a fully typed word starts a new line instead of accepting the suggestion.
- Compile errors bring the launcher back if it had been hidden.
- NuGet downloads can be cancelled.
- Saving a feature that was deleted while open in the editor recreates it.
- `ctx.Notify` messages were overwritten and the launcher closed when the feature finished, so they were never seen. The launcher now stays open showing the message.
