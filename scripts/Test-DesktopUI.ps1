[CmdletBinding()]
param(
    [Parameter(Mandatory)][int]$AppPid,
    [Parameter(Mandatory)][ValidateSet('local','sandbox')][string]$Target,
    [Parameter(Mandatory)][ValidateSet('local','sandbox')][string]$AppScope,
    [switch]$TestingApproved
)
$ErrorActionPreference = 'Stop'
if (-not $TestingApproved) { throw 'Step 5 requires JAK approval. This script interacts with an already-running local app.' }
if ($AppPid -le 0 -or $AppScope -ne $Target) { throw 'Pass a positive PID and its matching execution target.' }
$scopeArgs = @(if ($Target -eq 'sandbox') { '--on'; 'sandbox' })
# Run only against a deliberately launched scratch workspace after approval.
# Do not launch or install anything, enable Windows features, or reach a provider here.
function Invoke-WinApp([string[]]$Arguments) {
    & winapp @Arguments @scopeArgs
    if ($LASTEXITCODE -ne 0) { throw "WinApp UI command failed: $($Arguments -join ' ')" }
}
$repo = Split-Path $PSScriptRoot -Parent
$capture = Join-Path $repo 'artifacts/ui'
New-Item -ItemType Directory -Path $capture -Force | Out-Null
$results = [Collections.Generic.List[object]]::new()
$pages = [ordered]@{
    NavOverview='GameFolder'; NavTranslate='ScriptPatterns'; NavEditor='ScriptSearch'
    NavContext='ContextTitle'; NavBuild='Action-build'; NavSettings='Provider'; NavHelp='OnHelp-'
}
try {
    Invoke-WinApp @('ui', 'wait-for', 'ProjectPicker', '-a', "$AppPid", '-p', 'IsEnabled', '--value', 'True', '--timeout', '15000')
    foreach ($page in $pages.GetEnumerator()) {
        try {
            Invoke-WinApp @('ui', 'invoke', $page.Key, '-a', "$AppPid")
            Invoke-WinApp @('ui', 'wait-for', $page.Value, '-a', "$AppPid", '-p', 'IsOffscreen', '--value', 'False', '--timeout', '10000')
            $png = Join-Path $capture ($page.Key + '.png')
            Invoke-WinApp @('ui', 'screenshot', '-a', "$AppPid", '-o', $png)
            $results.Add(@{name=$page.Key; status='PASS'; screenshot=$png})
        } catch {
            $results.Add(@{name=$page.Key; status='FAIL'; detail="$_"})
            throw
        }
    }
} finally {
    $results | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $capture 'navigation-results.json') -Encoding utf8
}
Write-Output 'Page readiness checks passed. Review each screenshot; navigation alone does not establish full acceptance.'
