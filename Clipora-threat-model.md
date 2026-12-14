## Executive summary

Clipora 1.0.147, revisão estática de 8ef3e53. Para uso pessoal com senhas, priorizar a exposição de cópias na sessão do Windows e de modelos sincronizados em XML. A proteção dos arquivos locais não se estende aos pixels salvos, aos destinatários da colagem ou ao XML anterior. Os cenários são hipóteses defensivas, sem demonstração de exploração.

## Scope and assumptions

- Confirmado pelo usuário em 14/12/2026: uso pessoal, senhas pessoais, pastas locais, nuvem e rede. Inclui o cliente Windows em src/, Clipora.iss, build.ps1 e scripts de assinatura. A conta interativa é o principal limite de identidade.
- Presume-se que o usuário às vezes copie senhas e que alguma pasta possa ser compartilhada. Sem serviço público de entrada identificado no fluxo principal. Acesso direto à máquina, privilégios administrativos e comprometimento do GitHub não são pressupostos.
- Fora do escopo: protótipo Tauri, versões antigas, auditoria interna de Windows, provedor de nuvem, servidor de arquivos e contas reais. Não foram inspecionados dados pessoais, permissões reais ou segredos de assinatura.
- Questões abertas: quem pode ler e gravar nas pastas? Há XML antigo ou versões retidas? A captura automática está ativa? Há recuperação da chave de assinatura independente do perfil? Pastas privadas e retenção curta reduzem a probabilidade de exposição. Ausência de recuperação eleva o risco de indisponibilidade.

## System model

### Primary components

Program.Main inicia a aplicação WinForms. App coordena bandeja, atalhos, captura, temporizadores e monitoramento da área de transferência (src/Program.cs:1216–1221, src/App.cs:116–177). Store mantém histórico, modelos, preferências e sincronização. Snip e OcrService processam imagens. AutomaticUpdate baixa e confere pacotes.

Separação operacional: --apply-update pertence à atualização. --preview e --selftest são utilitários locais. scripts/Measure* e scripts/Test-CliporaUpdate.ps1 são testes. build.ps1, gerar-instalador.cmd, Clipora.iss e scripts/Sign-CliporaUpdate.ps1 compõem a distribuição.

### Data flows and trust boundaries

- B1. Aplicativos ↔ Clipora. Mensagens Win32 e clipboard da sessão, texto, imagens e caminhos. Filtro de processos, classificação e expiração em src/App.cs:1049–1155. Sem autenticação criptográfica por produtor. O temporizador não impede leitura simultânea.
- B2. Tela → Clipora → disco ou clipboard. Bitmap local, OCR e PNG/JPEG em src/Snip.cs:1121–1232. Permissões da sessão e do destino. Não há garantia de ocultação de senhas nos pixels.
- B3. Clipora ↔ perfil. DPAPI CurrentUser, limites de tamanho, gravação temporária e substituição em src/Store.cs:599–603, ProtectBounded, PrepareHistorySave, SafeWrite. Leitura retrocompatível de dados antigos. Logs locais separados em src/CrashLog.cs:95–130, com tipo e código de erro.
- B4. Clipora ↔ pasta. Operações de arquivo locais, cliente de nuvem ou unidade mapeada. Permissões, identidade remota e criptografia de transporte dependem do ambiente. XML legível ou .enc com senha, derivação PBKDF2 e autenticação HMAC (src/Store.cs:1053–1199, src/BackupProtection.cs:12–78). O hash detecta mudanças, sem autenticar o autor do XML. Consulta por temporizador em src/App.cs:175. Sem limite agregado de alterações demonstrado.
- B5. Arquivo externo → importador. Seleção local de backup, XML ou DAT. Limites de leitura, proibição de DTD no XML e suporte a backup legado em src/Store.cs:1264–1328,1443–1462. A escolha do arquivo não comprova autoria. Exportação de backup pela interface exige senha (src/SettingsForm.General.cs:81–103).
- B6. Compilação → GitHub → Windows. Assinatura destacada sobre versão e hash, HTTPS, validação do nome, tamanho e assinatura na instalação automática (scripts/Sign-CliporaUpdate.ps1, src/AutomaticUpdate.cs:48–104,208–251,423). A instalação manual não passa por essa verificação do cliente. Inno usa privilégio mínimo por padrão com escolha de escopo (Clipora.iss:24–25). Sem evidência de limitação global de requisições além do agendamento local.
- B7. Operador → compilação. Arquivos locais e provedor RSA. build.ps1 exige chave pública para distribuição. O modo de desenvolvimento admite atualização sem assinatura. A autorização para assinar e publicar depende do operador e das permissões externas.

#### Diagram

```mermaid
flowchart LR
  subgraph Sessao
    Apps --> Clipboard
    Clipboard --> Clipora
    Clipora --> Clipboard
    Tela --> OCR
    OCR --> Clipora
  end
  Clipora --> Perfil
  Perfil --> Clipora
  Clipora --> Capturas
  Clipora --> Pasta
  Pasta --> Clipora
  Arquivos --> Clipora
  Operador --> Build
  Build --> GitHub
  GitHub --> Atualizador
  Atualizador --> Clipora
```

## Assets and security objectives

C = confidencialidade, I = integridade, A = disponibilidade.

| Asset | Why it matters | Security objective (C/I/A) |
|---|---|---|
| Senhas, histórico e OCR | Acesso a contas pessoais | C, I |
| Modelos, preferências e senha de sincronização | Conteúdo reutilizado e destinos de gravação | C, I, A |
| Capturas, backups e logs | Resíduos fora do histórico | C, A |
| Perfil, chaves e arquivos de recuperação | Continuidade após reinstalação | C, A |
| Binário, chave privada e canal de lançamento | Confiança na próxima versão | I, C, A |
| Interface e disco | Disponibilidade durante cópias e sincronização | A |

## Attacker model

### Capabilities

Um aplicativo na mesma sessão pode participar do clipboard. Um destinatário de pasta pode ler ou modificar arquivos conforme sua permissão. Um terceiro pode fornecer um arquivo para importação ou oferecer um instalador por outro canal. Um operador pode cometer erros de publicação. Falha de disco e perda de perfil são eventos adicionais de disponibilidade.

### Non-capabilities

Leitura de uma pasta não implica acesso à conta Windows, senha de sincronização ou chave privada. Não se presume quebra de DPAPI, RSA, TLS ou HMAC, execução remota, direitos administrativos ou acesso público à rede doméstica.

## Entry points and attack surfaces

| Surface | How reached | Trust boundary | Notes | Evidence (repo path / symbol) |
|---|---|---|---|---|
| Histórico, bandeja, Alt+C, modelos e colagem | Eventos e atalhos | B1 | Destino e conteúdo variam | src/App.cs RegisterHotkey, ProtectText, ExpireSecrets |
| Print Screen e OCR | Seleção, salvamento e reconhecimento | B2 | Arquivos independentes | src/Snip.cs SaveImage, CopyRecognizedTextAsync |
| Perfil, logs e diagnóstico | Início, gravação e erro | B3 | DPAPI e diagnóstico opcional | src/Store.cs Load, src/CrashLog.cs Write, src/PerfProbe.cs |
| Pasta compartilhada | Seletor e temporizador | B4 | Sincronização opcional | src/SettingsForm.Templates.cs:88–116, src/Store.cs PullSyncCore |
| Restauração e modelos | Arquivos selecionados | B5 | Dados externos | src/Store.cs ImportBackup, ImportTemplates, ImportClclTemplates |
| Atualizador e instalador | Temporizador, CLI e execução manual | B6 | Vias distintas de confiança | src/Program.cs Main, src/AutomaticUpdate.cs Apply, Clipora.iss |
| Produção e teste | Invocação local | B7 | Chave, compilador e pacote | build.ps1, scripts/Sign-CliporaUpdate.ps1, scripts/Test-CliporaUpdate.ps1 |

## Top abuse paths

1. TM-001. Uma senha é copiada. Outro aplicativo da sessão lê o clipboard antes do vencimento. A conta pessoal fica exposta.
2. TM-002. Um modelo privado foi sincronizado em XML. O usuário ativa senha. Um leitor da pasta ainda encontra a versão anterior.
3. TM-003. Um participante com permissão de gravação altera um modelo sem autenticação. O usuário cola conteúdo inesperado.
4. TM-004. Uma captura inclui dados privados. O salvamento cria uma imagem em pasta compartilhada. Outro leitor vê os pixels.
5. TM-005. Um arquivo externo é restaurado. Dados inesperados alteram preferências ou consomem recursos. A sessão fica indisponível ou usa um destino indesejado.
6. TM-006. Um instalador manual é obtido fora do canal verificado. O usuário executa um pacote de origem incerta.
7. TM-007. Perda do perfil impede recuperar dados protegidos ou manter a assinatura. A restauração e futuras atualizações ficam prejudicadas.
8. TM-008. Um caminho de rede é aceito durante a seleção e descartado na recarga. As cópias divergem sem que o usuário perceba.

## Threat model table

| Threat ID | Threat source | Prerequisites | Threat action | Impact | Impacted assets | Existing controls (evidence) | Gaps | Recommended mitigations | Detection ideas | Likelihood | Impact severity | Priority |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| TM-001 | Aplicativo local | Mesma sessão, senha copiada | Leitura simultânea ou persistência por classificação incompleta | Acesso indevido a conta | Senhas | App.cs ProtectText e ExpireSecrets, Store.cs PrepareHistorySave | Expiração não revoga leitura prévia | Priorizar preenchimento direto no gerenciador de senhas, testar exclusões e expiração | Marcadores fictícios, sem registrar valores | Média, uso de senhas confirmado | Alta, perda de conta | high |
| TM-002 | Leitor da pasta | XML atual ou anterior acessível | Ler modelos pessoais | Exposição duradoura | Modelos | Store.cs SyncName, SettingsForm.Templates.cs:101–111 alerta e opção .enc | XML e versões antigas podem persistir | Padrão cifrado para novas pastas, verificar importação antes de oferecer limpeza confirmada, revisar retenção | Indicador local de XML residual | Média, três modos de pasta | Alta se houver dados privados | high |
| TM-003 | Outro escritor | Permissão de alterar arquivos | Modificar XML ou repor versão antiga | Colagem incorreta ou perda de edição | Modelos | Store.cs WriteSync verifica revisão, BackupProtection.cs verifica MAC | Hash não comprova autoria, conteúdo antigo válido pode reaparecer | Restringir escrita, confirmar mudanças inesperadas, guardar revisão recuperável | Contar conflitos e regressões sem conteúdo | Média, depende de ACL | Média, requer uso do modelo | medium |
| TM-004 | Leitor do destino | Captura com dados privados salva | Consultar imagem fora do histórico | Divulgação | Capturas | Snip.cs:1218–1232 escolha do destino | Salvamento não herda DPAPI do histórico | Indicar destino e avisar ao ativar salvamento compartilhado | Testar com tela fictícia | Média, depende do salvamento | Alta para credenciais visíveis | high |
| TM-005 | Fornecedor de arquivo | Importação voluntária | Fornecer dados inesperados | Configuração indevida ou indisponibilidade | Preferências, recursos | Store.cs ReadBounded, SafeXmlSettings, ImportBackup | Confiança no remetente e nos destinos importados | Prévia, confirmar diretórios, testar limites e restauração atômica | Contadores de rejeições por tipo | Baixa, interação explícita | Média, mudança local | medium |
| TM-006 | Distribuidor indevido | Instalação manual ou erro operacional | Entregar pacote incorreto | Execução de software indesejado | Aplicativo, perfil | AutomaticUpdate.cs VerifyPackageSignature, build.ps1, Clipora.iss:24 | Assinatura do manifesto não equivale a verificação manual pelo Windows | Verificador independente com chave confiável, validar pacote e assinatura antes de publicar | Conferir hash e assinatura em máquina limpa | Baixa, atualização automática protegida | Alta, acesso do usuário | medium |
| TM-007 | Falha operacional | Perfil perdido sem recuperação independente | Perder acesso a dados ou assinatura | Perda de dados e continuidade | Perfil e chaves | Store.cs Protect, SettingsForm.General.cs backup, scripts/Sign-CliporaUpdate.md | Duas cópias sob o mesmo perfil não garantem recuperação externa | Testar backup cifrado em outro perfil e planejar recuperação independente da chave. Histórico não integra o backup | Ensaio de recuperação documentado | Média, reinstalação ou troca de PC | Alta, perda potencialmente definitiva | high |
| TM-008 | Configuração de rede | Caminho UNC aceito pelo seletor | Reiniciar e perder o destino | Modelos desatualizados | Disponibilidade e integridade | Store.cs SafeLocalDir:1251, SettingsForm.Templates.cs:88–111 | Validação diferente na escolha e na carga | Aplicar mesma validação antes de salvar, mostrar estado desconectado, testar unidade mapeada e UNC | Conferir destino após reabrir sem gravar caminho em log | Média se UNC direto | Média, divergência | medium |

## Criticality calibration

- Critical. Comprometimento comprovado do canal de assinatura com distribuição ampla ou exposição massiva de senhas sem interação. Nenhum cenário confirmado nesse nível.
- High. Exposição de credencial na sessão, modelo privado legível por terceiros ou perda irreversível de acesso.
- Medium. Modelo alterado que depende de colagem, instalação manual de origem indevida ou sincronização interrompida.
- Low. Diagnóstico agregado sem conteúdo ou atraso breve e recuperável sem perda. Não incluídos entre os oito principais.

A classificação combina oportunidade e dano considerando controles existentes. Sem compartilhamento efetivo, TM-002 e TM-004 perdem prioridade. Acesso de terceiros com escrita aumenta TM-003. TM-008 é inferência do código. SafeLocalDir rejeita UNC direto e aceita sintaxe com letra de unidade. Acesso, autenticação SMB e disponibilidade de unidade mapeada exigem teste no ambiente real.

## Focus paths for security review

| Path | Why it matters | Related Threat IDs |
|---|---|---|
| src/App.cs, src/Store.cs, src/PopupForm.Actions.cs | Classificação, expiração e colagem | TM-001 |
| src/SettingsForm.Templates.cs, src/Store.cs, src/BackupProtection.cs | Migração, conflitos e diretórios | TM-002, TM-003, TM-008 |
| src/Snip.cs, src/Ocr.cs | Destino dos pixels e do texto | TM-004 |
| src/SettingsForm.General.cs, src/Store.cs | Importação, restauração e vínculo ao perfil | TM-005, TM-007 |
| src/AutomaticUpdate.cs, build.ps1, Clipora.iss, scripts/Sign-CliporaUpdate.ps1 | Confiança no instalador e continuidade da assinatura | TM-006, TM-007 |
