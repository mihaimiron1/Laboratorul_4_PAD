<#
.SYNOPSIS
  Registers this MCP server ("library") in Claude Desktop on the current computer.

.DESCRIPTION
  Claude Desktop starts local MCP servers itself, from the "mcpServers" list in its
  claude_desktop_config.json. That entry needs absolute paths, which differ from one
  computer to another, so this script writes them for the computer it runs on:
    - the full path of uv (Claude Desktop may not see the same PATH as your terminal),
    - the folder of this repository's mcp/ directory.
  It keeps every other setting in the file and saves a .bak copy first.

.EXAMPLE
  ./mcp/register-claude.ps1
  ./mcp/register-claude.ps1 -ApiUrl http://localhost:8090      # use docker compose instead of AWS
  ./mcp/register-claude.ps1 -ConfigPath C:\temp\test.json      # write somewhere else (test)
#>
param(
    [string]$ApiUrl,
    [string]$ConfigPath
)

$ErrorActionPreference = "Stop"
$mcpDir = $PSScriptRoot

# 1. uv: runs server.py with the right Python and packages (installs them on first use).
$uvCommand = Get-Command uv -ErrorAction SilentlyContinue
if (-not $uvCommand) {
    Write-Host "uv is not installed. Install it, open a new terminal and run this script again:" -ForegroundColor Yellow
    Write-Host "  winget install astral-sh.uv"
    exit 1
}
$uv = $uvCommand.Source

# 2. Download Python and the packages now, so Claude Desktop's first start is fast.
Write-Host "Preparing the Python environment in $mcpDir ..."
& $uv sync --directory $mcpDir --quiet
if ($LASTEXITCODE -ne 0) { throw "uv sync failed" }

# 3. Where Claude Desktop keeps its config. It depends on the version and the installer:
#    - recent versions:          %LOCALAPPDATA%\Claude-Data\claude_<id>\
#    - Microsoft Store (MSIX):   %LOCALAPPDATA%\Packages\Claude_<id>\LocalCache\Roaming\Claude\
#    - classic installer:        %APPDATA%\Claude\
#    The first folder that exists wins. If in doubt, Settings -> Developer -> Edit Config in
#    Claude Desktop opens the right file; pass its path with -ConfigPath.
if (-not $ConfigPath) {
    $candidates = @(
        (Get-ChildItem "$env:LOCALAPPDATA\Claude-Data" -Directory -Filter "claude_*" -ErrorAction SilentlyContinue |
            Select-Object -First 1 -ExpandProperty FullName),
        (Get-ChildItem "$env:LOCALAPPDATA\Packages" -Directory -Filter "Claude_*" -ErrorAction SilentlyContinue |
            Select-Object -First 1 | ForEach-Object { Join-Path $_.FullName "LocalCache\Roaming\Claude" }),
        (Join-Path $env:APPDATA "Claude")
    ) | Where-Object { $_ }
    $configDir = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $configDir) { $configDir = Join-Path $env:APPDATA "Claude" }
    New-Item -ItemType Directory -Force $configDir | Out-Null
    $ConfigPath = Join-Path $configDir "claude_desktop_config.json"
}

# 4. Add or replace the "library" entry, keeping everything else.
if (Test-Path $ConfigPath) {
    Copy-Item $ConfigPath "$ConfigPath.bak" -Force
    # Read as UTF-8: Windows PowerShell 5.1 would otherwise read it as ANSI and corrupt
    # non-Latin text (e.g. Cyrillic folder names) when the file is written back.
    $raw = [System.IO.File]::ReadAllText($ConfigPath, [System.Text.Encoding]::UTF8)
    $config = if ($raw.Trim()) { $raw | ConvertFrom-Json } else { [pscustomobject]@{} }
}
else {
    $config = [pscustomobject]@{}
}
if (-not $config.PSObject.Properties["mcpServers"]) {
    $config | Add-Member -NotePropertyName mcpServers -NotePropertyValue ([pscustomobject]@{})
}

$server = [ordered]@{
    command = $uv
    args    = @("--directory", $mcpDir, "run", "server.py")
}
if ($ApiUrl) { $server.env = @{ LIBRARY_API_URL = $ApiUrl } }
$config.mcpServers | Add-Member -NotePropertyName library -NotePropertyValue ([pscustomobject]$server) -Force

# UTF-8 without BOM: Windows PowerShell's "-Encoding utf8" adds a BOM that JSON readers may reject.
$json = $config | ConvertTo-Json -Depth 20
[System.IO.File]::WriteAllText($ConfigPath, $json, (New-Object System.Text.UTF8Encoding($false)))

Write-Host ""
Write-Host "Registered MCP server 'library' in $ConfigPath" -ForegroundColor Green
Write-Host ($config.mcpServers.library | ConvertTo-Json -Depth 5)
Write-Host ""
Write-Host "Now quit Claude Desktop completely (also from the tray icon) and open it again."
