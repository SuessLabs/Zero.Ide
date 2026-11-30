#Requires -Version 7.2
[CmdletBinding()]
param(
  [ValidateSet('win-x64', 'linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64')][string]$Runtime,
  [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
  [string]$IdeVersion,
  [switch]$StageOnly
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. (Join-Path $PSScriptRoot 'installer/dependencies.ps1')
if (!$Runtime) { $Runtime = Get-ZeroHostRuntime }
if (!$StageOnly) {
  & (Join-Path $PSScriptRoot 'ud.ps1')
}
$arguments = @{ Runtime = $Runtime; Configuration = $Configuration; StageOnly = $StageOnly }
if ($IdeVersion) { $arguments.IdeVersion = $IdeVersion }
& (Join-Path $PSScriptRoot 'installer/build-installers.ps1') @arguments
