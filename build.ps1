#Requires -Version 7.2
[CmdletBinding()]
param([ValidateSet('Debug', 'DebugAddins', 'Release')][string]$Configuration = 'Release', [string]$IdeVersion)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$output = Join-Path $PSScriptRoot 'output'
if ([IO.DirectoryInfo]::new($output).LinkTarget) { throw "Refusing to clean linked directory: $output" }
if (Test-Path -LiteralPath $output) {
  $directory = Get-Item -LiteralPath $output -Force
  if (!$directory.PSIsContainer -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
      (Get-ChildItem -LiteralPath $output -Force -Recurse -Attributes ReparsePoint | Select-Object -First 1)) {
    throw "Expected a regular output directory without links: $output"
  }
  Get-ChildItem -LiteralPath $output -Force | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName -Force -Recurse
  }
}
$arguments = @()

if ($IdeVersion) {
  $arguments += "-p:IdeVersion=$IdeVersion" }

# The solution builds Zero.Ide.Addin.Packager. publish.ps1 packs it as Zero.Ide.Addin.Sdk.
dotnet build (Join-Path $PSScriptRoot 'source/Zero.Ide.slnx') -c $Configuration --disable-build-servers --maxcpucount:1 @arguments
if ($LASTEXITCODE) { throw "IDE build failed ($LASTEXITCODE)." }
