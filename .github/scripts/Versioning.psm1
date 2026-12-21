#Requires -Version 7.2
Set-StrictMode -Version Latest

$script:VersionPath = 'source/Version.props'

function Get-VersionPattern {
  param([ValidateSet('VersionPrefix', 'IdeVersion')][string]$Property)
  return [regex]"(<$Property\b[^>]*>)([^<]*)(</$Property>)"
}

function ConvertTo-VersionParts {
  param([Parameter(Mandatory)][string]$Value)

  if ($Value -notmatch '^\d+\.\d+\.\d+\.\d+$') {
    throw "Expected Major.Minor.Revision.Build, received '$Value'."
  }
  $parts = foreach ($part in $Value.Split('.')) {
    $number = 0
    if (-not [int]::TryParse($part, [ref]$number) -or $number -gt 65534) {
      throw 'Each version component must be between 0 and 65534.'
    }
    $number
  }
  return $parts
}

function Get-PropsVersion {
  param(
    [Parameter(Mandatory)][AllowEmptyString()][string]$Contents,
    [ValidateSet('VersionPrefix', 'IdeVersion')][string]$Property = 'VersionPrefix'
  )

  $prefixes = (Get-VersionPattern $Property).Matches($Contents)
  if ($prefixes.Count -ne 1) {
    throw "Expected exactly one $Property in the version properties file."
  }
  $value = $prefixes[0].Groups[2].Value
  $null = ConvertTo-VersionParts $value
  return $value
}

function Get-NextVersion {
  param(
    [Parameter(Mandatory)][string]$Current,
    [Parameter(Mandatory)][ValidateSet('develop', 'master')][string]$Branch,
    [string[]]$Baselines = @()
  )

  [int[]]$parts = ConvertTo-VersionParts $Current
  foreach ($baseline in $Baselines) {
    [int[]]$candidate = ConvertTo-VersionParts $baseline

    # Build continues across releases, including older tags where master reset it.
    $parts[3] = [Math]::Max($parts[3], $candidate[3])
    if ($candidate[0] -eq $parts[0] -and $candidate[1] -eq $parts[1]) {
      $parts[2] = [Math]::Max($parts[2], $candidate[2])
    }
  }

  # Increment Build number
  if ($Branch -eq 'master') {
    $parts[2]++
  }

  # Increment Revision number
  $parts[3]++

  $version = $parts -join '.'
  $null = ConvertTo-VersionParts $version
  return $version
}

function Set-PropsVersion {
  param(
    [Parameter(Mandatory)][string]$Contents,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][ValidateSet('develop', 'master')][string]$Branch,
    [ValidateSet('VersionPrefix', 'IdeVersion')][string]$Property = 'VersionPrefix'
  )

  $null = Get-PropsVersion $Contents $Property
  $null = ConvertTo-VersionParts $Version
  $updated = (Get-VersionPattern $Property).Replace($Contents, [System.Text.RegularExpressions.MatchEvaluator]{
    param($match)
    $match.Groups[1].Value + $Version + $match.Groups[3].Value
  })

  if ($Branch -eq 'master') {
    $updated = [regex]::Replace($updated,
      '(<VersionSuffix\b[^>]*>)[^<]*(</VersionSuffix>)', '$1$2')
  }
  return $updated
}

function Invoke-VersionGit {
  param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][string[]]$Arguments,
    [switch]$AllowFailure
  )

  $startInfo = [System.Diagnostics.ProcessStartInfo]::new('git')
  $startInfo.WorkingDirectory = $Directory
  $startInfo.UseShellExecute = $false
  $startInfo.CreateNoWindow = $true
  $startInfo.RedirectStandardOutput = $true
  $startInfo.RedirectStandardError = $true

  foreach ($argument in $Arguments) {
    $startInfo.ArgumentList.Add($argument) }

  $process = [System.Diagnostics.Process]::Start($startInfo)

  try {
    $outputTask = $process.StandardOutput.ReadToEndAsync()
    $errorTask = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    $result = [pscustomobject]@{
      Output = $outputTask.GetAwaiter().GetResult().Trim()
      Error = $errorTask.GetAwaiter().GetResult().Trim()
      ExitCode = $process.ExitCode
    }
    if ($result.ExitCode -ne 0 -and -not $AllowFailure) {
      throw "git $($Arguments[0]) failed: $($result.Error) $($result.Output)"
    }

    return $result
  } finally {
    $process.Dispose()
  }
}

function Update-ZeroVersion {
  param(
    [Parameter(Mandatory)][ValidateSet('develop', 'master')][string]$Branch,
    [Parameter(Mandatory)][ValidatePattern('^[1-9]\d*$')][string]$PullRequest,
    [string]$Directory = (Get-Location).Path
  )

  $Directory = (Resolve-Path -LiteralPath $Directory).Path

  function Get-GitText {
    param([string[]]$GitArguments)
    (Invoke-VersionGit -Directory $Directory -Arguments $GitArguments).Output
  }

  if (Get-GitText @('status', '--porcelain')) {
    throw 'The checkout must be clean.' }

  $marker = "Zero-Ide-Version-PR: ${Branch}#$PullRequest"
  $remoteRef = "refs/remotes/origin/$Branch"

  $propsPath = Join-Path $Directory $script:VersionPath
  $null = Get-GitText @('config', 'user.name', 'github-actions[bot]')
  $null = Get-GitText @('config', 'user.email', '41898282+github-actions[bot]@users.noreply.github.com')

  for ($attempt = 0; $attempt -lt 12; $attempt++) {
    $null = Get-GitText @('fetch', 'origin', "+refs/heads/${Branch}:$remoteRef", '--tags')
    $previous = Get-GitText @('log', $remoteRef, '--format=%H', '--max-count=1', "--grep=^${marker}$")

    if ($previous) {
      $props = Get-GitText @('show', "${previous}:$script:VersionPath")
      $version = Get-PropsVersion $props 'IdeVersion'
      $tag = "v$version"
      $tagRef = "refs/tags/$tag"
      $existingTag = Invoke-VersionGit -Directory $Directory -Arguments @('rev-parse', '--verify', "${tagRef}^{commit}") -AllowFailure

      if ($existingTag.ExitCode -ne 0 -and $Branch -eq 'develop') {
        # Develop bumps created before prereleases were enabled have no tag.
        $null = Get-GitText @('tag', '-a', $tag, '-m', "Zero IDE $tag", $previous)
        $push = Invoke-VersionGit -Directory $Directory -Arguments @('push', 'origin', $tagRef) -AllowFailure

        if ($push.ExitCode -ne 0) {
          $null = Get-GitText @('tag', '-d', $tag)
          throw "Unable to tag the existing develop version $version. $($push.Error)"
        }
      } elseif ($existingTag.Output -ne $previous) {
        throw "Release tag $tag does not point to the version commit."
      }

      $null = Get-GitText @('switch', '--detach', $previous)
      return [pscustomobject]@{ version = $version; tag = $tag; commit = $previous; reused = $true }
    }

    $null = Get-GitText @('switch', '--detach', $remoteRef)
    $contents = [IO.File]::ReadAllText($propsPath)
    [string[]]$baselines = @(
      (Get-GitText @('tag', '--list', 'v*')).Split("`n") |
        Where-Object { $_ -match '^v\d+\.\d+\.\d+\.\d+$' } |
        ForEach-Object { $_.Substring(1) }
    )
    $lastBump = Get-GitText @('log', $remoteRef, '--first-parent', '--format=%H', '--max-count=1',
      "--grep=^Zero-Ide-Version-PR: ${Branch}#[0-9][0-9]*$")

    if ($lastBump) {
      $props = Get-GitText @('show', "${lastBump}:$script:VersionPath")
      $baselines += Get-PropsVersion $props 'IdeVersion'
    }

    $version = Get-NextVersion -Current (Get-PropsVersion $contents 'IdeVersion') -Branch $Branch -Baselines $baselines
    $contents = Set-PropsVersion -Contents $contents -Version $version -Branch $Branch -Property IdeVersion

    [IO.File]::WriteAllText($propsPath, $contents)

    $null = Get-GitText @('add', '--', $script:VersionPath)
    $null = Get-GitText @('commit', '-m', "chore: bump IDE to v$version", '-m', $marker)
    $commit = Get-GitText @('rev-parse', 'HEAD')
    $tag = "v$version"
    $null = Get-GitText @('tag', '-a', $tag, '-m', "Zero IDE $tag")
    $refspecs = @("HEAD:refs/heads/$Branch", "refs/tags/$tag")
    $push = Invoke-VersionGit -Directory $Directory -Arguments (@('push', '--atomic', 'origin') + $refspecs) -AllowFailure

    if ($push.ExitCode -eq 0) {
      return [pscustomobject]@{ version = $version; tag = $tag; commit = $commit; reused = $false }
    }

    $null = Get-GitText @('tag', '-d', $tag)
    if ($push.Error -match 'GH006|GH013') {
      throw "Branch rules blocked the version commit. Configure VERSION_TOKEN with contents write access and permission to bypass the pull request requirement. $($push.Error)"
    }

    if ($attempt -eq 11) {
      throw "Unable to push version after 12 attempts: $($push.Error)" }

    Start-Sleep -Milliseconds ([Math]::Min(500 * ($attempt + 1), 5000))
  }
}

Export-ModuleMember -Function ConvertTo-VersionParts, Get-PropsVersion, Get-NextVersion, Set-PropsVersion, Invoke-VersionGit, Update-ZeroVersion
