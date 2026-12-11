# CommandOrbit

A keyboard launcher for Windows where every command is a small C# script you write yourself, called a
feature or OrbitFeature (as simple as that sounds lol).

Press <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Space</kbd>, type part of a name and press <kbd>Enter</kbd>.
CommandOrbit compiles the feature if it changed and runs it. Features are written and edited inside the app.

<p align="center">
  <img src="docs/screenshots/launcher.png" alt="The launcher" width="680">
</p>

## Highlights

- Features are plain C# 14 on .NET 10.
- Built-in editor with code completion, syntax highlighting and error checking.
- Features can use DLLs from disk or packages from NuGet.
- Works at any display scale and on small screens.
- Uses about 15–25 MB of memory while idle in the tray.

It comes with five example features: Base64, New GUID, SHA-256 Hash, Unix Time and Open Features Folder.

## Screenshots

| Search | Choosing an option |
|---|---|
| <img src="docs/screenshots/search.png" alt="Searching" width="400"> | <img src="docs/screenshots/choose.png" alt="Choosing an option" width="400"> |

| Text result | Image result |
|---|---|
| <img src="docs/screenshots/result.png" alt="A text result" width="400"> | <img src="docs/screenshots/image.png" alt="An image result" width="400"> |

<p align="center">
  <img src="docs/screenshots/editor.png" alt="The editor" width="720">
</p>

| References | Adding a NuGet package |
|---|---|
| <img src="docs/screenshots/references.png" alt="The references window" width="400"> | <img src="docs/screenshots/references-downloading.png" alt="A NuGet package and its dependencies downloading" width="400"> |

<p align="center">
  <img src="docs/screenshots/settings.png" alt="Settings" width="400">
</p>

On a 1024 × 600 screen:

<p align="center">
  <img src="docs/screenshots/small-editor.png" alt="The editor on a 1024 by 600 screen" width="640">
</p>

| Launcher | Settings |
|---|---|
| <img src="docs/screenshots/small-launcher.png" alt="The launcher on a 1024 by 600 screen" width="400"> | <img src="docs/screenshots/small-settings.png" alt="Settings on a 1024 by 600 screen" width="400"> |

## Building

You need Windows 10 or 11 (64-bit or 32-bit) and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone <this repo>
cd CommandOrbit
dotnet run --project CommandOrbit\CommandOrbit.csproj
```

To build a single exe, use one of the publish profiles:

```powershell
dotnet publish CommandOrbit\CommandOrbit.csproj -p:PublishProfile=SingleFile
dotnet publish CommandOrbit\CommandOrbit.csproj -p:PublishProfile=FrameworkDependent
```

`SingleFile` (~70 MB, in `bin\publish`) runs anywhere. `FrameworkDependent` (~10 MB, in `bin\publish-lite`)
needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). On first launch the
exe unpacks itself to `%TEMP%\.net\CommandOrbit`, because the compiler needs the framework files on disk.

For 32-bit Windows, use `SingleFile-x86` or `FrameworkDependent-x86` instead. They publish to
`bin\publish-x86` and `bin\publish-lite-x86`.

## Writing a feature

Each feature is a class that implements `IOrbitFeature`. `Run` is called every time it's launched:

```csharp
public class Feature : IOrbitFeature
{
    public void Run(OrbitContext ctx)
    {
        string? mode = ctx.Choose("Base64", "Encode", "Decode");

        if(mode is null) return;

        string? input = ctx.Ask("Text", ctx.Clipboard);

        if(string.IsNullOrEmpty(input)) return;

        string result = mode == "Encode"
            ? Convert.ToBase64String(Encoding.UTF8.GetBytes(input))
            : Encoding.UTF8.GetString(Convert.FromBase64String(input.Trim()));

        ctx.Clipboard = result;
        ctx.Show(result, "Copied to clipboard");
    }
}
```

Features run on a background thread, so `Ask` and `Choose` can wait for input without freezing anything.
Both return `null` if you press Esc.

| `ctx` member | Description |
|---|---|
| `Ask(prompt, default)` | Asks for a line of text. |
| `Choose(prompt, options…)` | Asks you to pick an option. <kbd>Alt</kbd>+<kbd>1</kbd>–<kbd>9</kbd> pick directly. |
| `Show(text, title)` | Shows text in the launcher. |
| `ShowImage(bytes, title)` | Shows a PNG, JPEG, GIF, BMP, TIFF or ICO image. Returns `false` if it isn't one. |
| `Notify(message)` | Shows a short message at the bottom of the launcher. |
| `Clipboard` | Gets or sets the clipboard text. |
| `SetClipboardImage(bytes)` | Copies an image to the clipboard. |
| `Open(target, args)` | Opens a URL, file, folder or program. |
| `Query` | What was typed in the search box when the feature started. |
| `DataFolder` | The feature's own folder, for saving files. |
| `Cancellation` | Cancelled when you press Esc while the feature runs. |

The common `System` namespaces and `CommandOrbit.Sdk` are imported for you. `unsafe` code isn't allowed.

### DLLs and NuGet packages

Click **References** in the editor to add a DLL from disk or search NuGet. DLLs are copied into the
feature's `lib` folder. NuGet packages and their dependencies are downloaded to
`%AppData%\CommandOrbit\Packages` and shared between features.

### Where features are stored

```
%AppData%\CommandOrbit\
├─ settings.json
├─ error.log
├─ Packages\
└─ Features\
   └─ Base64\
      ├─ Feature.cs
      ├─ feature.json    name, keywords, icon, references, run count
      ├─ lib\            optional
      └─ icon.png        optional
```

You can copy a feature folder to back it up or share it. A `.cs` file dropped into `Features` is turned
into a feature the next time the app starts.

Features aren't sandboxed. They can do anything you can, so only run features you trust.

## Keyboard shortcuts

| Launcher | |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Space</kbd> | Open the launcher (can be changed in Settings) |
| <kbd>Enter</kbd> | Run |
| <kbd>Ctrl</kbd>+<kbd>E</kbd> | Edit |
| <kbd>Ctrl</kbd>+<kbd>N</kbd> | New |
| <kbd>Ctrl</kbd>+<kbd>D</kbd> | Favourite |
| <kbd>Ctrl</kbd>+<kbd>Delete</kbd> | Delete (to the Recycle Bin) |
| <kbd>Ctrl</kbd>+<kbd>,</kbd> | Settings |
| <kbd>Esc</kbd> | Cancel or close |

| Editor | |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>Space</kbd> | Show suggestions |
| <kbd>Tab</kbd> / <kbd>Enter</kbd> | Accept the selected suggestion |
| <kbd>Ctrl</kbd>+<kbd>B</kbd> | Check for errors |
| <kbd>Ctrl</kbd>+<kbd>S</kbd> | Save |
| <kbd>Ctrl</kbd>+<kbd>Enter</kbd> | Save and run |
| <kbd>F8</kbd> / <kbd>Shift</kbd>+<kbd>F8</kbd> | Next / previous error |
| <kbd>Ctrl</kbd>+wheel, <kbd>Ctrl</kbd>+<kbd>0</kbd> | Zoom, reset zoom |
| <kbd>Esc</kbd> | Close (twice to discard changes) |

## Command line

| Option | |
|---|---|
| `--show` | Open the launcher |
| `--new` | Open the editor |
| `--settings` | Open Settings |
| `--autostart` | Start in the tray without the splash screen |
| `--selftest <file>` | Run the tests and write a report |
| `--memtest <file>` | Write a memory report |

## How it works

Features are compiled with Roslyn, and the result is cached in `%LocalAppData%\CommandOrbit\BuildCache` so
unchanged features start straight away. Each run gets its own collectible `AssemblyLoadContext`, which is
unloaded when the feature finishes. The compiler is only loaded when it's needed and is released again
after 90 seconds of not being used.

```
CommandOrbit/
├─ App, BootSteps      startup, tray icon, global shortcut
├─ Core/Compilation    compiling, completion, loading and running features
├─ Core/Features       feature folders and the example features
├─ Core/References     DLL and NuGet references
├─ Sdk                 IOrbitFeature and OrbitContext
├─ UI/Windows          launcher, editor, references, settings, splash
├─ UI/Editor           completion popup, indentation, error markers
├─ UI/Controls         starfield, logo, icons
└─ Themes, Assets      styles, syntax colours, icon
```

Built with .NET 10, WPF, [Roslyn](https://github.com/dotnet/roslyn) and
[AvalonEdit](https://github.com/icsharpcode/AvalonEdit). See [CHANGELOG.md](CHANGELOG.md) for changes.
