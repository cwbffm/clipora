# Clipora Windows — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox syntax for tracking.

**Goal:** Reduzir pausas mensuráveis, limitar a exposição de itens protegidos e validar atualizações assinadas localmente.

**Architecture:** Preservar WinForms e as rotinas de persistência do Store. Separar diagnóstico optativo, regras de itens sensíveis e distribuição de assinaturas em três entregas testáveis. Integrar em prévia isolada.

**Tech Stack:** C# 5, .NET Framework 4.8, PowerShell, DPAPI, RSA/SHA-256 e Inno Setup 6.

**Spec:** docs/superpowers/specs/2026-12-11-desempenho-seguranca-design.md

## Global Constraints

Windows 10 e 11. Base 1290fae. Preservar visual, dados, atalhos e formatos. Apenas dados fictícios e ambiente descartável. Sem publicação, alteração da instalação pessoal ou chave privada no repositório. Não declarar sucesso em sistemas indisponíveis.

## Review Focus

1. Fechamento com gravação em andamento deve preservar a última alteração.
2. Revelar e ocultar novamente não pode deixar resíduos de pesquisa ou exportação.
3. Expirar uma senha não deve apagar uma cópia posterior diferente.
4. Uma assinatura válida para outra versão deve ser recusada.
5. A ausência de chave na compilação de distribuição deve interromper a compilação.

### 1. Desempenho e integridade

**Files:** src/App.cs, src/Store.cs, src/Program.cs, novo src/PerfProbe.cs e novo scripts/Measure-Clipora.ps1.
**Interfaces:** Store.PrepareHistorySave() retorna Action e Store.PrepareTemplatesSave() retorna Func<long>. PerfProbe.Record(string operation, long elapsedMs) aceita somente nomes previstos e duração.

- [ ] Trabalhar em cópia isolada. Compilar a base com powershell -File .\build.ps1 e executar .\Clipora.exe --selftest. Esperar 178 aprovações. Medir antes de otimizar.
- [ ] Adicionar teste de fechamento durante gravação com segunda cópia fictícia. Reabrir o perfil e verificar a última alteração. Reproduzir qualquer falha antes de alterar a fila.
- [ ] Instrumentar preparação na interface, escrita, sincronização e atrasos do ciclo de mensagens sob CLIPORA_PERF=1. Desativado por padrão. Testar que nenhum conteúdo ou caminho sai no relatório.
- [ ] Medir abertura pela bandeja, Alt+C, busca, emojis, símbolos, captura e OCR até resultado utilizável. Separar primeira execução e 30 repetições no mesmo monitor e escala. Medir mediana, p95, pior pausa, CPU, memória privada e objetos GDI. Executar 30 minutos de cópias, imagens e abas com histórico cheio.
- [ ] Investigar pausas acima de 200 ms. Corrigir apenas gargalos demonstrados mantendo snapshots consistentes. Repetir a carga. Repetir comparações se p95 aumentar mais de 10% e 20 ms. Registrar limites se não reproduzir. Descartar métricas brutas. Executar autotestes e registrar commit local dos arquivos desta etapa.

### 2. Itens protegidos

**Files:** src/Store.cs, src/App.cs, src/QuickMenu.cs, src/BackupProtection.cs e src/Program.cs.
**Interfaces:** ClipItem.Sensitive controla persistência. ClipItem.Reveal controla somente visualização. SearchText deve excluir o segredo.

- [ ] No SelfTest, inserir marcador fictício sensível, alternar Reveal e verificar que SearchText não contém o marcador. Testar colagem explícita e expiração após nova cópia. Reabrir histórico e backup decifrado no perfil isolado e verificar ausência do marcador em dados, modelos, sincronização, temporários e logs.
- [ ] Compilar e executar --selftest. Registrar falhas. Auditar edição, transformação, duplicatas, importação CLCL e exportação. Corrigir caminhos que perdem a proteção, sem impedir colagem intencional.
- [ ] Simular gravação interrompida e corrupção DPAPI em cópias. Verificar recuperação sem sobrescrever o original. Repetir autotestes até aprovação e registrar commit local.

### 3. Atualizações assinadas

**Files:** build.ps1, src/AutomaticUpdate.cs, src/Program.cs, Clipora.iss e novo scripts/Sign-CliporaUpdate.ps1.
**Interfaces:** AutomaticUpdate.ReleaseManifest(Version version, string hash) retorna byte[]. VerifyReleaseSignature(string publicKey, Version version, string hash, byte[] signature) retorna bool.

- [ ] Testar assinatura com chave descartável. Exigir aceitação somente para versão e hash originais. Alterar versão, bytes, chave e assinatura separadamente. Confirmar que a compilação atual sem chave permite ALLOW_UNSIGNED_UPDATES e escrever teste exigindo falha no modo de distribuição.
- [ ] Exigir chave pública válida no modo de distribuição e limitar exceção sem assinatura a desenvolvimento explícito. Gerar assinatura destacada do manifesto com a rotina existente e chave privada fora do projeto. Testar a chave pública embutida, o nome do anexo esperado e a verificação antes da execução.
- [ ] Simular transição 1.0.145 para prévia com chave e desta para próxima candidata assinada. Recusar ausência de assinatura, alteração após download e versão anterior. Conferir privilégios e origem. Documentar custódia, recuperação e rotação antes de qualquer publicação. Assinatura do manifesto não substitui Authenticode.
- [ ] Executar autotestes e registrar commit local. Não criar chave definitiva nesta etapa.

### 4. Integração

**Files:** novo docs/superpowers/reports/2026-12-11-clipora-windows.md e artefatos locais ignorados em Output/.
**Interfaces:** consolidar resultados das três entregas por versão, sistema e cenário.

- [ ] Conferir inventário funcional da especificação incluindo idiomas, monitores, arquivos, modelos, preferências e colagem. Registrar evidência ou pendência para cada item.
- [ ] Compilar com chave pública de teste e executar ISCC.exe Clipora.iss em cópia isolada. Testar instalação limpa, portátil, atualização e desinstalação somente em Windows descartável.
- [ ] Registrar comparativo, riscos, correções e limitações em commit local. Não recomendar publicação com regressões confirmadas, perda de dados, exposição, falhas críticas ou testes essenciais pendentes. Entregar prévia local para validação.
