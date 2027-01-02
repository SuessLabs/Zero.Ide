#Requires -Version 7.2
[CmdletBinding()]
param(
  [ValidateSet('win-x64', 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64')][string]$Runtime,
  [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
  [ValidatePattern('^\d+\.\d+\.\d+(\.\d+)?$')][string]$IdeVersion,
  [switch]$StageOnly,
  [switch]$NuGetOnly
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. (Join-Path $PSScriptRoot 'installer/dependencies.ps1')

if ($StageOnly -and $NuGetOnly) { throw 'Choose either -StageOnly or -NuGetOnly.' }
if (!$Runtime) { $Runtime = Get-ZeroHostRuntime }

$output = Join-Path $PSScriptRoot 'output'
$publish = Join-Path $PSScriptRoot 'publish'
$nuget = Join-Path $publish 'nuget'
$targets = @($output)
if (!$StageOnly) { $targets += $publish }

# Check every destination before clearing any of them. Never follow links.
foreach ($path in $targets) {
  if ([IO.DirectoryInfo]::new($path).LinkTarget) { throw "Refusing to clean linked directory: $path" }
  if (!(Test-Path -LiteralPath $path)) { continue }
  $directory = Get-Item -LiteralPath $path -Force
  if (!$directory.PSIsContainer -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
      (Get-ChildItem -LiteralPath $path -Force -Recurse -Attributes ReparsePoint | Select-Object -First 1)) {
    throw "Expected a regular artifact directory without links: $path"
  }
}
foreach ($path in $targets) {
  if (!(Test-Path -LiteralPath $path)) { continue }
  Get-ChildItem -LiteralPath $path -Force | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName -Force -Recurse
  }
}

# Keep partial packages out of publish until the SDK and templates have built.
$stage = [IO.Directory]::CreateDirectory((Join-Path $output "release-$([guid]::NewGuid())"))
if (!$NuGetOnly) {
  if (!$StageOnly) { & (Join-Path $PSScriptRoot 'ud.ps1') }
  $arguments = @{ Runtime = $Runtime; Configuration = $Configuration; StageOnly = $StageOnly; Destination = $stage.FullName }
  if ($IdeVersion) { $arguments.IdeVersion = $IdeVersion }
  & (Join-Path $PSScriptRoot 'installer/build-installers.ps1') @arguments
  if ($StageOnly) {
    $stage.Delete()
    return
  }
}

$packages = $stage.CreateSubdirectory('nuget')
$versionArgs = @()
if ($IdeVersion) { $versionArgs += "-p:IdeVersion=$IdeVersion" }
$packageProjects = [ordered]@{
  'Zero.Ide.Addin.Packager' = 'Zero.Ide.Addin.Sdk'
  'Zero.Ide.Addin.Templates' = 'Zero.Ide.Addin.Templates'
}
foreach ($project in $packageProjects.Keys) {
  $file = Join-Path $PSScriptRoot "source/$project/$project.csproj"
  dotnet pack $file -c $Configuration -o $packages.FullName --disable-build-servers @versionArgs
  if ($LASTEXITCODE) { throw "Failed to pack $project." }
  $packageId = $packageProjects[$project]
  if ($packages.GetFiles("$packageId.*.nupkg").Count -ne 1) {
    throw "Expected $project to produce a single $packageId package."
  }
}

$artifacts = $packages.GetFiles('*.nupkg')
if ($artifacts.Count -ne $packageProjects.Count) { throw "Expected SDK and template packages in $packages." }
[IO.Directory]::CreateDirectory($nuget) | Out-Null
foreach ($file in $artifacts) {
  [IO.File]::Move($file.FullName, (Join-Path $nuget $file.Name), $true)
}
foreach ($file in $stage.GetFiles()) {
  [IO.File]::Move($file.FullName, (Join-Path $publish $file.Name), $true)
}
$packages.Delete()
$stage.Delete()
Write-Host "NuGet packages ready for manual upload in $nuget"
if (!$NuGetOnly) { Write-Host "Installers published in $publish" }
