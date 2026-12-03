<#
.SYNOPSIS
  Live demo: one instance of a microservice goes down, the other keeps answering, and ECS
  starts a replacement by itself.

.DESCRIPTION
  1. Sends a request every 2 seconds to the service's own address (load balancer, port 8001
     for Books or 8002 for Authors) and prints which instance answered (X-Instance-Id).
  2. After a few requests it stops one of the running containers (aws ecs stop-task),
     like a crash.
  3. The load balancer sends every request to the instance still alive.
  4. ECS sees that the service has fewer containers than wanted (DesiredCount) and starts a
     new one; once it passes the health check (/health) the load balancer uses it too.
  The script ends when a new instance id answers, or after -MaxMinutes.

  Needs the AWS CLI logged in (aws login) and the containers running
  (./infra/deploy.ps1 -DesiredCount 2).

.EXAMPLE
  ./infra/failover-demo.ps1                  # Books
  ./infra/failover-demo.ps1 -Service authors
#>
param(
    [ValidateSet("books", "authors")]
    [string]$Service = "books",
    [string]$Region = "eu-north-1",
    [string]$StackName = "lab4",
    [string]$Cluster = "lab4",
    [int]$RequestsBeforeStop = 6,
    [int]$MaxMinutes = 5
)

$ErrorActionPreference = "Continue"

function Invoke-Aws {
    # Windows PowerShell turns stderr lines of native commands into errors; judge by exit code.
    $output = & aws @args --region $Region 2>&1
    if ($LASTEXITCODE -ne 0) { throw "aws $($args -join ' ') failed:`n$($output | Out-String)" }
    $output | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] }
}

function Get-Instance([string]$url) {
    # Returns the id of the instance that answered, or the error.
    try {
        $response = Invoke-WebRequest "$url/instance" -UseBasicParsing -TimeoutSec 5
        return @{ Ok = $true; Id = $response.Headers["X-Instance-Id"]; Status = $response.StatusCode }
    }
    catch {
        $status = if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { "no answer" }
        return @{ Ok = $false; Id = "-"; Status = $status }
    }
}

$outputKey = if ($Service -eq "books") { "BooksUrl" } else { "AuthorsUrl" }
$url = Invoke-Aws cloudformation describe-stacks --stack-name $StackName `
    --query "Stacks[0].Outputs[?OutputKey=='$outputKey'].OutputValue" --output text
$tasks = @(Invoke-Aws ecs list-tasks --cluster $Cluster --service-name $Service --desired-status RUNNING `
    --query "taskArns[]" --output text) -split "\s+" | Where-Object { $_ }

Write-Host "Service '$Service' at $url"
Write-Host "Running containers: $($tasks.Count)"
if ($tasks.Count -lt 2) {
    Write-Host "Need at least 2 running containers. Start them with: ./infra/deploy.ps1 -DesiredCount 2" -ForegroundColor Yellow
    exit 1
}
Write-Host ""

$seen = @{}            # instance id -> first time seen
$stoppedAt = $null
$failed = 0
$start = Get-Date
$n = 0

while ((Get-Date) -lt $start.AddMinutes($MaxMinutes)) {
    $n++
    $r = Get-Instance $url
    $time = (Get-Date).ToString("HH:mm:ss")
    $note = ""
    if ($r.Ok -and -not $seen.ContainsKey($r.Id)) {
        $seen[$r.Id] = Get-Date
        $note = if ($stoppedAt) { "<- NEW instance, started by ECS" } else { "" }
    }
    if (-not $r.Ok) { $failed++ }
    $color = if (-not $r.Ok) { "Red" } elseif ($note) { "Green" } else { "Gray" }
    Write-Host ("{0}  #{1,-3} HTTP {2,-9} {3,-32} {4}" -f $time, $n, $r.Status, $r.Id, $note) -ForegroundColor $color

    # Stop only after both instances have answered, so the survivor is not mistaken for a new one.
    if (-not $stoppedAt -and $n -ge $RequestsBeforeStop -and $seen.Count -ge 2) {
        $victim = $tasks[0]
        Write-Host ""
        Write-Host "$time  Stopping one container (simulated crash): $($victim.Split('/')[-1])" -ForegroundColor Yellow
        Invoke-Aws ecs stop-task --cluster $Cluster --task $victim --reason "failover demo" | Out-Null
        $stoppedAt = Get-Date
        Write-Host ""
    }

    if ($stoppedAt -and $note) {
        $seconds = [int]((Get-Date) - $stoppedAt).TotalSeconds
        Write-Host ""
        Write-Host "A new instance answered $seconds s after the crash." -ForegroundColor Green
        break
    }
    Start-Sleep -Seconds 2
}

Write-Host ""
Write-Host "Requests: $n, failed: $failed. Instances seen: $($seen.Keys -join ', ')"
if (-not $stoppedAt -or $seen.Count -lt 3) {
    Write-Host "No new instance answered within $MaxMinutes minutes; check ECS -> cluster '$Cluster' -> service '$Service'." -ForegroundColor Yellow
}
