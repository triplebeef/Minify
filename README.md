# Minify

A native Windows drag-and-drop minifier for HTML, CSS, and JavaScript. The application is written in C# with WinForms and uses [NUglify](https://github.com/trullock/NUglify) in-process. It does not use Node.js, npm, Electron, or a browser runtime.

<img width="753" height="745" alt="min" src="https://github.com/user-attachments/assets/39131edb-d77f-46bd-8cb9-ab3d712ed3d2" />

## Build

Install the .NET 10 SDK, then run:

```powershell
dotnet restore --configfile NuGet.Config
dotnet publish Minify.csproj -c Release -o publish --no-restore
```

The result is `publish\Minify.exe`, a self-contained, single-file Windows x64 application. The target computer does not need Node.js or .NET installed.

To restore, test, publish, and compile the installer in one command, install Inno Setup 6 and run:

```powershell
.\build.ps1
```

Use `-SkipTests` or `-SkipInstaller` to omit those stages.

## Build the installer

After publishing the executable, compile the Inno Setup script:

```powershell
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\Minify.iss
```

The installer is written to `installer\output\Minify-Setup-1.0.3.exe`. It performs a per-user installation without an administrator prompt, creates a Start Menu shortcut, offers an optional desktop shortcut, and registers the app with Windows uninstall settings. The generated icon is applied to the executable, installer, Start Menu and desktop shortcuts, taskbar window, and uninstall entry.

## Test

```powershell
dotnet run --project tests\Minify.SmokeTests.csproj -c Release --configfile NuGet.Config
```

The smoke test checks recursive discovery, `.min` exclusion, HTML/CSS/JavaScript output, size reduction, and unsupported-file handling.

## Use

- Drop one or more files or folders onto the window.
- Supported files are `.html`, `.css`, and `.js`.
- A folder is searched recursively, while existing `.min` folders are skipped.
- Enable **Copy other file types to output** to copy unsupported files unchanged, without minification, and preserve the folder structure in the output.
- With the default destination, a single selection writes to its local `.min` folder. Multiple selections share one `.min` folder at their nearest common parent and retain their directory structure there.
- Choose an output folder to redirect a run while retaining the selected files' common directory structure.
- Double-click a completed row to reveal its output in Explorer.

Source files are never modified. Options are stored in `%LOCALAPPDATA%\Minify\minify.ini`.

## Implementation

- `MainForm.cs` contains the WinForms UI and drag/drop workflow.
- `MinifyEngine.cs` plans files and performs parser-based minification through NUglify.
- `AppSettings.cs` loads and saves the small INI settings file.
- `JobRow.cs` renders per-file progress and size savings.

The application targets Windows x64. To target another Windows architecture, change `RuntimeIdentifier` in `Minify.csproj` and publish again.
