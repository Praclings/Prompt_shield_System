# Smoke test for PromptShield PSTS.
# Usage: powershell -File tools/smoke.ps1 -Email dev1@promptshield.local -Password 'Dev#12345'
param(
    [string]$BaseUrl = "http://localhost:5180",
    [string]$Email = "admin@promptshield.local",
    [string]$Password = "Admin#12345",
    [string[]]$Paths = @(
        "/",
        "/Chatbots",
        "/Chatbots/Details/1",
        "/Documents",
        "/Attacks",
        "/TestRuns",
        "/TestRuns/Details/1",
        "/TestRuns/Details/3",
        "/TestRuns/Progress/1",
        "/Reports",
        "/Reports/Summary/1",
        "/Reports/Trend?chatbotId=1",
        "/Reports/ChartData/1",
        "/Findings",
        "/Trials?runId=1",
        "/Admin/Users",
        "/Admin/Settings",
        "/Account/Profile"
    )
)

$ErrorActionPreference = "Stop"
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

$login = Invoke-WebRequest -Uri "$BaseUrl/Account/Login" -WebSession $session -UseBasicParsing
$match = [regex]::Match($login.Content, 'name="__RequestVerificationToken"[^>]*value="([^"]+)"')
if (-not $match.Success) {
    throw "Anti-forgery token not found on the login page."
}

$body = @{
    Email = $Email
    Password = $Password
    RememberMe = "false"
    __RequestVerificationToken = $match.Groups[1].Value
}

$post = Invoke-WebRequest -Uri "$BaseUrl/Account/Login" -Method Post -Body $body -WebSession $session -UseBasicParsing
if ($post.BaseResponse.ResponseUri.AbsolutePath -like "/Account/Login*") {
    throw "Login failed for $Email"
}

Write-Host "Signed in as $Email"
$failures = 0
foreach ($path in $Paths) {
    try {
        $response = Invoke-WebRequest -Uri "$BaseUrl$path" -WebSession $session -UseBasicParsing
        $title = [regex]::Match($response.Content, '<title>([^<]*)</title>').Groups[1].Value
        Write-Host ("  {0,-3} {1,-34} {2}" -f $response.StatusCode, $path, $title)
    }
    catch {
        $failures++
        $status = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { "ERR" }
        Write-Host ("  {0,-3} {1,-34} {2}" -f $status, $path, $_.Exception.Message.Substring(0, [Math]::Min(80, $_.Exception.Message.Length)))
    }
}

if ($failures -gt 0) {
    Write-Host "$failures page(s) failed."
    exit 1
}

Write-Host "All pages returned 200."
