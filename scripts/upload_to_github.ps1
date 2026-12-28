param(
    [Parameter(Mandatory=$true)]
    [string]$RepoUrl,
    [string]$Tag = "v2.0.0"
)

$ErrorActionPreference = "Stop"
Set-Location (Split-Path -Parent $PSScriptRoot)

if (-not (Test-Path ".git")) {
    git init -b main
}

git add -A
git status

$hasCommit = $false
try {
    git rev-parse --verify HEAD 2>$null | Out-Null
    $hasCommit = $true
} catch {}

if (-not $hasCommit) {
    git commit -m "Initial release: KingPaswel $Tag"
} else {
    $changes = git status --porcelain
    if ($changes) {
        git commit -m "Release KingPaswel $Tag"
    }
}

$remotes = git remote
if ($remotes -contains "origin") {
    git remote set-url origin $RepoUrl
} else {
    git remote add origin $RepoUrl
}

git push -u origin main
git tag -f $Tag
git push -f origin $Tag

Write-Host ""
Write-Host "Done! GitHub Actions is now building your Release ($Tag)." -ForegroundColor Green
Write-Host "Open your repository -> Actions / Releases tab to watch & download the .exe files."
