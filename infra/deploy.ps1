<#
.SYNOPSIS
  Creates or updates the whole AWS infrastructure (stack "lab4") from infra/lab4.yml.

.EXAMPLE
  ./infra/deploy.ps1                    # infrastructure only, 0 running containers
  ./infra/deploy.ps1 -PushImages        # also builds the Docker images locally and pushes them to ECR
  ./infra/deploy.ps1 -DesiredCount 2    # 2 instances of each microservice (round-robin)
  ./infra/deploy.ps1 -DesiredCount 0    # stop all containers to save credits (data stays)
#>
param(
    [int]$DesiredCount = 0,
    [switch]$PushImages,
    [string]$Region = "eu-north-1",
    [string]$StackName = "lab4"
)

# "Continue": Windows PowerShell treats any stderr line of docker/aws (even a warning) as an
# error under "Stop". Every native command below is checked through $LASTEXITCODE instead.
$ErrorActionPreference = "Continue"
$root = Split-Path $PSScriptRoot -Parent
$env:AWS_REGION = $Region

function Invoke-Aws {
    # Windows PowerShell turns any stderr line of a native command into an error under "Stop",
    # so judge success by the exit code instead.
    $ErrorActionPreference = "Continue"
    $output = & aws @args 2>&1
    if ($LASTEXITCODE -ne 0) { throw "aws $($args -join ' ') failed:`n$($output | Out-String)" }
    $output | Where-Object { $_ -isnot [System.Management.Automation.ErrorRecord] }
}

Write-Host "Looking up the default VPC and its subnets in $Region..."
$vpcId = Invoke-Aws ec2 describe-vpcs --filters "Name=is-default,Values=true" --query "Vpcs[0].VpcId" --output text
$subnets = (Invoke-Aws ec2 describe-subnets --filters "Name=vpc-id,Values=$vpcId" "Name=default-for-az,Values=true" `
    --query "Subnets[].SubnetId" --output text) -split "\s+" | Where-Object { $_ }
Write-Host "VPC $vpcId, subnets $($subnets -join ', ')"

if ($PushImages) {
    # The repositories must exist before pushing: deploy the stack first with 0 containers.
    Write-Host "Deploying stack '$StackName' (0 containers) so the ECR repositories exist..."
    Invoke-Aws cloudformation deploy --template-file "$root/infra/lab4.yml" --stack-name $StackName `
        --capabilities CAPABILITY_NAMED_IAM --no-fail-on-empty-changeset `
        --parameter-overrides "VpcId=$vpcId" "SubnetIds=$($subnets -join ',')" "DesiredCount=0" | Out-Host

    $account = Invoke-Aws sts get-caller-identity --query Account --output text
    $registry = "$account.dkr.ecr.$Region.amazonaws.com"
    # The ECR token is too long for Windows Credential Manager ("The stub received bad data"),
    # so use a throw-away Docker config without a credential store, deleted afterwards.
    $dockerConfig = Join-Path $env:TEMP "lab4-docker-config"
    New-Item -ItemType Directory -Force $dockerConfig | Out-Null
    # A non-empty "auths" stops Docker from auto-selecting wincred, so it stores in this file.
    Set-Content -Path "$dockerConfig/config.json" -Value '{"auths":{"placeholder.invalid":{}}}' -Encoding ascii
    $env:DOCKER_CONFIG = $dockerConfig
    try {
        # Pipe through cmd: Windows PowerShell re-encodes text piped into native commands.
        cmd /c "aws ecr get-login-password --region $Region | docker login --username AWS --password-stdin $registry"
        if ($LASTEXITCODE -ne 0) { throw "docker login failed" }

        foreach ($service in "books", "authors") {
            $project = if ($service -eq "books") { "Books.Api" } else { "Authors.Api" }
            $image = "$registry/lab4/$service-api:latest"
            Write-Host "Building and pushing $image..."
            docker build -f "$root/src/$project/Dockerfile" -t $image $root
            if ($LASTEXITCODE -ne 0) { throw "docker build failed" }
            docker push $image
            if ($LASTEXITCODE -ne 0) { throw "docker push failed" }
        }
    }
    finally {
        Remove-Item Env:DOCKER_CONFIG
        Remove-Item -Recurse -Force $dockerConfig
    }
}

Write-Host "Deploying stack '$StackName' with $DesiredCount container(s) per microservice..."
Invoke-Aws cloudformation deploy --template-file "$root/infra/lab4.yml" --stack-name $StackName `
    --capabilities CAPABILITY_NAMED_IAM --no-fail-on-empty-changeset `
    --parameter-overrides "VpcId=$vpcId" "SubnetIds=$($subnets -join ',')" "DesiredCount=$DesiredCount" | Out-Host

Invoke-Aws cloudformation describe-stacks --stack-name $StackName `
    --query "Stacks[0].Outputs[].[OutputKey,OutputValue]" --output table
