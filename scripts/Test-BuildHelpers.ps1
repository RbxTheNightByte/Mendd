# Pure regression harness. winget, SDK discovery and consent are test doubles:
# this script never downloads or installs a prerequisite.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Build.Helpers.ps1')
$passed = 0
function Assert($condition, [string]$name) {
    if (-not $condition) { throw "FAIL: $name" }
    $script:passed++
    Write-Host "PASS: $name"
}
function Must-Fail([scriptblock]$action, [string]$pattern, [string]$name) {
    try { & $action | Out-Null } catch {
        Assert ($_.Exception.Message -match $pattern) $name
        return
    }
    throw "FAIL: $name did not throw"
}
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('MendBuildTests-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $temporary
try {
    $folder = Join-Path $temporary 'Long publish folder ! & (test)'
    $null = New-Item -ItemType Directory -Path $folder
    $exe = Join-Path $folder 'MendAntivirus.exe'
    [IO.File]::WriteAllBytes($exe, [byte[]](77, 90, 1, 2, 3))
    # This path spells the exact same file differently, reproducing the old
    # FullName-vs-env-path failure without needing Windows 8.3 support.
    $alias = Join-Path $folder '../Long publish folder ! & (test)/MendAntivirus.exe'
    $oldExtras = @(Get-ChildItem -LiteralPath (Split-Path -LiteralPath $alias) -Recurse -File |
        Where-Object FullName -ne $alias)
    Assert ($oldExtras.Count -eq 1) 'baseline absolute-path guard wrongly counts the exe itself'
    $found = Assert-MendSingleFile (Split-Path -LiteralPath $alias) 'MendAntivirus.exe'
    Assert ((Split-Path -Leaf $found) -eq 'MendAntivirus.exe') 'alias spelling and special characters pass leaf-name guard'
    $payload = Join-Path $temporary 'app.exe.gz'
    Compress-MendPayload $found $payload
    $payloadStream = [IO.File]::OpenRead($payload)
    try {
        $gzip = New-Object IO.Compression.GZipStream($payloadStream, [IO.Compression.CompressionMode]::Decompress)
        try {
            $output = New-Object IO.MemoryStream
            try { $gzip.CopyTo($output); Assert ([BitConverter]::ToString($output.ToArray()) -eq '4D-5A-01-02-03') 'real gzip round trip' }
            finally { $output.Dispose() }
        } finally { $gzip.Dispose() }
    } finally { $payloadStream.Dispose() }
    $companion = Join-Path $folder 'Missing.UI.Library.dll'
    [IO.File]::WriteAllText($companion, 'dependency')
    $diagnostic = & { try { Assert-MendSingleFile $folder 'MendAntivirus.exe' | Out-Null } catch { Write-Host $_.Exception.Message } } 6>&1 | Out-String
    Assert ($diagnostic.Contains('Missing.UI.Library.dll')) 'exact real companion name printed'
    Must-Fail { Assert-MendSingleFile $folder 'MendAntivirus.exe' } 'companion' 'real app companion rejected'
    Remove-Item -LiteralPath $companion
    $nested = Join-Path $folder 'runtimes'
    $null = New-Item -ItemType Directory -Path $nested
    [IO.File]::WriteAllText((Join-Path $nested 'native.dll'), 'dependency')
    Must-Fail { Assert-MendSingleFile $folder 'MendAntivirus.exe' } 'companion' 'nested native dependency rejected'
    Remove-Item -LiteralPath $nested -Recurse -Force
    Must-Fail { Assert-MendSingleFile $folder 'MendAntivirusSetup.exe' } 'nonempty' 'missing setup exe rejected'
    [IO.File]::WriteAllBytes($exe, [byte[]]@())
    Must-Fail { Assert-MendSingleFile $folder 'MendAntivirus.exe' } 'nonempty' 'zero-byte exe rejected'

    $oldHost = Join-Path $temporary 'old-host.ps1'
    $goodHost = Join-Path $temporary 'sdk8-host.ps1'
    [IO.File]::WriteAllText($oldHost, "'9.0.100 [old-host]'; " + '$global:LASTEXITCODE=0')
    [IO.File]::WriteAllText($goodHost, "'8.0.428 [x64-sdk8]'; " + '$global:LASTEXITCODE=0')
    $savedRoots = @($env:ProgramW6432, $env:ProgramFiles, $env:DOTNET_ROOT_X64, $env:DOTNET_ROOT)
    $env:ProgramW6432 = ''; $env:ProgramFiles = ''; $env:DOTNET_ROOT_X64 = ''; $env:DOTNET_ROOT = ''
    $knownRoot = Join-Path $temporary 'Program Files'
    $null = New-Item -ItemType Directory -Path (Join-Path $knownRoot 'dotnet')
    $knownExe = Join-Path $knownRoot 'dotnet/dotnet.exe'
    [IO.File]::WriteAllText($knownExe, 'candidate-discovery fixture only')
    $env:ProgramW6432 = $knownRoot
    function Get-Command { param($Name, [switch]$All, $CommandType, $ErrorAction) return @() }
    Assert (@(Get-MendDotnetCandidates) -contains $knownExe) 'known Program Files SDK root discovered when no dotnet is on PATH'
    $env:ProgramW6432 = ''
    $env:DOTNET_ROOT_X64 = Join-Path $knownRoot 'dotnet'
    Assert (@(Get-MendDotnetCandidates) -contains $knownExe) 'DOTNET_ROOT_X64 already names the dotnet directory'
    $env:DOTNET_ROOT_X64 = ''
    function Get-Command {
        param($Name, [switch]$All, $CommandType, $ErrorAction)
        return @([PSCustomObject]@{Source=$oldHost}, [PSCustomObject]@{Source=$goodHost})
    }
    try { Assert ((Find-MendSdk) -eq $goodHost) 'old first PATH host cannot hide a later .NET 8 SDK host' }
    finally {
        Remove-Item -LiteralPath Function:Get-Command -Force
        $env:ProgramW6432 = $savedRoots[0]; $env:ProgramFiles = $savedRoots[1]
        $env:DOTNET_ROOT_X64 = $savedRoots[2]; $env:DOTNET_ROOT = $savedRoots[3]
    }

    # Save/redefine functions locally: actual Windows code paths are exercised,
    # but no real winget, consent dialog or environment mutation is performed.
    $script:findCount = 0; $script:refreshCount = 0; $script:promptCount = 0
    $global:MendTestWingetCount = 0; $script:availableAfter = 999; $script:answer = ''
    $script:hasWinget = $true; $global:MendTestInstallExit = 0
    function Find-MendSdk {
        $script:findCount++
        if ($script:findCount -ge $script:availableAfter) { return 'dotnet-test-double' }
        return $null
    }
    function Update-MendBuildPath { $script:refreshCount++ }
    function Read-Host { param($Prompt) $script:promptCount++; return $script:answer }
    $fakeWinget = Join-Path $temporary 'winget-test-double.ps1'
    [IO.File]::WriteAllText($fakeWinget, '$global:MendTestWingetCount++; $global:LASTEXITCODE=$global:MendTestInstallExit')
    function Get-Command {
        param($Name, $CommandType, $ErrorAction)
        if ($Name -eq 'winget' -and $script:hasWinget) { return [PSCustomObject]@{Source=$fakeWinget} }
        return $null
    }
    Must-Fail { Get-MendSdk -NoInstall } 'Non-interactive' 'no-pause/no-install fails clearly'
    Assert ($promptCount -eq 0 -and $global:MendTestWingetCount -eq 0) 'automation never prompts or installs'
    $script:answer = 'y'
    Must-Fail { Get-MendSdk } 'declined' 'non-explicit y does not install'
    Assert ($global:MendTestWingetCount -eq 0) 'declined SDK consent runs no installer'
    $script:answer = 'YES'; $script:availableAfter = $findCount + 3
    $beforeRefresh = $refreshCount
    $sdk = Get-MendSdk
    Assert ($sdk -eq 'dotnet-test-double' -and $global:MendTestWingetCount -eq 1) 'explicit YES invokes installer and rechecks SDK'
    Assert ($refreshCount -eq $beforeRefresh + 2) 'PATH refreshed before detection and after installation'
    $script:availableAfter = 999; $global:MendTestInstallExit = 5
    Must-Fail { Get-MendSdk } 'exit 5' 'winget failure is not reported as SDK success'
    $global:MendTestInstallExit = 0
    Must-Fail { Get-MendSdk } 'still unavailable' 'successful winget without usable SDK fails closed'
    $script:hasWinget = $false; $beforePrompt = $promptCount
    Must-Fail { Get-MendSdk } 'winget is unavailable' 'missing winget gives manual SDK path'
    Assert ($promptCount -eq $beforePrompt) 'missing winget does not request meaningless consent'
    $script:availableAfter = $findCount + 2
    $sdk = Get-MendSdk -NoInstall
    Assert ($sdk -eq 'dotnet-test-double') 'existing SDK found after PATH refresh in automation'
    $tokens = $null; $parseErrors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Build-Windows.ps1'), [ref]$tokens, [ref]$parseErrors)
    Assert ($parseErrors.Count -eq 0) 'Windows build entry point parses'
    $cleanup = @($ast.FindAll({
        param($node)
        $node -is [Management.Automation.Language.TryStatementAst] -and
        $null -ne $node.Finally -and $node.Finally.Extent.Text.Contains('Build result is unchanged')
    }, $true))[0].Finally.Extent.Text
    $work = Join-Path $temporary 'locked-fixture'
    $result = 0
    function Test-Path { param($LiteralPath) return $true }
    function Remove-Item { param($LiteralPath, [switch]$Recurse, [switch]$Force) throw 'simulated AV lock' }
    try {
        $warning = & ([scriptblock]::Create($cleanup.Substring(1, $cleanup.Length - 2))) 3>&1 | Out-String
        Assert ($result -eq 0 -and $warning.Contains('simulated AV lock')) 'cleanup lock warns without overriding successful result'
    } finally {
        Microsoft.PowerShell.Management\Remove-Item -LiteralPath Function:Remove-Item -Force
        Microsoft.PowerShell.Management\Remove-Item -LiteralPath Function:Test-Path -Force
    }
    Write-Host "PASS: $passed build-helper assertions"
} finally {
    Remove-Item -LiteralPath Function:Get-Command -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath Function:Read-Host -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $temporary -Recurse -Force
}
exit 0
