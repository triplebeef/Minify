[CmdletBinding()]
param(
    [switch]$SkipTests,
    [switch]$SkipInstaller
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$projectRoot = $PSScriptRoot
$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue

if ($null -eq $dotnetCommand)
{
    throw ".NET 10 SDK was not found. Install it from https://dotnet.microsoft.com/download/dotnet/10.0"
}

$dotnet = $dotnetCommand.Source
$nugetConfig = Join-Path $projectRoot "NuGet.Config"
$testProject = Join-Path $projectRoot "tests\Minify.SmokeTests.csproj"
$appProject = Join-Path $projectRoot "Minify.csproj"
$publishDirectory = Join-Path $projectRoot "publish"
$installerScript = Join-Path $projectRoot "installer\Minify.iss"
$installerOutput = Join-Path $projectRoot "installer\output\Minify-Setup-1.0.3.exe"

function Invoke-DotNet
{
    param(
        [Parameter(Mandatory = $true)]
        [string]$Step,

        [Parameter(Mandatory = $true)]
        [string[]]$Arguments
    )

    Write-Host "`n$Step"
    & $dotnet @Arguments

    if ($LASTEXITCODE -ne 0)
    {
        throw "$Step failed with exit code $LASTEXITCODE."
    }
}

Push-Location $projectRoot

try
{
    Invoke-DotNet "Restoring dependencies..." @(
        "restore",
        $testProject,
        "--configfile",
        $nugetConfig
    )

    if (-not $SkipTests)
    {
        Invoke-DotNet "Running smoke tests..." @(
            "run",
            "--project",
            $testProject,
            "-c",
            "Release",
            "--no-restore"
        )
    }

    Invoke-DotNet "Publishing Minify..." @(
        "publish",
        $appProject,
        "-c",
        "Release",
        "-o",
        $publishDirectory,
        "--no-restore"
    )

    if (-not $SkipInstaller)
    {
        $innoCandidates = [System.Collections.Generic.List[string]]::new()

        if ($env:LOCALAPPDATA)
        {
            $innoCandidates.Add((Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"))
        }

        if (${env:ProgramFiles(x86)})
        {
            $innoCandidates.Add((Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"))
        }

        if ($env:ProgramFiles)
        {
            $innoCandidates.Add((Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe"))
        }

        $iscc = $innoCandidates |
            Where-Object { Test-Path -LiteralPath $_ } |
            Select-Object -First 1

        if (-not $iscc)
        {
            throw "Inno Setup 6 was not found. Install it from https://jrsoftware.org/isdl.php or rerun with -SkipInstaller."
        }

        Write-Host "`nCompiling installer..."
        & $iscc $installerScript

        if ($LASTEXITCODE -ne 0)
        {
            throw "Installer compilation failed with exit code $LASTEXITCODE."
        }
    }

    Write-Host "`nBuild completed successfully."
    Write-Host "Application: $(Join-Path $publishDirectory 'Minify.exe')"

    if (-not $SkipInstaller)
    {
        Write-Host "Installer:   $installerOutput"
    }
}
finally
{
    Pop-Location
}
