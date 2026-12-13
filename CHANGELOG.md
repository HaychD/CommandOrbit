# Changelog

## 1.4.0

### Changed

- Runs on .NET 11, so the `FrameworkDependent` builds now need the .NET 11 Desktop Runtime.
- Features are written in C# 15, which adds union types and arguments in collection expressions
  (`[with(capacity: 10), ..items]`). Features are recompiled once after updating.
- NuGet packages are matched against the .NET version CommandOrbit runs on.
- The compiler (Roslyn 5.12) keeps about 2 MB more in memory after it has been used and released.

### Fixed

- A feature that failed with its own timeout or cancellation, such as an `HttpClient` timeout, was reported
  as "was cancelled" even though <kbd>Esc</kbd> wasn't pressed. It now shows the error.
- An unexpected response from nuget.org left a search stuck on "Searching…".
- `--selftest` reported "ALL PASSED" even when one of the window tests failed.

## 1.3.6

### Changed

- Uses less memory while idle. Memory from opening the launcher was only freed once something else
  needed it, so it grew by about 3 MB each time the launcher opened. It is now freed a couple of seconds
  after the launcher hides or the editor or Settings closes.
- After compiling or code completion, the compiler now hands about 14 MB of unused memory back to Windows
  when it is released, instead of keeping it reserved.

## 1.3.5

### Changed

- If a feature ignores <kbd>Esc</kbd> for five seconds, the status line says so, instead of staying on
  "Cancel requested…".

### Fixed

- A feature that finished without showing anything (for example one that only opens a website) left
  "Running …" in the launcher's status line the next time it was opened. It now says the feature finished.
- Process handles from `ctx.Open`, the tray menu, Settings and restarting were not released straight away.
- A light square appeared in the editor's bottom-right corner when both scrollbars showed, which happens
  at larger text sizes. The same square could appear in any other scrolling area.

## 1.3.0

### Added

- 32-bit Windows (x86) builds, from the new `SingleFile-x86` and `FrameworkDependent-x86` publish profiles.

### Changed

- NuGet packages keep their native and architecture-specific DLLs for each Windows architecture, so 32-bit
  and 64-bit builds can share the same downloaded packages. A package downloaded by an older version that
  has native DLLs needs to be added again before a 32-bit build can use it.

### Fixed

- When nuget.org didn't respond in time, a search stayed on "Searching…" and a download said it was
  cancelled. Both now say the server timed out.
- Adding a package again in References (for example to repair it) had no effect until the editor was
  reopened, because the editor kept its earlier result.
- The "more queued" count while downloading included packages that were already queued or downloaded.
- Features named after reserved Windows names such as "Con", "Aux" or "Com1" couldn't be saved on older
  Windows versions. Their folder now gets an underscore ("Con_").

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
