#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path "$PSScriptRoot/../.."
$fixture = [IO.Directory]::CreateTempSubdirectory('zero-clean-')
$root = $fixture.FullName

# Exercise the real scripts with fake build tools in a disposable repository.
function dotnet {
  if ($args[0] -eq 'pack') {
    $project = [IO.Path]::GetFileNameWithoutExtension($args[1])
    $destination = $args[[array]::IndexOf($args, '-o') + 1]
    $packageId = if ($project -eq 'Zero.Ide.Addin.Packager') { 'Zero.Ide.Addin.Sdk' } else { $project }
    Set-Content -LiteralPath (Join-Path $destination "$packageId.1.0.0.nupkg") -Value 'package'
  }
  $global:LASTEXITCODE = 0
}

try {
  Copy-Item "$repo/build.ps1", "$repo/publish.ps1" -Destination $root
  New-Item -ItemType Directory "$root/installer", "$root/outside" | Out-Null
  Copy-Item "$repo/installer/dependencies.ps1" "$root/installer"
  Set-Content "$root/ud.ps1" '# No downloads in cleanup tests.'
  Set-Content "$root/installer/build-installers.ps1" 'param($Runtime, $Configuration, $StageOnly, $Destination)'
  Set-Content "$root/outside/keep.txt" 'keep'

  foreach ($mode in 'Build', 'StageOnly', 'NuGetOnly', 'Full') {
    foreach ($name in 'output', 'publish') {
      New-Item -ItemType Directory "$root/$name/nested" -Force | Out-Null
      Set-Content -LiteralPath "$root/$name/nested/[stale].txt" -Value 'old'
      Set-Content "$root/$name/.hidden" 'old'
    }
    switch ($mode) {
      'Build'     { & "$root/build.ps1" }
      'StageOnly' { & "$root/publish.ps1" -StageOnly }
      'NuGetOnly' { & "$root/publish.ps1" -NuGetOnly }
      'Full'      { & "$root/publish.ps1" }
    }
    foreach ($entry in 'nested', '.hidden') {
      if (Test-Path -LiteralPath "$root/output/$entry") { throw "$mode left stale output." }
      if ((Test-Path -LiteralPath "$root/publish/$entry") -ne ($mode -in 'Build', 'StageOnly')) {
        throw "$mode cleaned the wrong publish files."
      }
    }
  }

  $linkType = if ($IsWindows) { 'Junction' } else { 'SymbolicLink' }
  New-Item -ItemType $linkType -Path "$root/publish/link" -Target "$root/outside" | Out-Null
  Set-Content "$root/output/keep.txt" 'keep'
  try {
    & "$root/publish.ps1" -NuGetOnly
    throw 'Expected rejection of a nested link.'
  } catch {
    if ($_ -notmatch 'without links') { throw }
  }
  if (!(Test-Path "$root/output/keep.txt") -or !(Test-Path "$root/outside/keep.txt")) {
    throw 'Cleanup changed files before checking all destinations.'
  }
  Write-Host 'Artifact cleanup tests passed.'
} finally {
  if ([IO.DirectoryInfo]::new("$root/publish/link").LinkTarget) {
    [IO.Directory]::Delete("$root/publish/link")
  }
  $fixture.Delete($true)
}
