param(
    [string]$Source = (Split-Path $PSScriptRoot),
    [ValidateRange(1,1000)][int]$Iterations = 30,
    [ValidateRange(0,86400)][int]$StressSeconds = 0
)
# Compile the same STA driver with either checkout. No running Clipora instance,
# global shortcuts, desktop pixels, personal profiles or clipboard required.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Source).Path
$temp = Join-Path ([IO.Path]::GetTempPath()) ('clipora-perf-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
$previous = $env:CLIPORA_PERF
try {
    $env:CLIPORA_PERF = '1'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
    $files = (Get-ChildItem (Join-Path $root src) -Filter '*.cs').FullName
    $resources = foreach ($file in 'emoji_atlas.png','emoji_pt.tsv','symbol_catalog.tsv','CHANGELOG.txt','names_en.tsv','emoji_names.tsv.gz','release_notes.tsv.gz','docs/UNICODE-CLDR-LICENSE.txt') {
        "/resource:$(Join-Path $root $file),$(Split-Path -Leaf $file)"
    }
    $exe = Join-Path $temp Measure.exe
    & $csc /nologo /optimize+ /codepage:65001 /main:ClclModerno.Measure "/out:$exe" /r:System.Web.Extensions.dll /r:System.Security.dll $resources $files "$PSScriptRoot\Measure.cs"
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    & $exe $Iterations $StressSeconds
    if ($LASTEXITCODE) { throw 'Measurement failed' }
} finally {
    $env:CLIPORA_PERF = $previous
    if ((Split-Path -Leaf $temp) -match '^clipora-perf-[a-f0-9]{32}$' -and (Split-Path $temp) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
