# Protected notes

How encrypted notes work: use, keys, saving, lock, integrity, memory, backup, and checks. The code is in `src/MarkdownMkII.Storage` (archive and encryption) and in `src/MarkdownMkII.App/Services/NoteSecurity.cs` (dialogs, lock, and unlock).

## Use

From a note's menu, **Protect note** configures protection when needed and converts that note; a lock that starts before the conversion, for example while the open note is saved, cancels it. The single password must contain at least 12 characters, of which at least 5 are distinct (`PasswordPolicy`, enforced both by the dialogs and by the archive); confirmation, paste, and a passphrase are available. The recovery code must be downloaded and kept apart from the archive; when it is typed or pasted, only its hex digits count, so spaces, line breaks, and any kind of dash between the groups are ignored. Confirmation is enabled only after the file has been written successfully (through a temporary copy, so no partial file is left); the prepared credentials are activated only when you confirm. If the dialog closes before you confirm (cancel or lock), the files saved from it are deleted, because their code never became valid. Setup, recovery, and renewal follow the same flow. Recovery and renewal open a new session, so renewal first unlocks the notes, and both end with the same integrity check, pending-draft restore, and damaged-notes warning as an unlock. Setup ends with the same integrity check, for a file that this device sealed before (for example an older copy put back by hand). Migration does not protect any existing note automatically.

**Settings → Security** holds the password, Windows Hello, recovery, visibility, the idle interval, and manual lock. Unlock applies to every protected note. The default interval is 5 minutes, chosen from 1, 5, 15, and 30; any other value found in the archive (`IdleLock`) is treated as 5 minutes. Locking or suspending Windows ends the session; merely switching applications does not end it immediately.

The title and organization are public by default. **Hide all details** removes the public copies of title, category, tags, color, and favorite for protected notes, damaged ones included. A category that only protected notes use then stays private; giving it to an unprotected note makes it public under the same id (or, if a public category already has that name, uses that one). While locked, those notes are labeled "Protected note", so following a link by title or creating a daily or weekly note first asks to unlock when no visible note has that title. The text preview is not stored in plaintext. Unlock makes the data available in memory, without converting the notes on disk. Both settings are stored unencrypted and are not authenticated. An idle interval other than 1, 5, 15, or 30 reads as 5. While the app runs, only the setting itself turns **Hide all details** off: a value turned off in the file is not adopted, and the next unlock turns it back on in the file. When the app starts with details shown but the public copy of a protected note differs from its private details (only an edit outside the app does that), unlock turns **Hide all details** back on before anything is published. Without such a note (when no readable protected note has a title, category, tag, color, or favorite), a flag found off in the file when the app starts is accepted, as is an idle interval changed to another allowed value.

Windows Hello uses the gesture configured in Windows, including the Windows PIN when the system offers it. The app has no separate PIN. The password and the recovery code are still required to open the archive from another device. Cancelling Hello does not produce repeated prompts.

Changing the password, recovering, and renewing the code rotate the master key: note keys are re-encrypted with a new key, the password and recovery wrappers and the verifier are rebuilt, then the WAL and free pages are cleaned (checkpoint and VACUUM). Previous passwords and codes therefore no longer open the current file, not even its WAL or free pages. So that rotation can also happen during a plain password change, the recovery secret is stored encrypted with the master key (`Protection.RecoverySecret`). In archives created before this wrapping existed, a password change only runs the cleanup until the code is renewed or used; a recovery secret that is present but does not open makes the change fail instead of skipping rotation, and renewing the code repairs it. Rotation is not revocation: the note keys themselves never change, so a copy made before the change (for example in a sync service's version history) still opens with the old password and decrypts the current content of the notes it contains, and through its recovery secret it also leads to the current master key until the recovery code is renewed or used. After a suspected leak, also renew the recovery code and treat older copies as exposed. After every rotation, Windows Hello, which had encrypted the previous key, is turned off and must be turned on again.

Every dialog that checks the password or the recovery code (unlock, password change, recovery, new code, Windows Hello activation) shares one growing wait after each wrong attempt (`PasswordThrottle`: half a second per failure, up to 10 seconds). Idle tracking counts keystrokes, clicks, wheel movement, and pointer movement in the window, input in dialogs while the app is in the foreground, and pauses while a file picker is open. Copying the text of a protected note to the clipboard (copy commands, Ctrl+C/Ctrl+X, Ctrl+Insert, and Shift+Delete) asks for the same confirmation as plaintext export, print, and share, once per note and session. That copy is kept out of clipboard history (Win+V) and cloud clipboard (`ProtectedClipboard`). Dragging selected text out of the editor is not intercepted. Text in the preview of a protected note cannot be selected, so nothing is copied from there without that confirmation; a protected note embedded in an unprotected one can still be selected in that note's preview. With details hidden, a link inserted toward a protected note uses the label "Protected note" instead of the title. The recovery file contains only the archive, the date, the code, and instructions, with no titles and no note identifiers.

## Archive and keys

`NoteDatabase.Protection.cs`, `NoteDatabase.ProtectedNotes.cs`, and `NoteProtection.cs` implement protected notes and the SQLite 1 → 2 migration; `NoteDatabase.Credentials.cs` holds the credential flows the app uses (unlock, password change, and the prepare/commit of setup, recovery, and renewal); `NoteDatabase.Integrity.cs` adds the integrity seal (schema 3, below).

| Item | Persistence |
| --- | --- |
| Content and revisions | AES-256-GCM with a distinct random key per note |
| Metadata, outgoing links, and attachment names | Encrypted records of the owning note |
| Attachments | A private scope per note; an identifier derived with HMAC, under a subkey that HKDF derives from the note key, so content can be deduplicated without publishing the content hash |
| Note key | Encrypted with the archive's random master key |
| Master key | Copies encrypted with the key derived from the password and with the recovery code |
| Password | Not stored; PBKDF2-HMAC-SHA256, 600,000 iterations, a random 32-byte salt |
| Recovery code | 32 random bytes; the database stores only the master key wrapped with this code |

Every AES-GCM record has a format version, a random 96-bit nonce, and a 128-bit tag. Authenticated data includes the archive, the note, the item type, and, where relevant, the revision or attachment identifier. The archive identifier lives in the `Protection` row: an archive without that row or identifier (only an edit outside the app does that) does not open, and restore refuses such a backup. Changing the password, recovering, and renewing the code replace the master key (see above) and turn off the local Hello enrollment, which had encrypted the previous key.

The `WindowsHelloProtection` adapter requires a non-exportable RSA key from the **Microsoft Passport Key Storage Provider**, decryption usage, a mandatory authentication policy, and RSA-OAEP-SHA256. Activation proves the full cryptographic path before storing the enrollment. If the provider rejects the algorithm or the policy, activation fails with no fallback to another provider. The `UserConsentVerifier` availability check only decides whether to show the option: it does not unlock data.

`windows-hello.json` contains identifiers and the master key encrypted for that device, never the key in the clear. It is not included in backups. `settings.json` contains no credentials. Restoring preferences alone does not change protection.

## Concurrency, saving, and lock

SQLite operations and key derivation run off the UI thread. Reads, writes, conversions, and backups share the archive's serialization, so there are no intermediate reads during a conversion. Windows Hello prompts run outside it, so an open prompt never holds up saves or a lock. Data changes use transactions and WAL.

Autosave keeps the existing deadlines. For a protected note, the text is encrypted before the write. On lock, the editor surface is hidden and made read-only before the save finishes; an editor page opened meanwhile stays that way until the lock completes. The text, undo/redo, preview, panels, and session indexes are cleared; keys and mutable temporary buffers are wiped. The editor page also clears its text, preview, and panels whenever it is left for another page, and the view model lets go of it, so a lock while away finds nothing there. Session tokens and versions stop earlier operations from repopulating the UI.

Memory protection (`SecretMemory`, `ProcessHardening`):

- **Keys:** the master key, note keys, derived keys, and recovery secrets live in pinned heap buffers. The GC does not move them, so wiping leaves no orphaned copies. Keys held for the session are also locked in RAM with `VirtualLock`, where Windows allows it, and do not land in the paging file.
- **Decrypted text:** it is a .NET string and cannot be wiped; `RichEditBox` and Markdig accept only `string`. To reduce copies, the native `RichEditBox` history is disabled (`UndoLimit = 0`), because undo/redo uses only `TextUndoHistory`. After every lock, an aggressive GC with compaction, including the Large Object Heap, removes the released text and returns free pages to Windows; Windows zeroes them before reuse.
- **Crash:** at startup `WerSetFlags(WER_FAULT_REPORTING_FLAG_NOHEAP)` excludes the heap from Windows Error Reporting, so dumps do not contain note text.
- **Limits:** while a note is open, its text is in memory in the clear, and Windows can write parts of it to the paging file or the hibernation file. **Settings → Security → Disk encryption** recommends BitLocker or device encryption and opens the related Windows page. A process running as the same user can still read the app's memory while the note is open.

If saving fails, the latest edit is sealed with the note key before the session closes, and is also written to disk (`sealed-draft.json`: AES-GCM ciphertext bound to the note and the version only, no key). The draft therefore survives a crash or a forced close; a voluntary exit is allowed once the draft is on disk. After unlock the edit returns to the editor; the file is deleted only after the restored text has been saved. If the persisted version changed in the meantime, a new protected note is created with "(recovered edit)" in the name, and both versions are kept. If the note was deleted, the draft can no longer be decrypted and is discarded with a warning. Before clearing the editor, lock also reads from the control any text not yet synchronized, including an IME composition in progress.

Lock always runs to completion: even if sealing the draft fails, in-memory keys and the catalog are wiped, and the interface becomes responsive again as soon as no key remains in memory. Unsealed text is taken out of the editor and held, unsaved, by the view model: no view, command, or copy reaches it while locked, closing the app asks to unlock first, and the text returns to the editor on the next unlock. Lock also clears the sidebar search, the attachment cache, and the clipboard when it still holds protected text or a recovery code copied from its dialog (`ProtectedClipboard`, which also keeps them out of clipboard history), and `PreviewCaches.Clear` empties the formula, diagram, and text-measurement caches, which are keyed by note text and live only in memory, and the headings that diagnostics read from local Markdown files; this happens before the memory release, so the compaction collects them too. Formula and diagram sources are never logged: error boxes show them only in the preview.

## Search, resources, and data leaving the app

Encrypted texts (bodies, revisions, metadata, names, drafts) and protected attachments use format 2: an encrypted length and padding to 256-byte blocks, with the format bound into the authenticated data, so the size does not reveal the exact length. Format 1 remains readable. The note body is also bound to the row version (`body:{version}`): an older ciphertext copied over the current body is rejected. A row that holds ciphertext but is not marked protected is rejected instead of showing empty content. A damaged record does not block unlock: the other notes open, and the user is warned. A note whose metadata no longer opens but whose key and body do stays editable: saving, changing its details (title, category, tags, color, favorite), or unprotecting it rebuilds the metadata from the public copy (blank while details are hidden). An export stops writing if the session is locked in the meantime and removes partial attachments.

## Integrity: rolled-back rows or archive

AES-GCM authenticates every record, but an older, intact record is still valid. Schema 3 adds a seal over the whole protected archive:

- The `Integrity` table holds a SHA-256 fingerprint of every encrypted record: the note body and metadata, every revision, and every private attachment together with its name. Triggers on `Notes`, `Revisions`, and `Attachments` only enqueue the touched rows in `IntegrityPending`. They are pure SQL, so external tools that edit plaintext notes keep working. They are recreated on every open, so deleting or altering them does not stop the update.
- Before every commit (`Commit` in `NoteDatabase.Integrity.cs`, used by every transaction) the queued fingerprints are recomputed and the set is signed with HMAC-SHA256 together with the archive identity and a rising generation number. The seal key is random, encrypted with the master key (`Protection.IntegrityKey`), and re-encrypted on every credential rotation. Without the password, nobody can recompute the seal. While locked, the app cannot modify protected records. Rows queued by external tools therefore stay unsealed, do not block saves of plaintext notes, and are reported at unlock. Credential changes (password, recovery, renewal) touch no fingerprinted record and never seal, so queued rows stay queued even when the change is made while locked. A save on top of a file older than the anchor, or of one whose seal key is missing or cannot authenticate the anchor, is refused instead of sealed, so the anchor never moves back: only the first seal and an accepted report create a seal key. Unlock clears the queue, because detection compares fingerprints with the real records.
- After the commit, the generation and the seal are copied to an **external anchor** (`IIntegrityAnchor`, implemented by `IntegrityAnchorStore`). It lives in the user registry (`HKCU\Software\Markdown MkII\Integrity`), outside the archive folder, protected with DPAPI and authenticated with the seal key.
- At unlock (password, Hello, or recovery) the seal, every fingerprint against the real records, and the anchor are checked. The result is `NoteDatabase.IntegrityReport`:
  - **Modified notes:** rows rolled back, replaced, added, or removed, with titles in the dialog.
  - **Seal cannot be verified:** the seal or the fingerprints were altered, or the seal key was removed. Sealing replaces the pre-seal verifier, which only the master key can produce, and leaves an anchor, so an archive missing either proof is not treated as never sealed. A password change, recovery, or renewal writes the pre-seal verifier again only if the current one still is one, so it cannot recreate that proof after the seal key was removed. A truncated or mistyped seal key, verifier, or fingerprint gives this report too, instead of making unlock or recovery fail.
  - **Archive rolled back:** the file's generation is lower than the anchor's, or equal with a different seal, or the anchor was made with a different seal key (for example after accepting a report that replaced the key).
- The **Protected notes integrity check** dialog offers accepting the current state (`AcceptIntegrityAsync` rebuilds fingerprints and the seal and advances past the anchor's generation) or locking the notes, for example to restore a backup. Until a choice is made, writes to protected notes are rejected with `ArchiveIntegrityException`. Reads and plaintext notes stay available.
- Legitimate cases:
  - A file newer than the anchor (the anchor write was missed after a crash) is accepted and the anchor is updated.
  - A missing anchor is recreated.
  - Restoring a backup from the app forgets the anchor: the restored copy becomes the new reference.
  - A full reset deletes every anchor.
  - Older archives migrate to schema 3 with the fingerprints computed. On the first unlock they are sealed as they are (trust on first use), but only with the pre-seal verifier and on a device that holds no anchor for them.

Stated limit: someone who controls the Windows account can roll the archive and the registry back together. The anchor protects against someone who has access only to the archive file, for example a synced folder, a copy on another PC, or an external disk. Tampering done while the app is unlocked and in use is also outside the model: anyone who can do that can read the process memory directly. A counter that truly cannot be rolled back would require the TPM or a server.

Persistent search indexes only public content and public metadata. A second, in-memory SQLite index holds protected-note metadata while unlocked; it is cleared on lock. Protected-note content stays searchable only in the open note. Catalog queries stay paginated.

Protected images are read from memory; decoded images are kept for the session and dropped on lock. Embedded links to notes recognized as locked show a placeholder with an unlock action. Duplicating and extracting from a protected note create protected notes with new keys. Access to revisions and private attachments requires a valid archive session; attachment APIs accept the owning note's identifier.

Removing protection, export, print, and share require access and a confirmation of the plaintext exit. A private attachment opened in an external application first goes through an explicit export with a chosen destination, where it opens even on a network share, since the user picked it. The copy is written to a temporary file and moved into place only when complete, so a lock or a read error leaves nothing at the destination. A public attachment opens from a copy in the app's attachment cache, reused while its content matches the attachment and rewritten otherwise; a copy that another program still holds open (Word, Excel) stays as it is, since that program shows it. Public copies of shared attachments remain only while unprotected notes or revisions still need them.

## Cleanup and backup

Conversion sets a persistent maintenance marker. Cleanup rebuilds the indexes, uses FTS/SQLite secure delete, truncates the WAL, and compacts the database. The compaction's temporary copy holds only what the archive itself holds (ciphertext and public data) and goes to a temporary file rather than RAM, so a large archive does not need its size in memory. The marker is removed only on completion. If it is interrupted, maintenance resumes at initialization, before backup, through **Retry archive cleanup** in settings, or in the background after a successful save (at most every 5 minutes). A failure at initialization (for example a full disk) leaves the marker set without preventing the archive from opening; a backup still fails until cleanup completes, because it would copy the free pages too. It does not run inside a note save: a failure there does not fail the save, and does not block switching notes or closing. Attachment caches managed by the app are deleted in coordination with their writes; a cached copy still open in another program is logged and deleted at the next clearing instead of making the action fail.

Backups include encrypted data, the password and recovery wrappers, the integrity seal, and preferences. Restore accepts archives with schema 1, 2, and 3 and migrates them; it keeps a copy of the replaced archive, invalidates Hello, and makes the restored copy the new anchor reference. Backups, imported original files, exports, and other external copies created earlier are not modified by protection. Maintenance covers files the app manages, not system snapshots, third-party copies, or guaranteed physical erasure of the media. .NET strings and graphics objects are removed from live structures and compacted on lock (see above); beyond that, their physical release stays with the runtime and Windows.

## Checks

**Covered by automated tests** (`tests/MarkdownMkII.Storage.Tests`: `NoteProtectionTests`, `IntegrityTests`, `CredentialsAndBulkTests`; `tests/MarkdownMkII.App.Logic.Tests`: `IntegrityAnchorStoreTests`):

- Correct and wrong passwords, KDF parameters, ciphertext and AAD tampering, password change, recovery, and master-key rotation, all through the entry points the app uses (prepare and commit, unlock, password change); recovery codes pasted with line breaks or other dashes; a damaged recovery secret.
- Integrity:
  - a row rolled back, including with the trigger deleted;
  - an altered fingerprint, a removed revision, the seal key removed, also with a garbled verifier, on a copy from before the first seal, or before a password change, recovery, or renewal on a device without an anchor; the same changes leave a never-sealed archive trusted on first use;
  - a truncated or mistyped seal key, verifier, fingerprint, or generation, reported instead of failing unlock and recovery;
  - outside edits queued before a password change or a recovery made while locked, a save or credential change on top of an earlier copy, and a save on top of a copy without its seal key or under a replaced one, which never move the anchor back;
  - the whole file replaced with an earlier copy (detected only with the anchor);
  - an unwritten anchor, and external edits that do not block plaintext notes;
  - restore from backup, and reset;
  - DPAPI and registry round-trip of the anchor, an anchor that cannot be decrypted, and removal of every anchor.
- Migration and restore of schemas 1, 2, and 3, and backup consistency.
- Absence of the trial markers in the database, FTS, WAL, and free pages after cleanup.
- Private and shared attachments, duplication with distinct keys, a failed save with a sealed draft, and cleanup interrupted, resumed, or failing at startup.
- Hidden details: a visibility flag turned off in the file before the app starts, during a session, or while locked, an idle interval outside the allowed values, damaged notes when hiding, and notes with damaged metadata that stay editable.

**To try by hand** in the app started from Visual Studio with F5, because the tests use a simulated adapter and not the hardware:

- Windows Hello: a gesture required on every unlock, cancellation, unsupported hardware, restore on another PC.
- Idle lock, and locking or suspending Windows during an edit.
- The **Protected notes integrity check** dialog, for example by replacing `notes.db` with an earlier copy while the app is closed.
- Rendering of private attachments, print, share, and export with confirmation.
- Text in the preview of a protected note, formula and diagram errors included, cannot be selected.
- Formulas and diagrams in a protected note, then lock: `PreviewChecks` (in `tests/MarkdownMkII.App.RuntimeChecks`) draws them again from empty caches.
- The interface in Italian and English at different widths and text scales.

## References

- [.NET AesGcm API](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.aesgcm?view=net-10.0).
- [OWASP: password storage](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html).
- [Microsoft: consent verification and cryptographic protection](https://devblogs.microsoft.com/oldnewthing/20240924-00/?p=110308).
- [Microsoft: CNG key properties](https://learn.microsoft.com/en-us/windows/win32/seccng/key-storage-property-identifiers).
- [SQLite: FTS5 secure delete](https://www.sqlite.org/fts5.html#the_secure_delete_configuration_option).
