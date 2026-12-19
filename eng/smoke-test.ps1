$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)][string]$Command,
        [Parameter(Mandatory = $true)][string[]]$Arguments
    )

    $output = & $Command @Arguments
    $exitCode = $LASTEXITCODE
    $text = $output -join [Environment]::NewLine
    if ($exitCode -ne 0) {
        throw "$Command $($Arguments -join ' ') failed with exit code $exitCode.`n$text"
    }

    return $text
}

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$projectFile = Join-Path $repositoryRoot 'src/DotnetWrapped/DotnetWrapped.csproj'
$packageDirectory = Join-Path $repositoryRoot 'artifacts/nupkg'

$projectText = Get-Content -Path $projectFile -Raw
$versionMatch = [regex]::Match($projectText, '<Version>([^<]+)</Version>')
if (-not $versionMatch.Success) {
    throw "Could not read <Version> from $projectFile"
}
$version = $versionMatch.Groups[1].Value.Trim()

$packages = @(Get-ChildItem -Path $packageDirectory -Filter '*.nupkg' -File)
if ($packages.Count -ne 1) {
    throw "Expected exactly one .nupkg in $packageDirectory, found $($packages.Count)"
}

$root = Join-Path ([System.IO.Path]::GetTempPath()) ("dotnet-wrapped-smoke-" + [Guid]::NewGuid().ToString('N'))
$feed = Join-Path $root 'feed'
New-Item -ItemType Directory -Force -Path $feed | Out-Null

try {
    Copy-Item -Path $packages[0].FullName -Destination $feed

    $sourceRepository = Join-Path $root 'demo-repo'
    New-Item -ItemType Directory -Force -Path $sourceRepository | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $sourceRepository 'README.md'), "# Smoke test`n")

    Invoke-Native -Command 'git' -Arguments @('-C', $sourceRepository, 'init', '-q') | Out-Null
    Invoke-Native -Command 'git' -Arguments @('-C', $sourceRepository, 'config', 'user.name', 'Smoke Test') | Out-Null
    Invoke-Native -Command 'git' -Arguments @('-C', $sourceRepository, 'config', 'user.email', 'smoke@example.com') | Out-Null
    Invoke-Native -Command 'git' -Arguments @('-C', $sourceRepository, 'config', 'commit.gpgsign', 'false') | Out-Null
    Invoke-Native -Command 'git' -Arguments @('-C', $sourceRepository, 'add', 'README.md') | Out-Null

    $env:GIT_AUTHOR_NAME = 'Smoke Test'
    $env:GIT_AUTHOR_EMAIL = 'smoke@example.com'
    $env:GIT_COMMITTER_NAME = 'Smoke Test'
    $env:GIT_COMMITTER_EMAIL = 'smoke@example.com'
    $env:GIT_AUTHOR_DATE = '2026-03-04T10:00:00+00:00'
    $env:GIT_COMMITTER_DATE = '2026-03-04T10:00:00+00:00'
    Invoke-Native -Command 'git' -Arguments @('-C', $sourceRepository, 'commit', '-q', '-m', 'Initial smoke commit') | Out-Null

    foreach ($framework in @('net10.0', 'net11.0')) {
        Write-Host "Smoke testing dotnet-wrapped $version ($framework)"

        $toolDirectory = Join-Path $root "tool-$framework"
        Invoke-Native -Command 'dotnet' -Arguments @(
            'tool', 'install',
            '--tool-path', $toolDirectory,
            '--source', $feed,
            '--version', $version,
            '--framework', $framework,
            'dotnet-wrapped'
        ) | Out-Null

        $executable = if ($IsWindows) { 'dotnet-wrapped.exe' } else { 'dotnet-wrapped' }
        $tool = Join-Path $toolDirectory $executable
        if (-not (Test-Path -Path $tool -PathType Leaf)) {
            throw "Installed tool executable was not found at $tool"
        }

        $databasePath = Join-Path $root "smoke-$framework.db"
        $env:DOTNETWRAPPED_DB = $databasePath

        $reportedVersion = (Invoke-Native -Command $tool -Arguments @('--version')).Trim()
        if ($reportedVersion -ne $version) {
            throw "Expected --version to report $version, got $reportedVersion"
        }

        $scanOutput = Invoke-Native -Command $tool -Arguments @('scan', $sourceRepository, '--author', 'smoke@example.com')
        if ($scanOutput -notmatch 'Scan complete') {
            throw "Scan output did not report completion.`n$scanOutput"
        }

        $showOutput = Invoke-Native -Command $tool -Arguments @('show', '--year', '2026')
        if ($showOutput -notmatch 'Your 2026 in code') {
            throw "Show output did not contain the 2026 report.`n$showOutput"
        }

        $reposOutput = Invoke-Native -Command $tool -Arguments @('repos')
        if ($reposOutput -notmatch 'demo-repo') {
            throw "Repos output did not list demo-repo.`n$reposOutput"
        }

        $cardPath = Join-Path $root "card-$framework.svg"
        Invoke-Native -Command $tool -Arguments @('card', '--year', '2026', '--out', $cardPath) | Out-Null
        if (-not (Test-Path -Path $cardPath -PathType Leaf)) {
            throw "Card was not written to $cardPath"
        }

        $svg = Get-Content -Path $cardPath -Raw
        foreach ($expected in @(
            '2026 in code',
            'dotnet tool install --global dotnet-wrapped',
            'dotnet wrapped --year 2026',
            'data:font/woff2;base64,'
        )) {
            if (-not $svg.Contains($expected, [System.StringComparison]::Ordinal)) {
                throw "Card SVG did not contain '$expected'"
            }
        }

        Write-Host "  OK ($framework)"
    }
}
finally {
    Remove-Item -Path $root -Recurse -Force -ErrorAction SilentlyContinue
}
