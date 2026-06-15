# Git LFS locking setup (WAY fork)

These files configure a Unity repository for Git LFS file locking with Perforce-style auto-lock.
The folder ends with `~` so Unity ignores it; nothing here is imported as an asset.

## Quick start (per repo, once)

From inside the repo:

```sh
# macOS / Linux / Git Bash
sh Packages/com.wayexperience.unity-git-locks/Setup~/setup-git-locks.sh soft <your-forgejo-username>
```

```powershell
# Windows PowerShell
powershell -ExecutionPolicy Bypass -File Packages\com.wayexperience.unity-git-locks\Setup~\setup-git-locks.ps1 -Mode soft -Username <your-forgejo-username>
```

(Adjust the path if the package lives elsewhere, e.g. `Assets/...` or `Library/PackageCache/...`.)

Then commit `.gitattributes` and `.githooks/` so everyone gets them.

## Files

| File | Purpose |
|------|---------|
| `gitattributes.template` | `.gitattributes` for **soft** mode (advisory locks, files stay editable) |
| `gitattributes.hard.template` | `.gitattributes` for **hard** mode (lockable files read-only until locked) |
| `setup-git-locks.sh` / `.ps1` | One-time onboarding: LFS, attributes, config, `git sync` alias |
| `git-sync.sh` / `.cmd` | `git sync` = push current branch + release my finished locks |

## Soft vs hard

- **Soft** (recommended for Unity): `lfs.setlockablereadonly false`. Files always editable;
  the push is rejected on files locked by others. Least friction.
- **Hard** (Perforce-style): `lockable` attribute + `lfs.setlockablereadonly true`. Lockable
  files are read-only until you hold the lock. Stronger guarantees, more friction.

Set the same mode in Unity under **Project Settings > Git Locks**.

## The two ways to release locks

- **Artists**: click **Push & release my locks** in the Git Locks window (no terminal).
- **Devs**: run `git sync` from the command line.

Both push the current branch and release your locks only on files that are fully pushed
(clean working tree). Files you still have uncommitted changes on keep their lock.

## Verify against your server first

Before relying on any of this, confirm the server speaks the LFS locking API:

```sh
git lfs lock  Assets/SomeFile.prefab
git lfs locks
git lfs unlock Assets/SomeFile.prefab
```

The owner shown by `git lfs locks` must match the username you set in Unity and in
`git config wayLocks.username`.
