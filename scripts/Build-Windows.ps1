param([switch]$NoInstall)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Build.Helpers.ps1')
$work = $null
$result = 1
try {
    $root = Split-Path -Parent $PSScriptRoot
    Set-Location -LiteralPath $root
    Write-Host "`n=== Mend Antivirus - Windows x64 release build ==="
    Write-Host "Source folder: $root"
    foreach ($source in @('src\MendAntivirus\MendAntivirus.csproj', 'src\MendSetup\MendSetup.csproj')) {
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing source: $source. Extract the complete source folder first." }
    }
    $sdk = Get-MendSdk -NoInstall:$NoInstall
    $work = Join-Path ([IO.Path]::GetTempPath()) ('MendAntivirusBuild-' + [Guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $work
    $common = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-p:EnableWindowsTargeting=true', '-p:PublishSingleFile=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:IncludeAllContentForSelfExtract=true',
        '-p:EnableCompressionInSingleFile=true', '-p:PublishTrimmed=false',
        '-p:DebugType=None', '-p:DebugSymbols=false')
    Write-Host "`n[1/4] Publishing self-contained antivirus..."
    & $sdk publish 'src\MendAntivirus\MendAntivirus.csproj' @common -o (Join-Path $work 'app')
    if ($LASTEXITCODE -ne 0) { throw "Application publish failed (exit $LASTEXITCODE)." }
    $app = Assert-MendSingleFile -Directory (Join-Path $work 'app') -Executable 'MendAntivirus.exe'
    Write-Host "`n[2/4] Compressing and embedding the application..."
    $payloadFolder = Join-Path $root 'src\MendSetup\Payload'
    $null = New-Item -ItemType Directory -Path $payloadFolder -Force
    Compress-MendPayload -Application $app -Destination (Join-Path $payloadFolder 'MendAntivirus.exe.gz')
    Write-Host "`n[3/4] Publishing the self-contained setup..."
    & $sdk publish 'src\MendSetup\MendSetup.csproj' @common -o (Join-Path $work 'setup')
    if ($LASTEXITCODE -ne 0) { throw "Setup publish failed (exit $LASTEXITCODE)." }
    $setup = Assert-MendSingleFile -Directory (Join-Path $work 'setup') -Executable 'MendAntivirusSetup.exe'
    Write-Host "`n[4/4] Copying the final installer..."
    $null = New-Item -ItemType Directory -Path (Join-Path $root 'dist') -Force
    Copy-Item -LiteralPath $setup -Destination (Join-Path $root 'dist\MendAntivirusSetup.exe') -Force
    Write-Host "`nBUILD SUCCEEDED"
    Write-Host "Output: $(Join-Path $root 'dist\MendAntivirusSetup.exe')"
    Write-Host 'Copy this one EXE to Windows 10/11 x64. All .NET runtimes and UI libraries are bundled; no target download/install is required.'
    $result = 0
} catch {
    Write-Host "`nBUILD FAILED: $($_.Exception.Message)"
    Write-Host 'Initial NuGet restore needs internet. Check disk space and the exact error above.'
    Write-Host 'An older file in dist, if any, has NOT been refreshed before the final copy phase.'
} finally {
    try {
        if ($work -and (Test-Path -LiteralPath $work)) { Remove-Item -LiteralPath $work -Recurse -Force }
    } catch {
        Write-Warning "Temporary build cleanup failed: $($_.Exception.Message). Remove '$work' manually after the lock is released. Build result is unchanged."
    }
}
exit $result
