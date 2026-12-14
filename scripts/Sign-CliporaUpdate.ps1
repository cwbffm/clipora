param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][Security.Cryptography.RSA]$SigningKey,
    [string]$PublicKey
)
$ErrorActionPreference = 'Stop'
$file = Get-Item -LiteralPath $Installer
if ($file.Name -cnotmatch '^Clipora-([0-9]+\.[0-9]+\.[0-9]+)-Setup\.exe$' -or !$file.Length) {
    throw 'Esperado Clipora-X.Y.Z-Setup.exe nao vazio.'
}
$version = [version]$Matches[1]
if ($version.ToString() -cne $Matches[1]) { throw 'Versao nao canonica.' }
if ($SigningKey.KeySize -lt 2048 -or $SigningKey.KeySize -gt 8192) {
    throw 'Use RSA entre 2048 e 8192 bits.'
}
$stream = $file.OpenRead()
try {
    $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash.ToLowerInvariant()
    # AutomaticUpdate.ReleaseManifest: ASCII, LF final, sem BOM.
    $manifest = [Text.Encoding]::ASCII.GetBytes("Clipora update v1`n$version`n$hash`n")
    $signature = $SigningKey.SignData($manifest, [Security.Cryptography.HashAlgorithmName]::SHA256,
        [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    if (!$PublicKey) { $PublicKey = Join-Path $PSScriptRoot 'update-public.xml' }
    $pending = [IO.Path]::GetTempFileName()
    try {
        [IO.File]::WriteAllBytes($pending, $signature)
        & "$PSScriptRoot\Verify-CliporaInstaller.ps1" -Installer $file.FullName -Signature $pending -PublicKey $PublicKey
        [IO.File]::WriteAllBytes($file.FullName + '.sig', $signature)
    } finally { [IO.File]::Delete($pending) }
} finally {
    $stream.Dispose()
}
