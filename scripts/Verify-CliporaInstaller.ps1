param(
    [Parameter(Mandatory)][string]$Installer,
    [string]$Signature = "$Installer.sig",
    [string]$PublicKey
)
$ErrorActionPreference = 'Stop'
if (!$PublicKey) { $PublicKey = Join-Path $PSScriptRoot 'update-public.xml' }
$file = Get-Item -LiteralPath $Installer
if ($file.Name -cnotmatch '^Clipora-([0-9]+\.[0-9]+\.[0-9]+)-Setup\.exe$') { throw 'Invalid filename' }
$version = $Matches[1]
if (([version]$version).ToString() -cne $version) { throw 'Invalid version' }
$sidecar = Get-Item -LiteralPath $Signature
if ($sidecar.Length -gt 1024) { throw 'Invalid signature size' }
$rsa = New-Object Security.Cryptography.RSACryptoServiceProvider
$rsa.PersistKeyInCsp = $false
try {
    $rsa.FromXmlString([IO.File]::ReadAllText((Get-Item -LiteralPath $PublicKey).FullName))
    if (!$rsa.PublicOnly -or $rsa.KeySize -lt 2048 -or $sidecar.Length * 8 -ne $rsa.KeySize) { throw 'Invalid public key or signature size' }
    $inputFile = $file.OpenRead()
    try {
        $hash = (Get-FileHash -InputStream $inputFile -Algorithm SHA256).Hash.ToLowerInvariant()
        $data = [Text.Encoding]::ASCII.GetBytes("Clipora update v1\n$version\n$hash\n".Replace('\n',[string][char]10))
        if (!$rsa.VerifyData($data, 'SHA256', [IO.File]::ReadAllBytes($sidecar.FullName))) { throw 'Invalid signature' }
        "OK Clipora $version SHA256 $hash"
    } finally { $inputFile.Dispose() }
} finally { $rsa.Dispose() }
