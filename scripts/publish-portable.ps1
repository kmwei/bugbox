param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$OutputRoot = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputRoot) {
    $OutputRoot = Join-Path $repoRoot 'artifacts\portable'
}

$stage = Join-Path $OutputRoot 'BugBox-win-x64'
$zipPath = Join-Path $OutputRoot 'BugBox-win-x64.zip'

if (Test-Path $stage) {
    Remove-Item $stage -Recurse -Force
}
New-Item -ItemType Directory -Path $stage | Out-Null

$publishArgs = @(
    '-c', $Configuration,
    '-r', $Runtime,
    '--self-contained', 'true',
    '-p:PublishSingleFile=false',
    '-o', $stage
)

dotnet publish (Join-Path $repoRoot 'src\BugBox.App\BugBox.App.csproj') @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'BugBox app publish failed.' }

dotnet publish (Join-Path $repoRoot 'src\BugBox.Mcp\BugBox.Mcp.csproj') @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'BugBox MCP publish failed.' }

# Windows treats BugBox.exe and bugbox.exe as the same file. Keep the CLI in its own folder
# so the desktop app is not overwritten.
$cliDir = Join-Path $stage 'cli'
dotnet publish (Join-Path $repoRoot 'src\BugBox.Cli\BugBox.Cli.csproj') -c $Configuration -r $Runtime --self-contained true -p:PublishSingleFile=false -o $cliDir
if ($LASTEXITCODE -ne 0) { throw 'BugBox CLI publish failed.' }

$required = @('BugBox.exe', 'bugbox-mcp.exe', 'bugbox-logo.png', 'cli\bugbox.exe')
foreach ($name in $required) {
    $path = Join-Path $stage $name
    if (-not (Test-Path $path)) {
        throw "Portable build is missing $name"
    }
}

if (Test-Path $zipPath) {
    Remove-Item $zipPath -Force
}
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zipPath -Force
Write-Output "PORTABLE_DIR=$stage"
Write-Output "PORTABLE_ZIP=$zipPath"
