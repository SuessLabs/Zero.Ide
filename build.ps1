#Requires -Version 7.2
[CmdletBinding()]
param([ValidateSet('Debug', 'DebugAddins', 'Release')][string]$Configuration = 'Release', [string]$IdeVersion)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$arguments = @()
if ($IdeVersion) { $arguments += "-p:IdeVersion=$IdeVersion" }
dotnet build (Join-Path $PSScriptRoot 'source/Zero.Ide.slnx') -c $Configuration --disable-build-servers --maxcpucount:1 @arguments
