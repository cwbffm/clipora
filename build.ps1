param([string]$UpdatePublicKey = $env:CLIPORA_UPDATE_PUBLIC_KEY)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$updateResource = @()
if ($UpdatePublicKey) {
    $keyPath = (Resolve-Path -LiteralPath $UpdatePublicKey).Path
    $rsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider
    try {
        $rsa.PersistKeyInCsp = $false
        $rsa.FromXmlString([IO.File]::ReadAllText($keyPath))
        if (!$rsa.PublicOnly -or $rsa.KeySize -lt 2048) { throw 'Use somente uma chave publica RSA de no minimo 2048 bits.' }
    } finally { $rsa.Dispose() }
    $updateResource += "/resource:$keyPath,Clipora.UpdatePublicKey"
} else {
    # Sem chave pública, mantém a verificação por SHA-256 (como nas versões anteriores).
    $updateResource += '/define:ALLOW_UNSIGNED_UPDATES'
}
Push-Location $PSScriptRoot
try {
    $sources = (Get-ChildItem -LiteralPath src -Filter '*.cs').FullName
    & $csc /nologo /warn:4 /codepage:65001 /target:winexe /platform:anycpu /optimize+ /win32icon:app.ico /out:Clipora.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Security.dll /r:System.Xml.dll /r:System.Web.Extensions.dll /r:lib\Microsoft.Web.WebView2.Core.dll /r:lib\Microsoft.Web.WebView2.WinForms.dll /resource:emoji_atlas.png,emoji_atlas.png /resource:emoji_pt.tsv,emoji_pt.tsv /resource:symbol_catalog.tsv,symbol_catalog.tsv /resource:CHANGELOG.txt,CHANGELOG.txt /resource:names_en.tsv,names_en.tsv /resource:emoji_names.tsv.gz,emoji_names.tsv.gz /resource:release_notes.tsv.gz,release_notes.tsv.gz /resource:docs/UNICODE-CLDR-LICENSE.txt,UNICODE-CLDR-LICENSE.txt $sources $updateResource
    if ($LASTEXITCODE -ne 0) { throw "Falha na compilação ($LASTEXITCODE)." }
    Copy-Item -LiteralPath @('lib\Microsoft.Web.WebView2.Core.dll', 'lib\Microsoft.Web.WebView2.WinForms.dll') -Destination . -Force
} finally {
    Pop-Location
}
