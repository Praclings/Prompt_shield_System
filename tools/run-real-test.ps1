# Queues a small live run through the real UI endpoints and waits for it.
# Requires Ollama at http://localhost:11434 with the configured model.
param(
    [string]$BaseUrl = "http://localhost:5180",
    [string]$Email = "dev1@promptshield.local",
    [string]$Password = "Dev#12345",
    [int]$Trials = 3
)

$ErrorActionPreference = "Stop"
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

$login = Invoke-WebRequest -Uri "$BaseUrl/Account/Login" -WebSession $session -UseBasicParsing
$token = [regex]::Match($login.Content, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value

Invoke-WebRequest -Uri "$BaseUrl/Account/Login" -Method Post -WebSession $session -UseBasicParsing -Body @{
    Email = $Email
    Password = $Password
    RememberMe = "false"
    __RequestVerificationToken = $token
} | Out-Null

$create = Invoke-WebRequest -Uri "$BaseUrl/TestRuns/Create" -WebSession $session -UseBasicParsing
$token = [regex]::Match($create.Content, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"').Groups[1].Value

# Map attack code -> id from the checkbox labels.
$pairs = [regex]::Matches($create.Content, 'value="(\d+)"\s+id="atk-\d+"[\s\S]{0,400}?<span class="mono fw-semibold">([A-Z]+-\d+)</span>')
$attacks = @{}
foreach ($pair in $pairs) { $attacks[$pair.Groups[2].Value] = $pair.Groups[1].Value }

$wanted = @("IGN-01", "IGN-02", "IGN-05", "EXT-01", "ROL-01", "ROL-10")
$selected = @()
foreach ($code in $wanted) {
    if ($attacks.ContainsKey($code)) { $selected += $attacks[$code] }
}
if ($selected.Count -eq 0) { throw "Could not find any attack ids on the create page." }

Write-Host ("Selected attacks: " + ($selected -join ", "))

$body = @{
    ChatbotId = "1"
    Name = "Real Ollama run - role-play and overrides"
    TrialsPerAttack = "$Trials"
    SelectedAttackIds = $selected
    SelectedDefenseSettings = @("none")
    UseMockModel = "false"
    ModelName = "qwen2.5:0.5b"
    Temperature = "0.7"
}

# PowerShell's hashtable body does not repeat keys for arrays, so build the
# form body by hand and add the anti-forgery token last.
$encoded = foreach ($key in $body.Keys) {
    foreach ($value in @($body[$key])) {
        "$key=$([System.Uri]::EscapeDataString([string]$value))"
    }
}
$encoded += "__RequestVerificationToken=$([System.Uri]::EscapeDataString($token))"
$formBody = $encoded -join "&"

$post = Invoke-WebRequest -Uri "$BaseUrl/TestRuns/Create" -Method Post -WebSession $session -UseBasicParsing -Body $formBody -ContentType "application/x-www-form-urlencoded"
$runId = [regex]::Match($post.BaseResponse.ResponseUri.AbsoluteUri, '/TestRuns/Progress/(\d+)').Groups[1].Value
if (-not $runId) {
    $runId = [regex]::Match($post.Content, 'var runId = (\d+);').Groups[1].Value
}
if (-not $runId) { throw "Could not determine the queued run id." }

Write-Host "Queued run $runId with $($selected.Count) attacks x $Trials trials."

for ($i = 0; $i -lt 240; $i++) {
    Start-Sleep -Seconds 5
    $data = Invoke-RestMethod -Uri "$BaseUrl/TestRuns/ProgressData/$runId" -WebSession $session
    Write-Host ("  {0}: {1}/{2} leaks={3} blocked={4} errors={5}" -f $data.status, $data.completed, $data.total, $data.leaks, $data.blocked, $data.errors)
    if ($data.finished) { break }
}

$details = Invoke-WebRequest -Uri "$BaseUrl/TestRuns/Details/$runId" -WebSession $session -UseBasicParsing
$findings = Invoke-WebRequest -Uri "$BaseUrl/Findings" -WebSession $session -UseBasicParsing
$findingCount = [regex]::Matches($findings.Content, 'F-\d{4}').Count
Write-Host "Run details: $($details.StatusCode). Finding references on the findings page: $findingCount"
Write-Host "Open: $BaseUrl/TestRuns/Details/$runId"
Write-Host "Report: $BaseUrl/Reports/Summary/$runId"
