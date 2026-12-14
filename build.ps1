param([string]$UpdatePublicKey = $env:CLIPORA_UPDATE_PUBLIC_KEY, [switch]$Development)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$updateResource = @()
if (!$UpdatePublicKey -and !$Development) { throw "Informe -UpdatePublicKey para distribuir ou -Development para teste local." }
if ($UpdatePublicKey) {
    $keyPath = (Resolve-Path -LiteralPath $UpdatePublicKey).Path
    $rsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider
    try {
        $rsa.PersistKeyInCsp = $false
        $rsa.FromXmlString([IO.File]::ReadAllText($keyPath))
        if (!$rsa.PublicOnly -or $rsa.KeySize -lt 2048 -or $rsa.KeySize -gt 8192) { throw 'Use somente uma chave publica RSA entre 2048 e 8192 bits.' }
        $publicXml = $rsa.ToXmlString($false)
    } finally { $rsa.Dispose() }
    $keyPath = [IO.Path]::GetTempFileName()
    $updateResource += "/resource:$keyPath,Clipora.UpdatePublicKey"
} else {
    Write-Warning "Teste local sem assinatura. Nao distribuir."
    $updateResource += '/define:ALLOW_UNSIGNED_UPDATES'
}
Push-Location $PSScriptRoot
try {
    if ($UpdatePublicKey) { [IO.File]::WriteAllText($keyPath, $publicXml) }
    $binary = if ($Development) { 'Clipora-Development.exe' } else { 'Clipora.exe' }
    $sources = (Get-ChildItem -LiteralPath src -Filter '*.cs').FullName
    & $csc /nologo /warn:4 /codepage:65001 /target:winexe /platform:anycpu /optimize+ /win32icon:app.ico "/out:$binary" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Security.dll /r:System.Xml.dll /r:System.Web.Extensions.dll /resource:emoji_atlas.png,emoji_atlas.png /resource:emoji_pt.tsv,emoji_pt.tsv /resource:symbol_catalog.tsv,symbol_catalog.tsv /resource:CHANGELOG.txt,CHANGELOG.txt /resource:names_en.tsv,names_en.tsv /resource:emoji_names.tsv.gz,emoji_names.tsv.gz /resource:release_notes.tsv.gz,release_notes.tsv.gz /resource:docs/UNICODE-CLDR-LICENSE.txt,UNICODE-CLDR-LICENSE.txt $sources $updateResource
    if ($LASTEXITCODE -ne 0) { throw "Falha na compilação ($LASTEXITCODE)." }
} finally {
    Pop-Location
    if ($UpdatePublicKey) { [IO.File]::Delete($keyPath) }
}
