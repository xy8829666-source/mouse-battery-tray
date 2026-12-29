# Compile the app and run offline suites without starting the tray or probing HID.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'Install .NET Framework 4.8 on 64-bit Windows before running these checks.'
}

$root = Split-Path -Parent $PSScriptRoot
$flags = @('/nologo', '/platform:x64', '/codepage:65001', '/warn:4',
           '/warnaserror+', '/optimize+', '/unsafe')
$build = Join-Path ([IO.Path]::GetTempPath()) ('mbt-check-' + [guid]::NewGuid().ToString('N'))
$app = Join-Path $build 'MouseBatteryTray.exe'
$tests = Join-Path $build 'BatteryTests.exe'

function Invoke-BatterySuite {
    param([string]$ExpectedSummary, [string[]]$Options = @())

    $lines = & $tests @Options
    $exitCode = $LASTEXITCODE
    $lines | Write-Output
    if ($exitCode -ne 0 -or $lines -notcontains $ExpectedSummary) {
        throw "Offline suite failed or incomplete. Expected '$ExpectedSummary'."
    }
}

New-Item -ItemType Directory -Path $build | Out-Null
Push-Location -LiteralPath $root
try {
    & $compiler @flags /target:winexe /win32manifest:src\app.manifest /win32icon:src\MouseBatteryTray.ico "/out:$app" src\*.cs
    if ($LASTEXITCODE -ne 0) { throw 'Application compilation failed.' }

    & $compiler @flags "/out:$tests" /main:MouseBatteryTray.BatteryTests src\*.cs tests\BatteryTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }

    Invoke-BatterySuite -ExpectedSummary 'PASS total=16'
    Invoke-BatterySuite -ExpectedSummary 'PASS filters=4' -Options '--filters'
    Invoke-BatterySuite -ExpectedSummary 'PASS alerts=6' -Options '--alerts'
    Write-Output 'PASS 26/26 offline checks'
} finally {
    Pop-Location
    foreach ($file in @($app, $tests)) {
        if (Test-Path -LiteralPath $file -PathType Leaf) {
            Remove-Item -LiteralPath $file
        }
    }
    # Only remove the empty directory that this run created.
    [IO.Directory]::Delete($build, $false)
}
