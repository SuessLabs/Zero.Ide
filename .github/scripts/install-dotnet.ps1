#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$directory = Join-Path $env:RUNNER_TEMP 'zero-ide-dotnet'
if ($IsWindows) {
  $installer = Join-Path $env:RUNNER_TEMP 'dotnet-install.ps1'
  Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile $installer
  & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File $installer -Channel 10.0 -Architecture x64 -InstallDir $directory -NoPath
} else {
  $installer = Join-Path $env:RUNNER_TEMP 'dotnet-install.sh'
  Invoke-WebRequest https://dot.net/v1/dotnet-install.sh -OutFile $installer
  & bash $installer --channel 10.0 --architecture x64 --install-dir $directory --no-path
}
if ($LASTEXITCODE -ne 0) { throw 'Failed to install .NET SDK.' }
"DOTNET_ROOT=$directory" | Out-File -FilePath $env:GITHUB_ENV -Append -Encoding utf8
$directory | Out-File -FilePath $env:GITHUB_PATH -Append -Encoding utf8
