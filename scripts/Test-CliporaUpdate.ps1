param([switch]$SelfTest)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ("CliporaUpdate-" + [guid]::NewGuid())
$null = New-Item -ItemType Directory -Path "$work\docs" -Force
$key = New-Object Security.Cryptography.RSACryptoServiceProvider 2048
$other = New-Object Security.Cryptography.RSACryptoServiceProvider 2048
$key.PersistKeyInCsp = $other.PersistKeyInCsp = $false

function Assert-Rejected([scriptblock]$Action, [string]$Reason) {
    try { & $Action } catch {
        if ($_.Exception.GetBaseException().Message -like "*$Reason*") { return }
        throw
    }
    throw "Aceito indevidamente ($Reason)"
}
function Test-Transition($Type, $Installed, $Target, $Expected) {
    $name = "Clipora-$Target-Setup.exe"
    $asset = @{name=$name; state='uploaded'; size=3; digest="sha256:$hash"
        browser_download_url="https://github.com/cwbffm/clipora/releases/download/v$Target/$name"}
    $json = @{tag_name="v$Target"; assets=@($asset)} | ConvertTo-Json -Depth 4
    $version = $null
    $found = $Type::FindPackage($json,[version]$Installed,[ref]$version)
    if ([bool]$found -ne $Expected) { throw "Transicao $Installed para $Target" }
    if ($Type::FindPackage($json.Replace('github.com','example.org'),[version]$Installed,[ref]$version)) {
        throw 'Origem indevida'
    }
}
Push-Location $work
try {
    Copy-Item "$root\src" . -Recurse
    Copy-Item "$root\docs\UNICODE-CLDR-LICENSE.txt" docs
    Copy-Item "$root\build.ps1","$root\app.ico","$root\emoji_atlas.png","$root\*.tsv","$root\*.gz","$root\CHANGELOG.txt" .
    Assert-Rejected { .\build.ps1 -UpdatePublicKey '' } 'UpdatePublicKey'
    [IO.File]::WriteAllText("$work\public.xml",$key.ToXmlString($false))
    .\build.ps1 -Development -UpdatePublicKey ''
    $old = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$work\Clipora-Development.exe")).GetType('ClclModerno.AutomaticUpdate')
    .\build.ps1 -UpdatePublicKey .\public.xml
    if ($SelfTest) {
        $process = Start-Process -FilePath "$work\Clipora.exe" -ArgumentList "--selftest" -PassThru -WindowStyle Hidden -Wait
        if ($process.ExitCode -ne 0) { throw "Selftest falhou ($($process.ExitCode))" }
        "OK - selftest"
    }
    $new = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$work\Clipora.exe")).GetType('ClclModerno.AutomaticUpdate')
    $installer = "$work\Clipora-1.0.147-Setup.exe"
    [IO.File]::WriteAllText($installer,'abc')
    $hash = (Get-FileHash $installer).Hash
    Test-Transition $old 1.0.145 1.0.146 $true
    Test-Transition $new 1.0.146 1.0.147 $true
    Test-Transition $new 1.0.146 1.0.145 $false
    $sig = "$installer.sig"
    $argsForCheck = @($sig,[version]'1.0.147',$hash)
    $old.GetMethod('VerifyPackageSignature',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,$argsForCheck)
    $check = $new.GetMethod('VerifyPackageSignature',[Reflection.BindingFlags]'NonPublic,Static')
    Assert-Rejected { $check.Invoke($null,$argsForCheck) } 'ausente'
    $sign = "$PSScriptRoot\Sign-CliporaUpdate.ps1"
    Assert-Rejected { & $sign -Installer $installer -SigningKey $other -PublicKey .\public.xml } 'Invalid signature'
    [IO.File]::WriteAllBytes($sig,$other.SignData($new.GetMethod('ReleaseManifest',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,@([version]'1.0.147',$hash)),'SHA256'))
    Assert-Rejected { $check.Invoke($null,$argsForCheck) } 'inv'
    & $sign -Installer $installer -SigningKey $key -PublicKey .\public.xml
    $check.Invoke($null,$argsForCheck)
    Assert-Rejected { $check.Invoke($null,@($sig,[version]'1.0.148',$hash)) } 'inv'
    [IO.File]::AppendAllText($installer,'x')
    Assert-Rejected { $check.Invoke($null,@($sig,[version]'1.0.147',(Get-FileHash $installer).Hash)) } 'inv'
    if ($new::Verify($installer,$hash)) { throw 'Pacote adulterado aceito' }
    $bytes = [IO.File]::ReadAllBytes($sig)
    $bytes[0] = $bytes[0] -bxor 1
    [IO.File]::WriteAllBytes($sig,$bytes)
    Assert-Rejected { $check.Invoke($null,$argsForCheck) } 'inv'
    'OK - transicoes simuladas, origem, chave, versao, pacote e assinatura'
} finally {
    Pop-Location
    $key.Dispose()
    $other.Dispose()
    if ((Resolve-Path $work).Path -eq $work -and (Split-Path $work -Leaf) -match '^CliporaUpdate-[a-f0-9-]{36}$') {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
