<#
.SYNOPSIS
    Builds and packages p5rpc.rpc for Reloaded-II and GameBanana 1-Click Install.
.DESCRIPTION
    Publishes a Release build and runs Reloaded.Publisher.exe to produce a GameBanana 1-click
    compatible package + p5rpc.rpc.ReleaseMetadata.json in Publish/ToUpload/GameBanana.
#>
[cmdletbinding()]
param (
    [string]$ProjectPath = "p5rpc.rpc/p5rpc.rpc.csproj",
    [string]$PackageName = "p5rpc.rpc",
    [string]$PublishOutputDir = "Publish/ToUpload",
    [string]$ChangelogPath = "",
    [switch]$BuildR2R
)

$ErrorActionPreference = "Stop"
Split-Path $MyInvocation.MyCommand.Path | Push-Location
try {
    [Environment]::CurrentDirectory = $PWD
    $publishBuildDir = "Publish/Builds/CurrentVersion"
    $gameBananaOutDir = "$PublishOutputDir/GameBanana"
    $reloadedToolsDir = "Publish/Tools/Reloaded-Tools"
    $reloadedPublisher = "$reloadedToolsDir/Reloaded.Publisher.exe"

    if (-not (Test-Path $reloadedPublisher)) {
        Write-Host "Downloading Reloaded-II Publisher Tools..."
        $tmpZip = Join-Path ([System.IO.Path]::GetTempPath()) "Reloaded-Tools.zip"
        Invoke-WebRequest -Uri "https://github.com/Reloaded-Project/Reloaded-II/releases/latest/download/Tools.zip" -OutFile $tmpZip
        New-Item -ItemType Directory -Force -Path $reloadedToolsDir | Out-Null
        Expand-Archive -LiteralPath $tmpZip -DestinationPath $reloadedToolsDir -Force
        Remove-Item $tmpZip -ErrorAction SilentlyContinue
    }

    Remove-Item $publishBuildDir -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item $gameBananaOutDir -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $publishBuildDir, $gameBananaOutDir | Out-Null

    dotnet restore $ProjectPath
    if ($BuildR2R) {
        dotnet publish $ProjectPath -c Release -r win-x64 --self-contained false -o "$publishBuildDir/x64" /p:PublishReadyToRun=true
        Move-Item "$publishBuildDir/x64/ModConfig.json" "$publishBuildDir/ModConfig.json" -Force
        if (Test-Path "$publishBuildDir/x64/Preview.png") {
            Move-Item "$publishBuildDir/x64/Preview.png" "$publishBuildDir/Preview.png" -Force
        }
    } else {
        dotnet publish $ProjectPath -c Release --self-contained false -o $publishBuildDir
    }

    Get-ChildItem $publishBuildDir -Include *.pdb, *.xml, *.exe -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue

    $pubArgs = @(
        "--modfolder", $publishBuildDir,
        "--packagename", $PackageName,
        "--outputfolder", $gameBananaOutDir,
        "--publishtarget", "GameBanana"
    )
    if ($ChangelogPath) {
        $pubArgs += @("--changelogpath", [System.IO.Path]::GetFullPath($ChangelogPath))
    }

    & $reloadedPublisher @pubArgs
    Write-Host "GameBanana 1-click package ready in: $gameBananaOutDir"
} finally {
    Pop-Location
}
