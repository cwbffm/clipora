param(
    [string]$Source = (Split-Path $PSScriptRoot),
    [ValidateRange(1,1000)][int]$Iterations = 30,
    [ValidateRange(0,86400)][int]$StressSeconds = 0,
    [switch]$Windows,
    [switch]$TestSync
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
    # Grant the driver access to the actual queue without constructing the tray,
    # registering global hooks or copying the save implementation into the test.
    $files = foreach ($file in Get-ChildItem (Join-Path $root src) -Filter '*.cs') {
        if ($file.Name -eq 'App.cs') {
            $copy = Join-Path $temp 'App.cs'
            $sourceText = [IO.File]::ReadAllText($file.FullName)
            # Observe every attempted sync, including failures followed by a successful retry.
            if (!$sourceText.Contains('syncStamp = writeTemplates();')) { throw 'Unsupported snapshot callback' }
            $sourceText = $sourceText.Replace('syncStamp = writeTemplates();', 'syncStamp = ObserveSync(writeTemplates);')
            [IO.File]::WriteAllText($copy, $sourceText.Replace('internal class App : ApplicationContext','internal partial class App : ApplicationContext'))
            $copy
        } elseif ($file.Name -eq 'QuickMenu.cs') {
            # Do not synthesize keyboard input, even if Alt is held on the host.
            $copy = Join-Path $temp 'QuickMenu.cs'
            [IO.File]::WriteAllText($copy, [IO.File]::ReadAllText($file.FullName).Replace('Native.MaskMenuKey();', ''))
            $copy
        } else { $file.FullName }
    }
    $resources = foreach ($file in 'emoji_atlas.png','emoji_pt.tsv','symbol_catalog.tsv','CHANGELOG.txt','names_en.tsv','emoji_names.tsv.gz','release_notes.tsv.gz','docs/UNICODE-CLDR-LICENSE.txt') {
        "/resource:$(Join-Path $root $file),$(Split-Path -Leaf $file)"
    }
    $exe = Join-Path $temp Measure.exe
    & $csc /nologo /optimize+ /codepage:65001 /main:ClclModerno.Measure "/out:$exe" /r:System.Web.Extensions.dll /r:System.Security.dll $resources $files "$PSScriptRoot\Measure.cs"
    if ($LASTEXITCODE) { throw 'Compilation failed' }
    & $exe $Iterations $StressSeconds ([int]$Windows.IsPresent) ([int]$TestSync.IsPresent)
    if ($LASTEXITCODE) { throw 'Measurement failed' }
} finally {
    $env:CLIPORA_PERF = $previous
    if ((Split-Path -Leaf $temp) -match '^clipora-perf-[a-f0-9]{32}$' -and (Split-Path $temp) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
        Remove-Item -LiteralPath $temp -Recurse -Force
    }
}
