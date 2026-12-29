#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Import-Module (Join-Path $PSScriptRoot 'Versioning.psm1') -Force

function Assert-Equal($Actual, $Expected) {
  if ($Actual -cne $Expected) { throw "Expected '$Expected', got '$Actual'." }
}

Assert-Equal (Get-NextVersion -Current '0.2.2.6' -Branch develop) '0.2.2.7'
Assert-Equal (Get-NextVersion -Current '0.2.2.6' -Branch master) '0.2.3.7'
Assert-Equal (Get-NextVersion -Current '0.2.2.1' -Branch develop -Baselines @('0.2.2.9')) '0.2.2.10'

# Revision and Build can have different high-water marks after a historical reset.
Assert-Equal (Get-NextVersion -Current '0.3.4.0' -Branch develop -Baselines @('0.3.3.24')) '0.3.4.25'
Assert-Equal (Get-NextVersion -Current '0.3.3.24' -Branch master -Baselines @('0.3.4.0')) '0.3.5.25'
Assert-Equal (Get-NextVersion -Current '0.4.0.0' -Branch develop -Baselines @('0.3.4.26')) '0.4.0.27'

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('zero-ide-version-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixture | Out-Null
try {
  $remote = Join-Path $fixture 'remote.git'
  $checkout = Join-Path $fixture 'checkout'
  git init --bare --initial-branch=master $remote
  git clone $remote $checkout
  git -C $checkout config user.name 'Version Test'
  git -C $checkout config user.email 'version@example.invalid'
  git -C $checkout config commit.gpgsign false
  git -C $checkout config tag.gpgsign false
  git -C $checkout config core.hooksPath (Join-Path $fixture 'no-hooks')
  New-Item -ItemType Directory -Path (Join-Path $checkout 'source') | Out-Null
  $props = Join-Path $checkout 'source/Version.props'
  '<Project><PropertyGroup><IdeVersion>0.2.2.6</IdeVersion></PropertyGroup></Project>' | Set-Content $props
  git -C $checkout add .
  git -C $checkout commit -m Fixture
  git -C $checkout push origin master
  git -C $checkout switch -c develop
  git -C $checkout push origin develop

  $development = Update-ZeroVersion -Branch develop -PullRequest 1 -Directory $checkout
  Assert-Equal $development.version '0.2.2.7'
  Assert-Equal ((Invoke-VersionGit $checkout @('rev-parse', 'v0.2.2.7^{commit}')).Output) $development.commit
  Assert-Equal ((Invoke-VersionGit $remote @('rev-parse', 'v0.2.2.7^{commit}')).Output) $development.commit
  $repeated = Update-ZeroVersion -Branch develop -PullRequest 1 -Directory $checkout
  Assert-Equal $repeated.commit $development.commit
  Assert-Equal $repeated.reused $true
  git -C $checkout push origin --delete 'v0.2.2.7'
  git -C $checkout tag -d 'v0.2.2.7'
  $legacy = Update-ZeroVersion -Branch develop -PullRequest 1 -Directory $checkout
  Assert-Equal $legacy.commit $development.commit
  Assert-Equal ((Invoke-VersionGit $remote @('rev-parse', 'v0.2.2.7^{commit}')).Output) $development.commit
  $release = Update-ZeroVersion -Branch master -PullRequest 2 -Directory $checkout
  Assert-Equal $release.version '0.2.3.8'
  Assert-Equal ((Invoke-VersionGit $checkout @('rev-parse', 'v0.2.3.8^{commit}')).Output) $release.commit
  $repeated = Update-ZeroVersion -Branch master -PullRequest 2 -Directory $checkout
  Assert-Equal $repeated.commit $release.commit
  $development = Update-ZeroVersion -Branch develop -PullRequest 3 -Directory $checkout
  Assert-Equal $development.version '0.2.3.9'
  Write-Host 'IDE version tests passed, including local remote pushes, tags, retries, and release baselines.'
}
finally {
  $resolved = [IO.Path]::GetFullPath($fixture)
  $temporary = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
  if (!$resolved.StartsWith($temporary, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected fixture path.' }
  Remove-Item -LiteralPath $resolved -Recurse -Force
}
