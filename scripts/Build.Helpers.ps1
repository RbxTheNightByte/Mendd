# Compatible with Windows PowerShell 5.1. No PowerShell 7 syntax.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-MendDotnetCandidates {
    $candidates = @()
    # Prefer known x64 roots. An old/x86 host early in PATH must not hide a
    # freshly installed x64 SDK; also enumerate every PATH command, not just one.
    foreach ($root in @($env:ProgramW6432, $env:ProgramFiles)) {
        if ($root) {
            $candidate = Join-Path $root 'dotnet\dotnet.exe'
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { $candidates += $candidate }
        }
    }
    foreach ($root in @($env:DOTNET_ROOT_X64, $env:DOTNET_ROOT)) {
        if ($root) {
            $candidate = Join-Path $root 'dotnet.exe'
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { $candidates += $candidate }
        }
    }
    $commands = @(Get-Command dotnet -All -CommandType Application -ErrorAction SilentlyContinue)
    foreach ($command in $commands) { $candidates += $command.Source }
    return $candidates | Select-Object -Unique
}

function Find-MendSdk {
    foreach ($candidate in @(Get-MendDotnetCandidates)) {
        try {
            $versions = @(& $candidate --list-sdks 2>$null)
            if ($LASTEXITCODE -eq 0 -and ($versions -match '^8\.\d+\.\d+\s')) { return $candidate }
        } catch { } # A broken host is not a reason to skip later valid hosts.
    }
    return $null
}

function Update-MendBuildPath {
    # winget installs .NET into Program Files. Refresh registry PATH as well: a
    # newly installed SDK must work in this process, without restarting cmd.
    $paths = @()
    foreach ($root in @($env:ProgramW6432, $env:ProgramFiles)) {
        if ($root) { $paths += (Join-Path $root 'dotnet') }
    }
    $paths += @([Environment]::GetEnvironmentVariable('Path', 'Machine'),
        [Environment]::GetEnvironmentVariable('Path', 'User'), $env:PATH)
    if ($env:LOCALAPPDATA) { $paths += (Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links') }
    $env:PATH = ($paths | Where-Object { $_ }) -join [IO.Path]::PathSeparator
}

function Get-MendSdk {
    param([switch]$NoInstall)
    $sdk = Find-MendSdk
    if ($sdk) { return $sdk }
    Update-MendBuildPath
    $sdk = Find-MendSdk
    if ($sdk) { return $sdk }
    Write-Host '.NET 8 SDK is required to compile (the target computer needs no SDK/runtime install).'
    Write-Host 'Manual install: winget install --id Microsoft.DotNet.SDK.8 --exact --architecture x64'
    Write-Host 'SDK download: https://dotnet.microsoft.com/download/dotnet/8.0'
    if ($NoInstall) {
        throw '.NET 8 SDK missing. Non-interactive mode never prompts or installs. Install it using: winget install --id Microsoft.DotNet.SDK.8 --exact'
    }
    $winget = Get-Command winget -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($null -eq $winget) {
        throw 'winget is unavailable. Install the .NET 8 SDK from https://dotnet.microsoft.com/download/dotnet/8.0, then retry.'
    }
    Write-Host 'Optional build prerequisite: download and install Microsoft .NET 8 SDK using winget.'
    Write-Host 'This needs internet, may request administrator consent, and changes this build computer.'
    $answer = Read-Host 'Type YES to install the SDK, or press Enter to cancel'
    if (-not [string]::Equals($answer.Trim(), 'YES', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'SDK installation declined. No install command was run. Install .NET 8 SDK manually and retry.'
    }
    & $winget.Source install --id Microsoft.DotNet.SDK.8 --exact --architecture x64 --source winget --accept-source-agreements --accept-package-agreements | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "winget SDK installation failed (exit $LASTEXITCODE). Install .NET 8 SDK manually and retry." }
    Update-MendBuildPath
    $sdk = Find-MendSdk
    if (-not $sdk) { throw 'winget finished, but .NET 8 SDK is still unavailable after refreshing PATH. Repair/install the x64 .NET 8 SDK and retry.' }
    return $sdk
}

function Assert-MendSingleFile {
    param([Parameter(Mandatory=$true)][string]$Directory,
          [Parameter(Mandatory=$true)][string]$Executable)
    $root = Get-Item -LiteralPath $Directory
    $entries = @(Get-ChildItem -LiteralPath $root.FullName -Force)
    # Compare a leaf name only, never an absolute path: TEMP may be an 8.3
    # alias while Get-ChildItem returns its long spelling (or vice versa).
    $app = @($entries | Where-Object {
        -not $_.PSIsContainer -and [string]::Equals($_.Name, $Executable, [StringComparison]::OrdinalIgnoreCase)
    })
    if ($app.Count -ne 1 -or $app[0].Length -eq 0) {
        throw "Publish did not produce a nonempty $Executable in '$Directory'."
    }
    if (($app[0].Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "Expected a real executable, not a link/reparse point: $Executable"
    }
    $extra = @($entries | Where-Object {
        $_.PSIsContainer -or -not [string]::Equals($_.Name, $Executable, [StringComparison]::OrdinalIgnoreCase)
    })
    if ($extra.Count -gt 0) {
        Write-Host "Unexpected publish companions in '$Directory':"
        foreach ($entry in $extra) {
            Write-Host ('  ' + $entry.Name + $(if ($entry.PSIsContainer) { ' [directory]' } else { '' }))
            if ($entry.PSIsContainer) {
                Get-ChildItem -LiteralPath $entry.FullName -Recurse -Force | ForEach-Object { Write-Host ('    ' + $_.FullName) }
            }
        }
        throw 'Publish produced companion files/directories listed above. Bundle them in the single file before packaging; no dependency was silently omitted.'
    }
    return $app[0].FullName
}

function Compress-MendPayload {
    param([string]$Application, [string]$Destination)
    $temporary = $Destination + '.' + [Guid]::NewGuid().ToString('N') + '.tmp'
    try {
        $inputStream = [IO.File]::OpenRead($Application)
        try {
            $outputStream = [IO.File]::Create($temporary)
            try {
                $gzip = New-Object IO.Compression.GZipStream($outputStream, [IO.Compression.CompressionLevel]::Optimal)
                try { $inputStream.CopyTo($gzip) } finally { $gzip.Dispose() }
            } finally { $outputStream.Dispose() }
        } finally { $inputStream.Dispose() }
        Move-Item -LiteralPath $temporary -Destination $Destination -Force
    } finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
    }
}
