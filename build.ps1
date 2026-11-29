$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
Push-Location $PSScriptRoot
try {
    $sources = (Get-ChildItem -LiteralPath src -Filter '*.cs').FullName
    & $csc /nologo /warn:4 /codepage:65001 /target:winexe /platform:anycpu /optimize+ /win32icon:app.ico /out:Clipora.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Security.dll /r:System.Xml.dll /r:System.Web.Extensions.dll /resource:emoji_atlas.png,emoji_atlas.png /resource:emoji_pt.tsv,emoji_pt.tsv /resource:symbol_catalog.tsv,symbol_catalog.tsv /resource:CHANGELOG.txt,CHANGELOG.txt /resource:names_en.tsv,names_en.tsv /resource:emoji_names.tsv.gz,emoji_names.tsv.gz /resource:release_notes.tsv.gz,release_notes.tsv.gz /resource:docs/UNICODE-CLDR-LICENSE.txt,UNICODE-CLDR-LICENSE.txt $sources
    if ($LASTEXITCODE -ne 0) { throw "Falha na compilação ($LASTEXITCODE)." }
} finally {
    Pop-Location
}
