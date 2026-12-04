<#
.SYNOPSIS
Follows a run of the release workflow (.github\workflows\release.yml) on GitHub until it ends, and says whether the release was published.

.DESCRIPTION
Nothing is tagged or pushed here: this only watches. publish-release.ps1 -Watch uses it after it pushes the tag, and the VS Code task watch-release runs it for a run that
is going already (the script that tagged was closed, or its watch broke).

Whether the run succeeded is what GitHub says about the run, not the exit code of "gh run watch": that is also non-zero when only the watching broke (the connection
to GitHub dropped, a rate limit) while the run goes on. So after every watch GitHub is asked what the run is: still going -> watch again; ended -> the conclusion decides
(only 'success' is a published release; failure, cancelled and timed_out throw); no answer -> ask again, and give up after 10 misses in a row (that says nothing about the run).
Needs the GitHub CLI, gh, signed in.

.PARAMETER Version
The version whose run to follow, for example 2.1.0 (a leading v is accepted): the run of the tag v2.1.0, which may take a minute to show up after the tag is pushed.
Left out: the latest run of the release workflow.
#>
[CmdletBinding()]
param(
    [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)

function Get-RunState {
    # What GitHub says about a workflow run: .status (queued, in_progress, completed) and, once it is completed, .conclusion (success, failure, cancelled, timed_out...).
    # $null when GitHub cannot be asked (no network, rate limit): that is not an answer about the run.
    param([Parameter(Mandatory)][string]$RunId)
    $json = gh run view $RunId --json status,conclusion 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $json) { return $null }
    try { ($json -join "`n") | ConvertFrom-Json } catch { $null }
}

if (-not (Get-Command gh -ErrorAction SilentlyContinue)) {
    throw 'gh, the GitHub CLI, is not installed (or not on PATH): it is needed to follow a run. Follow it on the Actions page of the repository.'
}

$origin = & git remote get-url origin
if ($LASTEXITCODE -ne 0) { throw 'git remote get-url origin failed: this folder has no GitHub remote.' }
$repo = ($origin -replace '\.git$', '') -replace '^git@github\.com:', 'https://github.com/'

$Version = if ($Version) { $Version.Trim().TrimStart('v', 'V') } else { '' }
if ($Version -and $Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "'$Version' is not a version. Use <major>.<minor>.<patch>, for example 2.1.0."
}

# The run of a tag that was pushed a moment ago is not listed at once; the latest run is there or it is not
$runId = $null
$tag = $null
$attempts = if ($Version) { 30 } else { 1 }
for ($i = 0; $i -lt $attempts -and -not $runId; $i++) {
    if ($i -gt 0) { Start-Sleep -Seconds 2 }
    $found = if ($Version) {
        gh run list --workflow release.yml --branch "v$Version" --limit 1 --json databaseId,headBranch --jq '.[0] | "\(.databaseId) \(.headBranch)"' 2>$null
    }
    else {
        gh run list --workflow release.yml --limit 1 --json databaseId,headBranch --jq '.[0] | "\(.databaseId) \(.headBranch)"' 2>$null
    }
    if ($LASTEXITCODE -eq 0 -and $found -match '^(\d+) (.+)$') { $runId = $Matches[1]; $tag = $Matches[2] }
}
if (-not $runId) {
    Write-Host $(if ($Version) { "The run of v$Version did not show up yet; follow it on $repo/actions/workflows/release.yml" } else { "No run of the release workflow was found: $repo/actions/workflows/release.yml" })
    return
}
Write-Host "Following the run $runId of $tag : $repo/actions/runs/$runId"

$state = $null
$noAnswer = 0
while ($true) {
    gh run watch $runId
    $state = Get-RunState $runId
    if ($state -and $state.status -eq 'completed') { break }
    if ($state) {
        $noAnswer = 0
        Write-Host "The run is $($state.status); watching it again."
    }
    else {
        $noAnswer++
        if ($noAnswer -ge 10) {
            throw "GitHub did not answer about the run $runId ($noAnswer times in a row). That says nothing about the run itself: see $repo/actions/runs/$runId"
        }
        Write-Host "GitHub did not answer about the run; asking again ($noAnswer of 10)."
    }
    Start-Sleep -Seconds 15
}
if ($state.conclusion -ne 'success') {
    throw "The release run ended with '$($state.conclusion)'. See $repo/actions/runs/$runId"
}
Write-Host "Published: $repo/releases/tag/$tag"
