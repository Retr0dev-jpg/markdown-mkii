<img src="src/MarkdownMkII.App/Assets/Square44x44Logo.targetsize-96_altform-unplated.png" width="72" alt="Markdown MkII icon">

# Markdown MkII

> [!IMPORTANT]
> **This project is archived.** Markdown MkII has been rebuilt from scratch on a new codebase: **[markdown-mkii-rust](https://github.com/Retr0dev-jpg/markdown-mkii-rust)**, a completely redesigned version written in Rust. This repository is no longer maintained.
>
> Thank you to everyone who used the app, tested it and reported issues over time. Your support helped build the new version.

A fast, local Markdown note manager for Windows. Written in C# with WinUI 3.

Notes live in a single archive on your PC: no cloud, no account. You can protect the most private notes with a password.

## Download

From the latest [release](../../releases/latest), download one of:

- **`MarkdownMkII-<version>-Setup.exe`** (recommended): installs the app for your user, with Start menu and desktop shortcuts, and keeps it up to date from GitHub.
- **`MarkdownMkII-<version>-Portable.zip`**: extract the folder and start `MarkdownMkII.App.exe`; it can update itself too.

Nothing else needs to be installed. The files are not code-signed yet, so Windows SmartScreen may show "Windows protected your PC": choose **More info → Run anyway**.

Requirements: Windows 10 (1809) or Windows 11, 64-bit.

## What it does

- **Writing:** a Markdown editor with autosave, formatting, tables, find and replace, an outline, and a minimap.
- **Preview:** a native preview with wikilinks, links between notes, attachments, and embedded notes.
- **Formulas and diagrams:** TeX math and all Mermaid diagram types (plus simple PlantUML and DOT), drawn natively and offline, and exported to HTML as SVG.
- **Organization:** categories, tags, favorites, colors, archive, and trash, with full-text search.
- **History and backup:** up to 30 versions per note, plus full backups and archive restore.
- **Protected notes:** per-note AES-256 encryption, a recovery code, and optional unlock with Windows Hello ([details](docs/protected-notes.md)).
- **Import and export:** Markdown files and folders in; Markdown, HTML, print, and share out.
- **Interface:** Italian and English, light or dark theme, customizable shortcuts.

Imported files are copied into the archive. The originals are never modified.

## Where the data lives

- **Setup and portable builds:** `%LOCALAPPDATA%\Markdown MkII` (the app itself is installed separately, so updating or uninstalling it never touches your notes).
- **MSIX build:** the package data folder.

In both cases the folder contains `notes.db` (the notes) and `settings.json` (preferences). To move everything to another PC, use **Settings → Data → Backup**.

## Build from source

You need Windows and the [.NET SDK 10](https://dotnet.microsoft.com/download), in the feature band pinned by `global.json`.

```powershell
git clone https://github.com/Retr0dev-jpg/markdown-mkii
cd markdown-mkii
powershell -File scripts/fetch-libraries.ps1   # downloads MkTeX and MkMermaid into the local feed
dotnet build src/MarkdownMkII.App -p:Platform=x64
```

To develop, open `MarkdownMkII.slnx` in Visual Studio, select `MarkdownMkII.App` in the Debug x64 configuration, and press **F5**.

Tests:

```powershell
dotnet test tests/MarkdownMkII.Core.Tests
dotnet test tests/MarkdownMkII.Storage.Tests
dotnet test tests/MarkdownMkII.App.Logic.Tests
```

Documentation:

- [Development and verification](docs/development.md): build, tests, separate trial data, conventions.
- [Architecture](docs/architecture.md): how the archive, editor, and interface are organized.
- [Protected notes](docs/protected-notes.md): encryption, integrity, and security limits.
- [Known limits](docs/limits.md): what the app does not do.
- [AGENTS.md](AGENTS.md): a short guide for AI agents.

| Folder | Contents |
| --- | --- |
| `src/MarkdownMkII.Core` | Markdown parsing and transforms, preview |
| `src/MarkdownMkII.Storage` | SQLite archive, search, encryption, import and export |
| `src/MarkdownMkII.App` | WinUI 3 interface |
| `tests/` | Automated tests |

## Contributing

Issues and pull requests are welcome. To report a problem, use **About → Report a problem** in the app: it opens an issue with a technical report already filled in (version, Windows, archive state, recent errors) and never includes note text. See [CONTRIBUTING.md](CONTRIBUTING.md) for pull requests, [SECURITY.md](SECURITY.md) to report a vulnerability privately, and [PRIVACY.md](PRIVACY.md) for what the app stores and when it connects to the internet.

## License

Distributed under the [GNU General Public License v3.0](LICENSE). You may use, study, modify, and redistribute the program, including modified versions, provided that distributed versions stay under the same license and the source code remains available.

### Credits

- [MkTeX](https://github.com/Retr0dev-jpg/mktex) and [MkMermaid](https://github.com/Retr0dev-jpg/mkmermaid), by the same author, draw formulas and diagrams. They are separate libraries under the GNU Lesser General Public License v3.0 and ship as replaceable DLLs.
- MkTeX bundles the [STIX Two Math](https://github.com/stipub/stixfonts) font, © The STIX Fonts Project authors, under the SIL Open Font License 1.1.
- MkMermaid follows the syntax and themes of [Mermaid](https://github.com/mermaid-js/mermaid) and ports algorithms from dagre and d3 (MIT, BSD, and ISC licenses); its [third-party notices](https://github.com/Retr0dev-jpg/mkmermaid/blob/main/THIRD-PARTY-NOTICES.md) list them.
- [Markdig](https://github.com/xoofx/markdig) parses Markdown (BSD 2-Clause).
