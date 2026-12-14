# Assinatura das atualizações do Clipora

Execute em Windows PowerShell 5.1, na raiz de uma cópia isolada.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-CliporaUpdate.ps1 -SelfTest
```

O teste compila em uma pasta temporária, usa chaves descartáveis e simula a seleção de versões e a verificação dos anexos sem rede nem execução de instalador. O cliente legado é simulado pelo modo de desenvolvimento. O parâmetro opcional `-SelfTest` executa também os testes internos do Clipora.

## Candidata descartável

Ajuste as versões do aplicativo e do Inno Setup na cópia isolada. Exemplo para 1.0.146, com o ISCC no PATH.

```powershell
$ErrorActionPreference = 'Stop'
$rsa = New-Object Security.Cryptography.RSACryptoServiceProvider 2048
$rsa.PersistKeyInCsp = $false
try {
    [IO.File]::WriteAllText("$pwd\public.xml", $rsa.ToXmlString($false))
    .\build.ps1 -UpdatePublicKey .\public.xml
    & ISCC.exe /Q Clipora.iss
    if ($LASTEXITCODE) { throw 'ISCC falhou' }
    .\scripts\Sign-CliporaUpdate.ps1 -Installer .\Output\Clipora-1.0.146-Setup.exe -SigningKey $rsa -PublicKey .\public.xml
} finally {
    $rsa.Dispose()
}
```

Não distribua essa candidata. Ao descartar a chave, perde-se a capacidade de assinar a próxima atualização para ela. Para testar duas versões, assine ambas antes de descartar a chave.

## Distribuição futura

- A compilação exige XML público RSA de 2048 a 8192 bits em `-UpdatePublicKey` ou `CLIPORA_UPDATE_PUBLIC_KEY`. Para desenvolvimento local, `.\build.ps1 -Development` e `gerar-instalador.cmd` permitem usar apenas SHA-256 quando falta a chave. Nunca publique esses artefatos.
- Mantenha a chave privada fora do projeto, em provedor RSA de acesso restrito, com cópia de recuperação cifrada e restauração testada. Passe o objeto RSA autorizado a `-SigningKey`. Confira versão interna, nome do arquivo e código antes de assinar. Assine os bytes finais, após eventual Authenticode.
- A versão 1.0.145 sem chave ainda depende do GitHub e do SHA-256 para receber a primeira versão com chave. Para a tag estável `vX.Y.Z` em `cwbffm/clipora`, preserve `Clipora-X.Y.Z-Setup.exe` e inclua o anexo binário `Clipora-X.Y.Z-Setup.exe.sig`. O manifesto segue `AutomaticUpdate.ReleaseManifest` com RSA PKCS#1 v1.5 e SHA-256. O cliente com chave exige a assinatura e confere novamente o hash com o arquivo aberto antes da execução. A assinatura do manifesto não substitui Authenticode nem autentica instalações manuais.
- O Inno usa privilégios mínimos por padrão e oferece escolha de escopo. O atualizador seleciona o escopo da instalação existente. A simulação local não valida elevação ou instalação.
- Na rotação, assine com a chave antiga uma versão que incorpore a nova. Clientes que pularem essa versão precisarão instalar a intermediária manualmente por canal confiável. Se houver comprometimento ou perda sem recuperação, suspenda a distribuição automática e forneça uma reinstalação verificada por canal independente.

## Verificação manual e recuperação

Em uma cópia confiável do projeto, execute:

    .\scripts\Verify-CliporaInstaller.ps1 -Installer .\Output\Clipora-1.0.147-Setup.exe

Mantenha o arquivo .sig ao lado do instalador. O verificador usa scripts/update-public.xml. Obtenha a chave e o verificador por canal confiável independente do pacote. Em caso de erro, interrompa a instalação. Confira a versão desejada separadamente, pois uma assinatura antiga legítima continua válida.

Antes de trocar de computador ou reinstalar o Windows:

1. Exporte um backup protegido por senha. Guarde a senha separadamente. Restaure em outro perfil descartável, confira contagens e conteúdo dos modelos com dados de teste. O backup não inclui histórico, nem reativa pastas externas. Reconfigure sincronização e captura manualmente.
2. Trate a cópia DPAPI da chave como recuperação apenas do perfil atual. A cópia de arquivos DPAPI para outro computador não constitui um plano de recuperação independente.
3. Para produção, use um provedor de assinatura com recuperação cifrada independente e acesso restrito. Antes de migrar, teste a recuperação em ambiente isolado com um manifesto de teste e confira a assinatura contra a chave pública já distribuída. Nunca coloque material privado no Git, nos logs ou na pasta de sincronização.
4. Se a chave atual não puder ser recuperada independentemente, preserve o perfil original até concluir a rotação descrita acima. Não substitua silenciosamente a chave pública. Registre a data do ensaio e a impressão digital pública, sem dados privados.
