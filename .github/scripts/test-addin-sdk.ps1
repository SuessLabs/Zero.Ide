#Requires -Version 7.2
param([string]$OfflineSource, [switch]$UsePublishedPackages)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Resolve-Path "$PSScriptRoot/../.."
$feed = Join-Path $root 'publish/nuget'
$work = [IO.Directory]::CreateTempSubdirectory('Zero SDK ').FullName

function Invoke-DotnetChecked {
  & dotnet @args
  if ($LASTEXITCODE) { throw "dotnet $args failed." }
}

Push-Location $work
try {
  $sources = @()
  if ($OfflineSource) { $sources = @('--source', $OfflineSource) }
  if (!$UsePublishedPackages) {
    & "$root/publish.ps1" -NuGetOnly
  }

  $templates = Get-ChildItem "$feed/Zero.Ide.Addin.Templates.*.nupkg" |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
  $hive = @('--debug:custom-hive', "$work/hive")
  Invoke-DotnetChecked new install $templates.FullName @hive
  $projects = @()
  foreach ($kind in 'addin', 'formatter', 'language', 'options', 'project', 'statusbar', 'toolchain') {
    $name = "Example.Plugin$kind"
    Invoke-DotnetChecked new "zero-$kind" -n $name --no-update-check @hive
    $projects += "$name/$name.csproj"
  }

  # Exercise both private project references and nested content.
  Invoke-DotnetChecked new classlib -n Helper -f net10.0 --no-restore @hive
  New-Item -ItemType Directory Example.Pluginaddin/Data | Out-Null
  'sample' | Set-Content Example.Pluginaddin/Data/example.txt
  @'
<Project>
  <ItemGroup>
    <ProjectReference Include="../Helper/Helper.csproj" />
    <None Update="Data/example.txt" CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
'@ | Set-Content Example.Pluginaddin/Directory.Build.targets
  $entries = $projects | ForEach-Object { "<Project Path=""$_"" />" }
  "<Solution>$entries</Solution>" | Set-Content Examples.slnx
  # A fresh cache prevents accidentally testing an older SDK of the same version.
  if (!$OfflineSource) { $sources = @('--source', 'https://api.nuget.org/v3/index.json') }
  Invoke-DotnetChecked restore Examples.slnx --packages "$work/cache" --source $feed @sources --disable-build-servers '-m:1'
  Invoke-DotnetChecked pack Examples.slnx --no-restore -c Release --disable-build-servers '-m:1'
  foreach ($project in $projects) {
    $name = Split-Path $project -Parent
    $package = "$name/bin/Release/$name.1.0.0.mpack"
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $package).Path)
    try {
      $expected = @('addin.info', "$name.dll", "$name.addin.xml")
      if ($name -eq 'Example.Pluginaddin') { $expected += 'Helper.dll', 'Data/example.txt' }
      if (Compare-Object $expected $zip.Entries.FullName) { throw "Unexpected payload in $package ... $($zip.Entries.FullName)" }
      $reader = [IO.StreamReader]::new($zip.GetEntry('addin.info').Open())
      try { $header = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
      if ($header.Addin.Dependencies.Addin.id -ne 'Zero.Ide') { throw "Missing host dependency in $package" }
    } finally { $zip.Dispose() }
  }

  $manifest = 'Example.Pluginaddin/Example.Pluginaddin.addin.xml'
  (Get-Content $manifest -Raw).Replace('/Zero/Ide/Commands', '/Zero/Ide/Invalid') | Set-Content $manifest
  $log = dotnet pack Example.Pluginaddin --no-build -c Release --disable-build-servers 2>&1 | Out-String
  if (!$LASTEXITCODE -or $log -notmatch 'Unknown extension node') { throw "Expected a manifest error. $log" }
  Write-Host 'External add-in package tests passed.'
} finally {
  Pop-Location
  try { [IO.Directory]::Delete($work, $true) }
  catch { Write-Warning "Could not remove temporary test directory $work. $_" }
}

