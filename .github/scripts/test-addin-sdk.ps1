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
  if (!$UsePublishedPackages) {
    & "$root/publish.ps1" -NuGetOnly
  }

  $artifacts = @(Get-ChildItem -LiteralPath $feed -File -Filter '*.nupkg')
  $sdk = $artifacts | Where-Object Name -Like 'Zero.Ide.Addin.Sdk.*.nupkg'
  $templates = $artifacts | Where-Object Name -Like 'Zero.Ide.Addin.Templates.*.nupkg'
  if ($artifacts.Count -ne 2 -or !$sdk -or !$templates) {
    throw "Expected only the SDK and templates packages in $feed."
  }

  # Verify the public reference assembly, IntelliSense docs and private tool layout.
  $archive = [IO.Compression.ZipFile]::OpenRead($sdk.FullName)
  try {
    foreach ($entry in 'lib/net10.0/Zero.Ide.Extensibility.dll', 'lib/net10.0/Zero.Ide.Extensibility.xml',
                       'tools/net10.0/Zero.Ide.Addin.Packager.dll', 'build/Zero.Ide.Addin.Sdk.targets') {
      if (!$archive.GetEntry($entry).Length) { throw "SDK missing $entry" }
    }
    $reader = [IO.StreamReader]::new($archive.GetEntry('Zero.Ide.Addin.Sdk.nuspec').Open())
    try { $spec = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
    if ($spec.package.metadata.id -cne 'Zero.Ide.Addin.Sdk') {
      throw 'The packager must publish under the public Zero.Ide.Addin.Sdk package ID.'
    }
    $dependencies = @($spec.package.metadata.dependencies.group.dependency.id)
    if ($dependencies -contains 'Zero.Ide.Extensibility' -or $dependencies -notcontains 'Avalonia') {
      throw "Unexpected SDK dependencies: $dependencies"
    }
  } finally { $archive.Dispose() }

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
  # Keep Helper in the same configuration when packing the solution and the project.
  "<Solution><Project Path=""Helper/Helper.csproj"" />$entries</Solution>" | Set-Content Examples.slnx

  # The .NET 10 CLI on Windows can normalize a URL passed via --source as a local path.
  # An isolated NuGet config keeps the URL intact and excludes machine-specific feeds.
  $source = if ($OfflineSource) { $OfflineSource } else { 'https://api.nuget.org/v3/index.json' }
  @"
<configuration>
  <packageSources>
    <clear />
    <add key="ZeroIDE" value="$([Security.SecurityElement]::Escape($work))/sdk-only" />
    <add key="Dependencies" value="$([Security.SecurityElement]::Escape($source))" />
  </packageSources>
</configuration>
"@ | Set-Content NuGet.Config

  # A fresh cache prevents accidentally testing an older SDK of the same version.
  New-Item -ItemType Directory sdk-only | Out-Null
  Copy-Item -LiteralPath $sdk.FullName -Destination sdk-only
  Invoke-DotnetChecked restore Examples.slnx --packages "$work/cache" --configfile NuGet.Config --disable-build-servers '-m:1'
  Invoke-DotnetChecked pack Examples.slnx --no-restore -c Release --disable-build-servers '-m:1'

  $packages = foreach ($project in $projects) {
    $name = Split-Path $project -Parent
    "$name/bin/Release/$name.1.0.0.mpack"
  }

  # Repack the project with a private DLL without invoking its referenced project's Build target.
  Invoke-DotnetChecked pack Example.Pluginaddin --no-build -c Release --disable-build-servers -o repacked

  $packages += 'repacked/Example.Pluginaddin.1.0.0.mpack'

  foreach ($package in $packages) {
    $name = (Split-Path $package -Leaf).Replace('.1.0.0.mpack', '')
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $package).Path)

    try {
      $expected = @('addin.info', "$name.dll", "$name.addin.xml")
      if ($name -eq 'Example.Pluginaddin') {
        $expected += 'Helper.dll', 'Data/example.txt' }

      if (Compare-Object $expected $zip.Entries.FullName) {
        throw "Unexpected payload in $package ... $($zip.Entries.FullName)" }

      $reader = [IO.StreamReader]::new($zip.GetEntry('addin.info').Open())

      try { $header = [xml]$reader.ReadToEnd() }
      finally { $reader.Dispose() }

      if ($header.Addin.Dependencies.Addin.id -ne 'Zero.Ide') {
        throw "Missing host dependency in $package" }
    } finally { $zip.Dispose() }
  }

  $manifest = 'Example.Pluginaddin/Example.Pluginaddin.addin.xml'
  (Get-Content $manifest -Raw).Replace('/Zero/Ide/Commands', '/Zero/Ide/Invalid') | Set-Content $manifest

  $log = dotnet pack Example.Pluginaddin --no-build -c Release --disable-build-servers 2>&1 | Out-String

  if (!$LASTEXITCODE -or $log -notmatch 'Unknown extension node') {
    throw "Expected a manifest error. $log" }

  # GitHub Actions propagates the last native exit code, including this expected rejection.
  $global:LASTEXITCODE = 0
  Write-Host 'External add-in package tests passed.'
}
finally
{
  Pop-Location
  try { [IO.Directory]::Delete($work, $true) }
  catch { Write-Warning "Could not remove temporary test directory $work. $_" }
}

