$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$ver = '1.0.0'
$dist = Join-Path $root 'dist'
$portDir = Join-Path $dist "Clipora-$ver-Portable"
$portZip = Join-Path $dist "Clipora-$ver-Portable.zip"
$setupExe = Join-Path $dist "Clipora-$ver-Setup.exe"
$gzTemp = Join-Path $dist 'Clipora.exe.gz'

$running = Get-Process -Name 'Clipora' -ErrorAction SilentlyContinue
if ($running) { $running | Stop-Process -Force; Start-Sleep -Milliseconds 400 }

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

Push-Location $root
try {
    Write-Output '=== 1. Compilando Clipora.exe (/warn:4) ==='
    $sources = (Get-ChildItem -LiteralPath 'src' -Filter '*.cs').FullName
    & $csc /nologo /warn:4 /codepage:65001 /target:winexe /platform:anycpu /optimize+ /win32icon:app.ico /out:Clipora.exe `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Security.dll /r:System.Xml.dll `
        /resource:emoji_atlas.png,emoji_atlas.png /resource:emoji_pt.tsv,emoji_pt.tsv $sources
    if ($LASTEXITCODE -ne 0) { throw "Falha na compilação do Clipora.exe ($LASTEXITCODE)." }

    Write-Output '=== 2. Executando --selftest ==='
    $psi = New-Object System.Diagnostics.ProcessStartInfo((Join-Path $root 'Clipora.exe'), '--selftest')
    $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $p = [System.Diagnostics.Process]::Start($psi)
    $out = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
    ($out -split "`r?`n") | Select-Object -Last 4
    if ($p.ExitCode -ne 0) { throw "Selftest falhou ($($p.ExitCode))." }

    Write-Output '=== 3. Montando versão Portátil ==='
    if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }
    New-Item -ItemType Directory -Path $portDir | Out-Null
    Copy-Item -LiteralPath (Join-Path $root 'Clipora.exe') -Destination $portDir
    Copy-Item -LiteralPath (Join-Path $root 'LEIAME.txt') -Destination $portDir
    [System.IO.File]::WriteAllText((Join-Path $portDir 'portable.flag'), "Modo portátil ativo: os dados ficam na pasta Dados ao lado do Clipora.exe.`r`n", (New-Object System.Text.UTF8Encoding($false)))
    Compress-Archive -Path (Join-Path $portDir '*') -DestinationPath $portZip -CompressionLevel Optimal -Force

    Write-Output '=== 4. Compilando Instalador Universal (Usuário/Admin) ==='
    $inStream = [System.IO.File]::OpenRead((Join-Path $root 'Clipora.exe'))
    $outStream = [System.IO.File]::Create($gzTemp)
    $gzStream = New-Object System.IO.Compression.GZipStream($outStream, [System.IO.Compression.CompressionLevel]::Optimal)
    try { $inStream.CopyTo($gzStream) }
    finally { $gzStream.Dispose(); $outStream.Dispose(); $inStream.Dispose() }

    try {
        & $csc /nologo /warn:4 /codepage:65001 /target:winexe /platform:anycpu /optimize+ /win32icon:app.ico /out:$setupExe `
            /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll `
            /resource:"$gzTemp,Clipora.exe.gz" /resource:"LEIAME.txt,LEIAME.txt" /resource:"app.ico,app.ico" `
            (Join-Path $PSScriptRoot 'CliporaSetup.cs')
        if ($LASTEXITCODE -ne 0) { throw "Falha na compilação do instalador ($LASTEXITCODE)." }
    } finally {
        if (Test-Path -LiteralPath $gzTemp) { Remove-Item -LiteralPath $gzTemp -Force }
    }

    Write-Output '=== 5. Gerando SHA256SUMS.txt ==='
    $hSetup = (Get-FileHash -LiteralPath $setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
    $hPort = (Get-FileHash -LiteralPath $portZip -Algorithm SHA256).Hash.ToLowerInvariant()
    $sums = "$hSetup  Clipora-$ver-Setup.exe`r`n$hPort  Clipora-$ver-Portable.zip`r`n"
    [System.IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), $sums, (New-Object System.Text.UTF8Encoding($false)))
    Write-Output $sums
} finally {
    Pop-Location
}
