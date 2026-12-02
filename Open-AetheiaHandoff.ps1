[CmdletBinding()]
param([switch]$CheckOnly)
$ErrorActionPreference = 'Stop'

$local = [Environment]::GetFolderPath('LocalApplicationData')
# Use the developer account's existing control launcher, including under a redirected TEMP.
$certs = Join-Path $local 'AetheiaDevCerts'
if (!(Test-Path -LiteralPath (Join-Path $certs 'Control\Open-AetheiaVS.ps1'))) {
    $local = Join-Path $env:USERPROFILE 'AppData\Local'
    $certs = Join-Path $local 'AetheiaDevCerts'
}
$control = Join-Path $certs 'Control\Open-AetheiaVS.ps1'
$player = Join-Path $certs 'Player'
$stage = Join-Path $local 'Temp\Aetheia-8G4-Player'
$asset = Join-Path $PSScriptRoot 'Assets\Aetheia\World1PlayerTLS.bytes'
$files = @('world1-player.pfx', 'world1-player.cer', 'world1-player.dpapi')

function Read-PlayerIdentity($folder) {
    $pfx = Join-Path $folder $files[0]
    $der = Join-Path $folder $files[1]
    $protected = Get-Content -LiteralPath (Join-Path $folder $files[2]) -Raw
    $pwd = ConvertTo-SecureString $protected
    try {
        $cert = [Security.Cryptography.X509Certificates.X509Certificate2]::new($pfx, $pwd)
        try {
            $raw = [Convert]::ToBase64String($cert.RawData)
            $san = $cert.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.17' }
            # Exact DER sequence containing the single iPAddress SAN 127.0.0.1.
            if (!$cert.HasPrivateKey -or !$san -or [BitConverter]::ToString($san.RawData) -ne '30-06-87-04-7F-00-00-01' -or
                $cert.NotBefore -gt (Get-Date) -or $cert.NotAfter -le (Get-Date) -or
                $raw -cne [Convert]::ToBase64String([IO.File]::ReadAllBytes($der)) -or
                $raw -cne [Convert]::ToBase64String([IO.File]::ReadAllBytes($asset))) {
                throw 'Player certificate, IP SAN, validity or Unity public certificate mismatch.'
            }
            return $pwd
        } finally { $cert.Dispose() }
    } catch { $pwd.Dispose(); throw }
}

$ready = @($files | Where-Object { !(Test-Path -LiteralPath (Join-Path $player $_)) }).Count -eq 0
if ($ready) { $source = $player } else { $source = $stage }
$secret = Read-PlayerIdentity $source
try {
    if ($CheckOnly) { Write-Host "Verified GameServer identity and Unity pin for 127.0.0.1:7778 in $source"; return }
    if (Get-Process devenv -ErrorAction SilentlyContinue) { throw 'Close Visual Studio, then run this launcher so the new process receives the settings.' }
    if (!$ready) {
        [IO.Directory]::CreateDirectory($player) | Out-Null
        foreach ($file in $files) {
            $from = Join-Path $stage $file
            $to = Join-Path $player $file
            if ([IO.File]::Exists($to)) {
                if ((Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $from).Hash) {
                    throw "Existing $to differs. Installation stopped."
                }
            } else { [IO.File]::Copy($from, $to, $false) }
        }
        (Read-PlayerIdentity $player).Dispose()
    }
    # Remove only matching staging copies after independently verifying the installed set.
    foreach ($file in $files) {
        $from = Join-Path $stage $file
        $to = Join-Path $player $file
        if ((Test-Path -LiteralPath $from) -and (Get-FileHash -LiteralPath $from).Hash -eq (Get-FileHash -LiteralPath $to).Hash) {
            Remove-Item -LiteralPath $from
        }
    }
    $names = @('AETHEIA_GAME_PLAYER_TLS_ENABLED','AETHEIA_GAME_PLAYER_TLS_PORT',
        'AETHEIA_GAME_PLAYER_TLS_CERT_PATH','AETHEIA_GAME_PLAYER_TLS_CERT_PASSWORD',
        'AETHEIA_WORLD_1_PLAYER_TLS_HOST','AETHEIA_WORLD_1_PLAYER_TLS_PORT','AETHEIA_LOGIN_HANDOFF_ENABLED')
    $previous = @{}
    foreach ($name in $names) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
    try {
        $env:AETHEIA_GAME_PLAYER_TLS_ENABLED = 'true'
        $env:AETHEIA_GAME_PLAYER_TLS_PORT = '7778'
        $env:AETHEIA_GAME_PLAYER_TLS_CERT_PATH = Join-Path $player $files[0]
        $env:AETHEIA_GAME_PLAYER_TLS_CERT_PASSWORD = [Net.NetworkCredential]::new('', $secret).Password
        $env:AETHEIA_WORLD_1_PLAYER_TLS_HOST = '127.0.0.1'
        $env:AETHEIA_WORLD_1_PLAYER_TLS_PORT = '7778'
        $env:AETHEIA_LOGIN_HANDOFF_ENABLED = 'true'
        & $control
    } finally {
        foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process') }
    }
} finally { $secret.Dispose() }
