#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$BaseUrl = 'http://localhost:5024'
)

$ErrorActionPreference = 'Stop'
$api = $BaseUrl.TrimEnd('/') + '/api/v1'
$password = $env:Demo__Password
if (-not $password) {
    $password = Read-Host 'Enter the seeded organizer password' -MaskInput
}

$csrf = Invoke-RestMethod "$api/auth/csrf" -SessionVariable session
$login = @{
    email = 'organizer@example.test'
    password = $password
} | ConvertTo-Json
Invoke-RestMethod "$api/auth/login" -WebSession $session -Method Post -ContentType 'application/json' `
    -Headers @{ 'X-CSRF-TOKEN' = $csrf.data.requestToken } -Body $login | Out-Null
$csrf = Invoke-RestMethod "$api/auth/csrf" -WebSession $session
$headers = @{ 'X-CSRF-TOKEN' = $csrf.data.requestToken }

$cases = @(
    @{ EventId = 1; Action = 'draft'; Name = 'API workshop draft' }
    @{ EventId = 2; Action = 'draft'; Name = 'Robotics lab draft' }
    @{ EventId = 1; Action = 'revise'; Name = 'Two-person workshop team'; Instruction = 'Make this checklist suitable for a two-person team.' }
    @{ EventId = 1; Action = 'revise'; Name = 'Workshop accessibility'; Instruction = 'Add a practical accessibility check.' }
    @{ EventId = 2; Action = 'revise'; Name = 'Robotics equipment'; Instruction = 'Include a battery and equipment check.' }
    @{ EventId = 2; Action = 'revise'; Name = 'Prioritized robotics checklist'; Instruction = 'Put equipment checks before room setup.' }
)

$results = foreach ($case in $cases) {
    $request = @{
        Uri = "$api/events/$($case.EventId)/checklist/$($case.Action)"
        WebSession = $session
        Headers = $headers
        Method = 'Post'
        SkipHttpErrorCheck = $true
    }
    if ($case.Action -eq 'revise') {
        $request.ContentType = 'application/json'
        $request.Body = @{
            items = @(@{ text = 'Confirm the venue reservation'; dueAtUtc = $null })
            instruction = $case.Instruction
        } | ConvertTo-Json -Depth 4
    }

    $elapsed = [Diagnostics.Stopwatch]::StartNew()
    $response = Invoke-WebRequest @request
    $elapsed.Stop()
    $body = $response.Content | ConvertFrom-Json
    if ($response.StatusCode -ne 200 -and $body.error.code -ne 'AI_UNAVAILABLE') {
        throw "Case '$($case.Name)' returned HTTP $($response.StatusCode) with code '$($body.error.code)'."
    }
    [pscustomobject]@{
        Case = $case.Name
        Action = $case.Action
        Valid = ($response.StatusCode -eq 200 -and $body.data.items.Count -ge 1 -and $body.data.items.Count -le 15)
        LatencyMs = $elapsed.ElapsedMilliseconds
        Items = $body.data.items
        ErrorCode = $body.error.code
    }
}

$valid = @($results | Where-Object Valid)
$sortedLatency = @($valid.LatencyMs | Sort-Object)
$medianLatency = $null
if ($sortedLatency.Count -gt 0) {
    $middle = [int][Math]::Floor($sortedLatency.Count / 2)
    if ($sortedLatency.Count % 2 -eq 0) {
        $medianLatency = ($sortedLatency[$middle - 1] + $sortedLatency[$middle]) / 2
    } else {
        $medianLatency = $sortedLatency[$middle]
    }
}

[pscustomobject]@{
    Cases = $results.Count
    ValidResults = $valid.Count
    ValidOutputPercent = [Math]::Round(100.0 * $valid.Count / $results.Count, 1)
    MedianSuccessfulLatencyMs = $medianLatency
    Results = $results
} | ConvertTo-Json -Depth 6

if ($valid.Count -eq 0) {
    exit 1
}
