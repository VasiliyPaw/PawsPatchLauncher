# Reborn diagnostics and installation retirement

The Reborn page opens the selected channel's diagnostics directory using Windows
Known Folder `LocalApplicationData`:

- `KohanReborn/Beta/diagnostics`
- `KohanReborn/Stable/diagnostics`

This button remains available during downloads and updates. Installation directory
names remain `Beta` and `Release`; `Stable` is the user-data channel name. Launching
the game sets the child process environment `KOHAN_REBORN_CHANNEL=Beta` or `Stable`.
No global environment or ordinary user profile is modified by the launcher.

An update verifies the archive, extracted file hashes and final installation,
records a per-build file receipt in `<install-channel>/.receipts`, then atomically
updates `active.json`. Only after activation does it attempt retirement of older
identified installations under that channel's `builds/<buildId>` directories.
The other channel and unknown directories are excluded.

Before removing each old installation, it preserves and reads back:

- The channel's existing user profile, including unknown files and empty folders.
  Previously archived `diagnostics/legacy` is kept separately rather than recursively
  duplicated into every profile snapshot.
- All old installation profile files, modified packaged files and unknown files.
  For a previous active build predating file receipts, **all** installation files
  are preserved because the launcher cannot distinguish packaged and user data.
- Old diagnostics, once per build, under
  `diagnostics/legacy/<buildId>/installation/<original-relative-path>`, with original
  filenames, creation/write dates and `origin.json` recording source and build.

Verified profile/install snapshots and their `preservation.json` are outside the
game profile in
`LocalApplicationData/KohanReborn/LauncherRecovery/{Beta|Stable}/<buildId>/<snapshotId>`.
They are retained, never silently pruned. Consequently the first upgrade of an
installation without a receipt can retain its entire old payload there. Later
receipt-backed upgrades discard unchanged packaged files while keeping user data.

Running or ambiguous processes, changed files, links/junctions, unidentified build
folders, conflicting diagnostic origins, failed backup creation/readback and any
uncertain path prevent removal of the affected old installation. Failed or cancelled
installation before activation never starts retirement. Cleanup failure after
activation keeps the valid new installation usable; details are recorded in
`<install-channel>/.cleanup/last.json`.

Retirement first renames a verified old tree, checks it again and deletes only
individually reverified files. It does not recursively delete unexpected new files.
An interrupted/failed retirement attempts to restore the previous directory name.

Tests use only synthetic installations and profiles on G:. No installed D: build,
ordinary user profile or actual game process is used for testing.
