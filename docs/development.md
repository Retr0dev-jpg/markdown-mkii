# Development and verification

How to build, test, and try the app without touching your own notes.

## Requirements

- Windows 10 1809 or later, x64.
- [.NET SDK 10](https://dotnet.microsoft.com/download), in the feature band that `global.json` pins (10.0.4xx; any patch of it works). CI installs the SDK from the same file, so a new SDK release changes neither the compiler (`LangVersion` is `preview` in the app) nor the warnings until `global.json` changes. `AnalysisLevel` is pinned in `Directory.Build.props` for the same reason.
- For debugging: Visual Studio with the WinUI app workload (Windows App SDK).

## Build and run

Before the first build, fill the local feed of the formula and diagram libraries (see [MkTeX and MkMermaid](#mktex-and-mkmermaid)):

```powershell
powershell -File scripts/fetch-libraries.ps1
```

In Visual Studio: open `MarkdownMkII.slnx`, select `MarkdownMkII.App`, the **Debug x64** configuration, the MSIX profile, and press **F5**. This is the recommended way to try the app: MSIX, resources, and Windows Hello behave as they do in real use.

From the command line:

```powershell
# Unpackaged app (produces MarkdownMkII.App.exe under bin/x64/...)
dotnet build src/MarkdownMkII.App -p:Platform=x64 -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true

# MSIX app
dotnet build src/MarkdownMkII.App -p:Platform=x64 -p:WindowsPackageType=MSIX -p:WindowsAppSDKSelfContained=false
```

The `Microsoft.Windows.SDK.BuildTools.WinApp` package lets `dotnet run` (and editors that use it, such as VS Code) register and start the MSIX app in Debug builds. Release builds turn it off (`EnableWinAppRunSupport`), so the Store and Velopack packages do not go through its targets.

## MkTeX and MkMermaid

Formulas and diagrams come from two separate LGPL v3 libraries, each with its own repository, tests, and NuGet releases: [MkTeX](https://github.com/Retr0dev-jpg/mktex) and [MkMermaid](https://github.com/Retr0dev-jpg/mkmermaid). Changes to formula or diagram syntax, layout, or SVG belong there; the app only adapts the scene to XAML (see [architecture](architecture.md#formulas-and-diagrams)).

`Directory.Packages.props` pins exact versions of both. `nuget.config` maps the `MkTeX` and `MkMermaid` packages to the local `.packages` folder (not versioned) and everything else to nuget.org, so restore never depends on a feed that might change. `scripts/fetch-libraries.ps1` reads these versions and downloads the matching `.nupkg` from the library's GitHub release `v<version>`. A release asset can be replaced without any commit in this repository, so the script accepts a package only if its SHA-256 matches `scripts/libraries.sha256`. A package already in the feed is checked the same way and downloaded again if it differs, and a different copy of the same version in the NuGet cache is removed, because restore would keep using it. `verify.ps1`, `build-store.ps1`, and the workflows run the script before restoring.

To update a library:

1. Release it from its repository: raise `VersionPrefix`, update `CHANGELOG.md`, and push the `v<version>` tag. The release workflow attaches the package to the GitHub release and, when the `NUGET_API_KEY` secret is set, publishes it to nuget.org.
2. Change the version in `Directory.Packages.props`, add the SHA-256 of the released package to `scripts/libraries.sha256` (the digest GitHub shows for the release asset, or `Get-FileHash` on the file you released), run `fetch-libraries.ps1`, and run the tests.

To try a library change before releasing it, pack it (`dotnet pack -c Release -o <folder>` in the library repository, both libraries in the same folder) and copy the packages into the feed:

```powershell
powershell -File scripts/fetch-libraries.ps1 -Source <folder>
```

Copied packages are not verified. The script also removes a different copy of the same version from the NuGet cache, so the next restore uses the copied package; close Visual Studio first if it holds the files. The next run without `-Source` puts the verified release back in the feed and in the cache, so a local build cannot end up in a Store package by mistake.

## Tests

| Project | What it checks |
| --- | --- |
| `tests/MarkdownMkII.Core.Tests` | Parsing, Markdown commands, preview, formulas and diagrams in the IR and the SVG export, the save queue, it/en resource parity and localized error codes |
| `tests/MarkdownMkII.Storage.Tests` | SQLite, search, history, attachments, import/export, encryption, integrity, 100,000 notes |
| `tests/MarkdownMkII.App.Logic.Tests` | Editor state, settings, recovery files, the integrity anchor, log redaction, shortcut keys per layout, the idle interval and the password delay |
| `tests/MarkdownMkII.App.RuntimeChecks` | Resource, formula/diagram drawing, and line number checks to run inside the app started from the debugger ([instructions](../tests/MarkdownMkII.App.RuntimeChecks/README.md)) |

The first three projects also run on Linux; the Windows-registry anchor test exits there without performing checks.

```powershell
# All tests, warnings treated as errors (TRX results in .artifacts/test-results)
./scripts/verify.ps1

# Tests plus a Release build of the app, both MSIX and unpackaged
./scripts/verify.ps1 -IncludeApp -Configuration Release
```

The script runs in Windows PowerShell (`powershell -File scripts/verify.ps1`) and in PowerShell 7 (`pwsh`). With `-AppBuild MSIX` or `-AppBuild Unpackaged` it builds only one variant.

## Continuous integration

- `.github/workflows/core-tests.yml` (Verification) runs the tests on Linux and `verify.ps1 -IncludeApp` on Windows, on pushes to `main` and `cursor/**` and on every pull request. Other branches are checked once a pull request is open. For pull requests it also builds what the release ships: the self-contained ReadyToRun publish and the x64 + ARM64 Store bundle.
- `.github/workflows/release.yml` publishes a versioned release, marked **Latest**, with the installer and the portable zip (see [Versioning](#versioning) and [Installer and updates](#installer-and-updates)), on every push to `main` that changes more than documentation (`*.md`, `docs/`, `LICENSE`), tests (`tests/`), and the workflow and Dependabot files (`.github/`), none of which is packaged. It first runs the Verification checks on the same commit and publishes nothing if they fail. A manual run (**Run workflow**) releases only from `main`; it is also how to release after a change to the workflows alone. Release runs wait for each other, so releases are published in push order; while one runs, only the newest waiting push is kept.
- Actions are pinned to commit SHAs, which Dependabot (`.github/dependabot.yml`) updates once a month, all in one pull request; merging it publishes no release. Only the release job gets a token with write access, and no checkout keeps the token in `.git/config`.

## Versioning

The version has a single source, `Directory.Build.props`:

- `AppVersionBase` holds `Major.Minor` and is changed by hand: raise the minor for new features, the major for incompatible changes (for example an archive the previous version cannot open).
- The patch number is `VersionPatch`. The release workflow sets it to the GitHub Actions run number, so every release gets a new version (`1.0.42`). Local builds use `0` and add the `-dev` suffix (`1.0.0-dev`).
- The run number counts per workflow file: renaming or recreating `release.yml` restarts it at 1. The workflow then stops before building rather than publish a version lower than the newest release; raise `AppVersionBase` to continue.
- The .NET SDK appends the commit to the informational version (`1.0.42+<commit>`). The **About** page and the diagnostic report show both.
- The MSIX package identity gets the same version with a fourth part set to zero (`1.0.42.0`): the `StampAppxManifestVersion` target in `MarkdownMkII.App.csproj` writes it into the generated `AppxManifest.xml`. The `Version` in `Package.appxmanifest` is not used. These targets hook internal MSIX targets that a tooling update could rename, so `build-store.ps1` reads the version of every package in the Store bundle and fails if one differs.

Each release is tagged `v<version>` (for example `v1.0.42`), is marked **Latest**, and has notes that GitHub generates from the commits since the previous release. The workflow fails if the published executable does not carry the expected version.

## Installer and updates

Releases are packaged with [Velopack](https://velopack.io). The `vpk` tool runs in the release workflow, with the same version as the `Velopack` package in `Directory.Packages.props`, and produces:

| File | Purpose |
| --- | --- |
| `MarkdownMkII-<version>-Setup.exe` | Per-user installer (no administrator rights), Start menu and desktop shortcuts, uninstall from Windows settings |
| `MarkdownMkII-<version>-Portable.zip` | The same app without installation |
| `MarkdownMkII-<version>-full.nupkg`, `-delta.nupkg`, `releases.win.json`, `assets.win.json`, `RELEASES` | Update packages and the feed the app reads; the delta is built from the previous release |

In the app:

- `Program.cs` replaces the XAML-generated entry point (`DISABLE_XAML_GENERATED_MAIN`) so `VelopackApp.Build().Run()` runs before WinUI; it then calls `XamlGeneratedProgram.XamlGeneratedMain()`.
- `Services/AppUpdates.cs` checks the latest GitHub release at startup (the **About → Updates → Check at startup** option, on by default) and downloads a newer version in the background. The update is installed only after a normal close, when notes are saved and locked; **Restart and update** goes through the same close flow; if that close is cancelled (for example the unlock is refused), a later ordinary close installs the update without restarting.
- MSIX and development builds are not managed by Velopack: the Updates card says so and never checks.

Velopack installs the app in `%LOCALAPPDATA%\MarkdownMkII`, while the notes stay in `%LOCALAPPDATA%\Markdown MkII`, so uninstalling or updating never touches them. Code signing is not configured yet; Velopack can sign the setup and the packages with `vpk pack --signParams` once a certificate or a signing service is available.

## Trying the app with separate data

Only **Debug** builds can use a data folder other than the real one, so trials do not touch your notes. Release builds always ignore both of these mechanisms.

1. The `MARKDOWN_MKII_DATA_DIR` environment variable, set to an absolute path.
2. The file `.artifacts/debug-data-root.txt`, which contains an absolute path. This is for the MSIX profile, which does not always receive the environment variables from `launchSettings.json`.

Edit the file while the app is closed, and clear it when you finish so the app returns to the normal archive.

## Diagnostic report

**About → Report a problem** opens a new GitHub issue with a Markdown report already filled in, and copies the full report to the clipboard. The browser sends the prefilled address to GitHub before the user reviews it, so the prefilled issue holds only the metadata and the number of recent errors (`BuildAsync(includeErrors: false)`); the error lines are only in the copied report, to paste after review. **Copy report** only copies it. `Services/DiagnosticsReport.cs` builds the report, which contains:

- App version, commit, architecture, installation type (MSIX, Velopack setup, Velopack portable, or neither), build configuration, and update state.
- Windows version and build, .NET, Windows App SDK, app and Windows languages, theme, memory and uptime.
- Archive state (`NoteDatabase.DiagnosticsAsync`): schema, SQLite version, sizes, counts of notes, revisions and attachments, and the state of protection, Windows Hello, cleanup and integrity.
- The last 20 errors from the diagnostic log (only in the copied report).

It never contains note text or titles, passwords or keys. Paths inside the user profile become `%USERPROFILE%`, and the Windows user name becomes `<user>`. The log itself keeps absolute paths out of error messages (`LogRedaction`): each becomes `<path>` plus its extension, and with protection configured only the exception type and HRESULT are written. The author (`Authors`) and the repository address (`RepositoryUrl`) are set in `Directory.Build.props` and read by `Services/AppLinks.cs` from the assembly.

## Microsoft Store

Every release run also builds the Store package with the same version, `MarkdownMkII-<version>-Store.msixupload`: an x64 + ARM64 bundle, not signed, because the Store signs it. It is attached to the workflow run as an artifact (kept 90 days), not to the release, because nobody can install an unsigned Store package. Download it from the run page in **Actions** and upload it to Partner Center. The package depends on the Windows App SDK runtime, which the Store installs automatically.

To build it locally, with the .NET SDK alone:

```powershell
./scripts/build-store.ps1 -VersionPatch 42   # use the patch of the GitHub release you are submitting
```

The upload goes to `artifacts\store`. The script deletes its output folder before building, so another `-OutputDir` must be new, empty, or inside `artifacts`; otherwise it stops.

**Automatic submission (optional).** Once the app is live in the Store, the workflow can submit each new version for certification. It needs a Microsoft Entra app with the **Manager** role in Partner Center (Account settings → User management → Microsoft Entra applications), then in the GitHub repository:

- the variable `MSSTORE_APP_ID` (Settings → Secrets and variables → Actions → Variables): the Store ID of the app, such as `9N…`;
- the secrets `AZURE_AD_TENANT_ID`, `AZURE_AD_APPLICATION_CLIENT_ID`, `AZURE_AD_APPLICATION_SECRET`, and `SELLER_ID`.

Without the variable the submission steps are skipped. A failed submission, for example while the previous one is still in certification, shows a warning but does not block the GitHub release.

- `Identity` `Name` and `Publisher` and `PublisherDisplayName` in `Package.appxmanifest` must match **Product management → Product identity** in Partner Center. Changing them changes the package identity, and with it the data folder of the MSIX app.
- The only target device family is `Windows.Desktop`; in Partner Center select only **Windows 10/11 Desktop**.
- In the Store copy, automatic updates come from the Store: Velopack does not manage MSIX, so the app never downloads updates itself.
- The runtime identifier follows the requested `Platform`, and `RuntimeIdentifiers` lists every supported runtime (`win-x64` and `win-arm64`; there is no x86 build), so a single build can produce the ARM64 package on an x64 PC.

## App icon

`scripts/generate-icons.ps1` draws the icon in code (the Markdown mark on a rounded light-to-medium blue square) and writes everything into `src/MarkdownMkII.App/Assets`:

- `AppIcon.ico`, with sizes from 16 to 256 pixels: the executable icon (`ApplicationIcon`), the window icon of the unpackaged build, and the setup icon (`vpk pack --icon`).
- The MSIX images (`Square44x44Logo`, `Square150x150Logo`, `Wide310x150Logo`, `StoreLogo`, `SplashScreen`) at every scale, plus the `targetsize` variants used by the taskbar, Start, and Explorer.

To change the icon, edit the colors or the shapes in the script and run it again (`powershell -File scripts/generate-icons.ps1`); it replaces all images in the folder. Do not edit the generated images by hand.

## Conventions

- **Encoding:** C#, XAML, RESW, project files, the solution, the manifest, and PowerShell scripts are UTF-8 **with BOM** (see `.editorconfig`); without a BOM, Visual Studio reads files that contain only ASCII as Windows-1252. Documentation, JSON, and YAML are UTF-8 without a BOM.
- **Warnings:** every build treats warnings as errors (`TreatWarningsAsErrors` in `Directory.Build.props`, plus `-warnaserror` in CI), so new warnings must not appear. NuGet vulnerability advisories (NU1900–NU1904) stay warnings, so a newly published advisory does not block unrelated work; the weekly `.github/workflows/package-advisories.yml` restores every project with them as errors and fails until the package is updated.
- **Package versions:** only in `Directory.Packages.props` (Central Package Management); a `PackageReference` has no `Version`. The app and `App.Logic.Tests`, which compiles `NoteEditorViewModel.cs` too, therefore always use the same toolkit.
- **Interface text:** every string exists in `src/MarkdownMkII.App/Strings/it/Resources.resw` and `src/MarkdownMkII.App/Strings/en-US/Resources.resw`, with the same keys and the same placeholders. `ResourceParityTests` checks this, and that every key used in code, in XAML (`x:Uid`, `x:Bind` calls to `Strings`) and in the manifest exists, and that every key is used (keys built at run time are listed in the test).
- **Counts:** a number goes after a label (“Matches: {0}”, “Risultati: {0}”), so the text stays correct for one item; the resources have no plural forms.
- **Commands:** every editor command is registered once in `EditorPalette`. Menus, shortcuts, and command search read from there.
- **Code comments:** in English and brief, only to explain constraints the code alone does not show.

## Recommended manual checks

Repeat these with F5 after changes to the editor, menus, or security:

1. **Context menu:** select text by dragging and by double-click, and confirm the menu does not open on its own. Right-click and Shift+F10 open it; an outside click and Esc close it without reopening it and without losing the selection.
2. **Format:** use Format from the toolbar and from the right-click menu on the same selection, then undo.
3. **Markdown structures:** move between text, a table, a list, a heading, and a code block. Contextual groups (table, lines) must follow the structure, and must not treat code samples as tables.
4. **Saving:** type, close the note, and reopen it; close the app and start it again.
5. **Opening from Explorer:** with the app closed, open a `.md` file with Markdown MkII; it must open directly, with its path in the status bar and no import dialog. Edit it and confirm that the file on disk changes and keeps its encoding and line endings. While the app is running, open another file, then change it in another editor and type in the app: the Reload/Overwrite dialog must appear. Select two files in Explorer and open them together: the import dialog must appear.
6. **Security:** see [protected notes](protected-notes.md#checks) (Windows Hello, lock, integrity dialog).
7. **Interface:** Italian and English, light and dark theme, a narrow window. Also set the app theme opposite to the Windows theme, and try a Windows contrast theme: hovered and selected notes, the selection checkboxes, the focused editor background, and the status bar must stay readable.
8. **Scrolling and line numbers:** in a long note with wrapped lines, select text by dragging slowly, scroll with the wheel, drag the minimap, and switch between Editor and the split views. Selection and scrolling stay smooth, the minimap leaves the caret where it was, the preview follows the editor without bouncing back, the top line stays in place across a view switch, the preview shows the whole note right after you type in Editor and switch back, and the line numbers stay on the first row of their lines (`EditorChecks`, see the [runtime checks](../tests/MarkdownMkII.App.RuntimeChecks/README.md)).
9. **Formulas and diagrams:** import `tests/MarkdownMkII.App.RuntimeChecks/Samples/Formulas and diagrams.md` and check the preview in both themes and with zoom, an invalid formula and diagram (localized error box), and the HTML export.
10. **Links and images:** import `tests/MarkdownMkII.App.RuntimeChecks/Samples/Links and images.md` with the app theme opposite to the Windows theme. Linked badges and formulas open their link, network images stay text, network links explain that they are not opened, the two `data:` images are drawn while the third shows its alt text, and the colors of text, code, and formulas follow the app theme; print it in dark theme and check that the pages are light (`PreviewChecks`).
