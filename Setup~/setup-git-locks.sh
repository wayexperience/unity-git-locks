#!/usr/bin/env sh
# One-time onboarding for Git LFS locking on a Unity repo (macOS/Linux, or Git Bash on Windows).
#
# Usage (run from anywhere inside the repo):
#   sh setup-git-locks.sh [soft|hard] [lfs-username]
#
# What it does:
#   - git lfs install
#   - installs .gitattributes (soft or hard template) if you don't have one yet
#   - sets lfs.setlockablereadonly (false for soft, true for hard)
#   - configures the UnityYAMLMerge smart-merge driver
#   - installs the `git sync` alias (push + release my finished locks)
#   - stores your LFS username so `git sync` only touches your own locks

set -e

MODE="${1:-soft}"
USERNAME="${2:-}"

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
REPO_ROOT=$(git rev-parse --show-toplevel)
cd "$REPO_ROOT"

echo "Repo: $REPO_ROOT"
echo "Mode: $MODE"

# 1. LFS
git lfs install

# 2. .gitattributes
if [ -f "$REPO_ROOT/.gitattributes" ]; then
    echo ".gitattributes already exists, leaving it untouched (compare with the template in Setup~ if needed)."
else
    if [ "$MODE" = "hard" ]; then
        cp "$SCRIPT_DIR/gitattributes.hard.template" "$REPO_ROOT/.gitattributes"
    else
        cp "$SCRIPT_DIR/gitattributes.template" "$REPO_ROOT/.gitattributes"
    fi
    echo "Installed .gitattributes ($MODE)."
fi

# 3. Lock mode
if [ "$MODE" = "hard" ]; then
    git config lfs.setlockablereadonly true
else
    git config lfs.setlockablereadonly false
fi
echo "Set lfs.setlockablereadonly = $(git config --get lfs.setlockablereadonly)"

# 4. UnityYAMLMerge driver. The binary ships with the Unity Editor; adjust the path below to your
#    install if the merge driver is not found. Common locations:
#      macOS:   /Applications/Unity/Hub/Editor/<version>/Unity.app/Contents/Tools/UnityYAMLMerge
#      Windows: C:/Program Files/Unity/Hub/Editor/<version>/Editor/Data/Tools/UnityYAMLMerge.exe
git config merge.unityyamlmerge.name "Unity SmartMerge"
git config merge.unityyamlmerge.driver 'UnityYAMLMerge merge -p %O %B %A %A'
git config merge.unityyamlmerge.recursive binary
echo "Configured UnityYAMLMerge driver (verify the 'UnityYAMLMerge' binary is on your PATH)."

# 5. git sync alias
mkdir -p "$REPO_ROOT/.githooks"
cp "$SCRIPT_DIR/git-sync.sh" "$REPO_ROOT/.githooks/git-sync.sh"
cp "$SCRIPT_DIR/git-sync.cmd" "$REPO_ROOT/.githooks/git-sync.cmd"
chmod +x "$REPO_ROOT/.githooks/git-sync.sh" 2>/dev/null || true
git config alias.sync '!sh "$(git rev-parse --show-toplevel)/.githooks/git-sync.sh"'
echo "Installed 'git sync' alias."

# 6. Username
if [ -n "$USERNAME" ]; then
    git config wayLocks.username "$USERNAME"
    echo "Stored LFS username: $USERNAME"
else
    echo "NOTE: set your LFS username so 'git sync' only releases your own locks:"
    echo "      git config wayLocks.username <your-forgejo-username>"
fi

cat <<'EOF'

Done. Remaining manual steps (once per project):
  - Commit .gitattributes and .githooks/ so the team gets them.
  - In Unity: Project Settings > Editor > Asset Serialization = Force Text,
    Version Control Mode = Visible Meta Files.
  - In Unity: Preferences > Git Locks > set your Git host username (same as wayLocks.username).
  - Tune the lock policy in Project Settings > Git Locks.
  - Verify locking works against your server:  git lfs lock <somefile> && git lfs locks && git lfs unlock <somefile>
EOF
