# Known limits

What the app deliberately does not do, or does only in part. Extending any of these is a new feature, not a bug fix.

## Content and preview

| Area | Current behavior |
| --- | --- |
| YAML front matter | Top-level keys, block lists, and multiline values. Edits touch only the affected line. This is not a full YAML interpreter: nested maps do not become fields. |
| Diagrams | [MkMermaid](https://github.com/Retr0dev-jpg/mkmermaid#not-supported) draws all 23 Mermaid diagram types natively, with themes, directives, `classDef`, and `style`. `click` links and tooltips do nothing; Font Awesome and Iconify icons, mindmap `::icon()` and `:::class`, architecture icon packs, and C4 `$sprite`/`$link` are not drawn. Layouts are close to Mermaid's but not pixel-identical, and ELK uses the layered layout. PlantUML and DOT support only the subset that converts to a flowchart or sequence diagram; anything else stays a code block, except PlantUML dialects without a converter (such as `@startfiles` or `@startchen`), which show their lines as a plain list. A PlantUML or DOT source longer than 50,000 characters, a DOT graph with subgraphs nested more than 32 levels deep, or a source whose diagram would exceed MkMermaid's limits also stays a code block. |
| Math | [MkTeX](https://github.com/Retr0dev-jpg/mktex#not-supported) lays out TeX math mode (AMS symbols and environments, macros, `\tag`) with STIX Two Math. Text-mode paragraphs, `\verb`, `\href` links, `CD` diagrams, `\sideset`, `\mathchoice`, and OpenType kerning are not supported. HTML export draws formulas as SVG; Copy as HTML keeps the TeX source. |
| Embedded notes | At most 4 levels and 32 embeds per note, repeated and nested ones included; notes longer than 200,000 characters are not embedded, but count toward the 32. Cycles and limits show a placeholder: a note or section cannot embed itself, directly or through others, but a section can embed another section of the same note. |
| Network locations | Links and images that point to another computer (`\\server\share`, `//server/...`, `file://server/...`) are never opened or loaded, not even with remote images allowed, because Windows would send your sign-in credentials to that computer. A note opened from a network share therefore shows its relative images as text. |
| Images in the note | An image written into the note as a `data:` URL is shown only when it holds a valid image of at most 2 MB; otherwise the preview shows its alt text, or the start of the URL, never the whole URL. |
| Large documents | At 1,000,000 characters or 10,000 lines, or above 20,000 colored spans (a very long table), highlighting is reduced. Parsing and preview can still take time. Files over 50 MB are neither opened nor imported (`DocumentStore.MaxFileBytes`). |
| Heading numbers | **Number headings** tells its own numbers from numbers in a title by their form: one dotted part per level. In a note numbered before (every heading title that starts with a digit has a number of that form, and a top-level heading is 1), all of them are replaced, also after sections were moved or deleted, so a heading added later as `# 2024 review` loses its 2024. Otherwise only numbers at most one above the new number are replaced, and `# 2024 review` keeps it. |
| Periodic notes | Commands exist to create daily, weekly, monthly, quarterly, and yearly notes, but there is no calendar view. |

## Archive

- One note is open at a time; there are no tabs.
- Folders are not watched. Markdown files are imported on request, and the originals are not modified.
- An attachment can be at most 256 MB, and Markdown files larger than 50 MB are not imported (the import reports them).
- A Markdown file opened from Explorer is edited in place, outside the archive: it has no protection, history, favorites, labels, attachments, or `note://` links, and it cannot be exported, printed, or shared. A change by another program is detected only when saving. A file with mixed line endings is saved with the most common one (LF on a tie), so lines that used another ending change too.
- There is no sync between devices. Opening the same archive from more than one PC at the same time is not supported.

## Security

The limits of protection (memory, the paging file, and restoring the whole archive by someone who controls the Windows account) are described in [protected notes](protected-notes.md). Changing the password does not revoke older copies of the archive, for example in a sync service's version history: they keep opening with the earlier credentials and, until the recovery code is renewed or used, lead to the current master key ([rotation is not revocation](protected-notes.md#use)).

## Platform

- Windows only, x64; there is no x86 build. The Microsoft Store package also contains an ARM64 build, which CI builds but does not test on ARM64 devices.
- Custom shortcuts use letters, digits, F1–F12, navigation keys, and the keys that type `/ [ ] + - , .` on the current layout. Other keys (numpad, Insert, F13–F24, letters such as ò or ù) cannot be assigned.
- Releases contain the installer and the portable zip, both unpackaged and not yet code-signed, so SmartScreen can warn on first run. The signed MSIX is distributed only through the Microsoft Store, which signs it (see [development](development.md#microsoft-store)).
