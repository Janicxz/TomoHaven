param(
    [Parameter(Mandatory)][string]$BuildVersion,
    [string]$Artifacts = 'artifacts'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = (Resolve-Path $Artifacts).Path
$app = Join-Path $root 'app'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$spec = (Resolve-Path (Join-Path $PSScriptRoot 'TomoHaven.iss')).Path
$tool = Get-Command ISCC.exe -ErrorAction SilentlyContinue
$compiler = if ($tool) { $tool.Source } else { $null }
if (-not $compiler) {
    $compiler = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe'
}
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'Inno Setup 6 compiler not found.' }
if ($BuildVersion -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw 'Invalid installer version.' }

function Invoke-Checked([string]$Exe, [string[]]$Arguments, [int]$Timeout = 90000) {
    $process = Start-Process -FilePath $Exe -ArgumentList $Arguments -PassThru
    try {
        if (-not $process.WaitForExit($Timeout)) {
            Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
            throw "Timed out: $Exe"
        }
        if ($process.ExitCode -ne 0) { throw "Exit $($process.ExitCode): $Exe" }
    }
    finally { $process.Dispose() }
}

function Compile-Setup([string]$Payload, [string]$OutputFolder, [string]$Version) {
    New-Item -ItemType Directory -Force $OutputFolder | Out-Null
    & $compiler /Qp "/DBuildVersion=$Version" "/DPublishDir=$Payload" "/DOutputFolder=$OutputFolder" $spec
    if ($LASTEXITCODE -ne 0) { throw 'Could not compile installer.' }
    $result = Join-Path $OutputFolder 'TomoHaven-Windows-Setup.exe'
    if (-not (Test-Path -LiteralPath $result -PathType Leaf)) { throw 'Installer is missing.' }
}

$test = Join-Path $root ('installer-test-' + [Guid]::NewGuid().ToString('N'))
$olderPayload = Join-Path $test 'older-payload'
$olderOut = Join-Path $test 'older-setup'
$installed = Join-Path $test 'installed'
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\TomoHaven.Janicxz.Windows_is1'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'TomoHaven.lnk'
if ((Test-Path -LiteralPath $entry) -or (Test-Path -LiteralPath $shortcut)) {
    throw 'This smoke test requires a clean CI profile. Do not run it on an existing installation.'
}
New-Item -ItemType Directory -Force $olderPayload | Out-Null
Copy-Item (Join-Path $app '*') $olderPayload -Recurse
'Upgrade predecessor fixture' | Set-Content (Join-Path $olderPayload 'BUILD.txt')

try {
    Compile-Setup $olderPayload $olderOut '0.0.1'
    Compile-Setup $app $dist $BuildVersion
    $setupArgs = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-', ('/DIR="' + $installed + '"'))
    Invoke-Checked (Join-Path $olderOut 'TomoHaven-Windows-Setup.exe') $setupArgs
    $entryData = Get-ItemProperty -LiteralPath $entry
    if ($entryData.DisplayVersion -ne '0.0.1' -or -not (Test-Path -LiteralPath $shortcut)) {
        throw 'Fresh per-user install did not register or create its shortcut.'
    }
    if ((Get-Content -Raw (Join-Path $installed 'BUILD.txt')).Trim() -ne 'Upgrade predecessor fixture') {
        throw 'Predecessor payload missing.'
    }

    $setupArgs = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-')
    Invoke-Checked (Join-Path $dist 'TomoHaven-Windows-Setup.exe') $setupArgs
    if ((Get-ItemProperty -LiteralPath $entry).DisplayVersion -ne $BuildVersion -or
        (Get-Content -Raw (Join-Path $installed 'BUILD.txt')).Trim() -ne (Get-Content -Raw (Join-Path $app 'BUILD.txt')).Trim()) {
        throw 'Upgrade did not replace the payload at its existing path.'
    }

    $exe = Join-Path $installed 'TomoHaven.exe'
    foreach ($attempt in 1..2) {
        $report = Join-Path $test "installed-$attempt.txt"
        Invoke-Checked $exe @('--smoke-test', ('"' + $report + '"')) 45000
        if (-not (Select-String -Quiet -LiteralPath $report -Pattern '^PASS:')) { throw 'Installed WPF smoke report failed.' }
    }

    $uninstaller = Get-ChildItem -LiteralPath $installed -Filter 'unins*.exe' -File | Select-Object -First 1
    if (-not $uninstaller) { throw 'Uninstaller is missing.' }
    Invoke-Checked $uninstaller.FullName @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
    for ($wait = 0; $wait -lt 20 -and (Test-Path -LiteralPath $entry); $wait++) { Start-Sleep -Milliseconds 500 }
    if ((Test-Path -LiteralPath $exe) -or (Test-Path -LiteralPath $entry) -or (Test-Path -LiteralPath $shortcut)) {
        throw 'Uninstall left the installed program, entry, or Start menu shortcut.'
    }
    'PASS: fresh per-user install, in-place upgrade, two installed WPF launch/exit cycles, uninstall and shortcut removal.' |
        Set-Content (Join-Path $dist 'installer-smoke.txt')
}
finally {
    if (Test-Path -LiteralPath $entry) {
        $uninstaller = Get-ChildItem -LiteralPath $installed -Filter 'unins*.exe' -File -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($uninstaller) {
            try { Invoke-Checked $uninstaller.FullName @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') }
            catch { Write-Warning $_ }
        }
    }
}
