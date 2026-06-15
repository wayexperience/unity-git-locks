# One-time onboarding for Git LFS locking on a Unity repo (Windows PowerShell).
#
# Usage (run from anywhere inside the repo):
#   powershell -ExecutionPolicy Bypass -File setup-git-locks.ps1 [-Mode soft|hard] [-Username name]

param(
    [ValidateSet("soft", "hard")]
    [string]$Mode = "soft",
    [string]$Username = ""
)

$ErrorActionPreference = "Stop"

$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot = (git rev-parse --show-toplevel).Trim()
Set-Location $RepoRoot

Write-Host "Repo: $RepoRoot"
Write-Host "Mode: $Mode"

# 1. LFS
git lfs install

# 2. .gitattributes
if (Test-Path "$RepoRoot/.gitattributes") {
    Write-Host ".gitattributes already exists, leaving it untouched."
}
else {
    if ($Mode -eq "hard") {
        Copy-Item "$ScriptDir/gitattributes.hard.template" "$RepoRoot/.gitattributes"
    }
    else {
        Copy-Item "$ScriptDir/gitattributes.template" "$RepoRoot/.gitattributes"
    }
    Write-Host "Installed .gitattributes ($Mode)."
}

# 3. Lock mode
if ($Mode -eq "hard") {
    git config lfs.setlockablereadonly true
}
else {
    git config lfs.setlockablereadonly false
}

# 4. UnityYAMLMerge driver (adjust the path to your Unity install if needed)
git config merge.unityyamlmerge.name "Unity SmartMerge"
git config merge.unityyamlmerge.driver 'UnityYAMLMerge merge -p %O %B %A %A'
git config merge.unityyamlmerge.recursive binary

# 5. git sync alias
New-Item -ItemType Directory -Force -Path "$RepoRoot/.githooks" | Out-Null
Copy-Item "$ScriptDir/git-sync.sh" "$RepoRoot/.githooks/git-sync.sh" -Force
Copy-Item "$ScriptDir/git-sync.cmd" "$RepoRoot/.githooks/git-sync.cmd" -Force
git config alias.sync '!sh "$(git rev-parse --show-toplevel)/.githooks/git-sync.sh"'
Write-Host "Installed 'git sync' alias (use .githooks/git-sync.cmd if you don't have sh)."

# 6. Username
if ($Username -ne "") {
    git config wayLocks.username $Username
    Write-Host "Stored LFS username: $Username"
}
else {
    Write-Host "NOTE: set your LFS username: git config wayLocks.username <your-forgejo-username>"
}

Write-Host ""
Write-Host "Done. Then in Unity: Asset Serialization = Force Text, Version Control = Visible Meta Files,"
Write-Host "set your username in Preferences > Git Locks, and tune Project Settings > Git Locks."
