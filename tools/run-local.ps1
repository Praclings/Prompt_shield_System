# One-command local startup: make sure SQL Server LocalDB is running, then start the web app.
param(
    [string]$Url = 'http://localhost:5180'
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $projectRoot 'src\PromptShield.Web'

& (Join-Path $PSScriptRoot 'start-localdb.ps1')

Write-Host ""
Write-Host "Starting PromptShield at $Url" -ForegroundColor Cyan
Write-Host "Keep this window open while using the site. Press Ctrl+C to stop."
Write-Host "Mock runs work without Ollama. For live runs, start 'ollama serve' and pull qwen2.5:0.5b."
Write-Host ""

dotnet run --project $project --urls $Url
