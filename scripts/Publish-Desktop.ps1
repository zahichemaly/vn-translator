[CmdletBinding()]
param([switch]$TestingApproved)
$ErrorActionPreference = 'Stop'
if (-not $TestingApproved) { throw 'Step 5 requires JAK approval. Pass -TestingApproved only after approval.' }
$repo = Split-Path $PSScriptRoot -Parent
$output = Join-Path $repo 'artifacts/desktop/win-x64'
New-Item -ItemType Directory -Path $output -Force | Out-Null
dotnet publish (Join-Path $repo 'src/Vnt.Application/Vnt.Application.csproj') -c Release -r win-x64 -p:Platform=x64 -o $output
if ($LASTEXITCODE -ne 0) { throw 'Desktop publication failed.' }
$cliOutput = Join-Path $repo 'artifacts/desktop-cli/win-x64'
dotnet publish (Join-Path $repo 'src/Vnt.Cli/Vnt.Cli.csproj') -c Release -r win-x64 -o $cliOutput
if ($LASTEXITCODE -ne 0) { throw 'CLI publication failed.' }
Copy-Item -LiteralPath (Join-Path $cliOutput 'vnt.exe') -Destination (Join-Path $output 'vnt.exe')
Write-Output "Desktop bundle: $output"
