# Clipora Windows — desempenho e segurança

Proposta para revisão. Base 1.0.145, commit 1290fae. O usuário percebe lentidão intermitente que às vezes passa sozinha. O objetivo é reduzir pausas observáveis e proteger senhas, histórico, instalação e atualização. Preservar visual, atalhos, dados e compatibilidade com Windows 10 e 11. Sem migração de tecnologia, compra de certificado ou publicação nesta etapa.

## Abordagens

A intervenção essencial priorizaria falhas evidentes e deixaria pausas raras sem investigação. A avançada acrescentaria medições e revisão dos dados e pacotes, com menos cobertura de regressões. O usuário escolheu a completa, que inclui arquitetura, estresse e inventário funcional. Exige mais testes, mas permite comparar antes e depois.

## Proposta técnica

1. Usar perfil de teste isolado e dados fictícios. Comparar a base e a candidata no mesmo Windows, monitor e escala. Separar primeira abertura de 30 repetições por fluxo. Medir tempo até a primeira resposta útil, mediana, p95, pior pausa, CPU, memória privada e objetos GDI. Registrar somente métricas locais por operação, sem texto, caminhos pessoais, imagens, teclas ou títulos. Diagnóstico opcional desligado por padrão, descartado após a comparação.
2. Medir atrasos na interface e separar preparação, gravação e sincronização em App.SaveInBackground. Examinar filas, bloqueios, descarte de imagens, cache, busca, OCR e inicialização. Reproduzir por 30 minutos com cópias em sequência, histórico cheio, imagens e troca de abas. Corrigir gargalos demonstrados em mudanças isoladas. Se o sintoma não aparecer, registrar o limite e propor diagnóstico local voluntário.
3. Revisar detecção, ocultação e expiração de segredos, histórico DPAPI por usuário, arquivos temporários, logs, backup, importação CLCL e sincronização. Verificar com marcadores fictícios se segredos protegidos escapam ao persistir, pesquisar ou exportar. Simular gravação interrompida e recuperação sobre cópias descartáveis. Preservar compatibilidade e impedir perda silenciosa.
4. Revisar código, dependências, privilégios do Inno Setup, origem dos downloads, validação SHA-256, condições de exigência da assinatura do manifesto e troca do pacote antes da execução. Testar rejeição de pacotes corrompidos e versões inválidas em ambiente isolado. Documentar limites da autenticidade sem certificado. Instalação limpa, portátil, atualização e desinstalação só em ambiente descartável.
5. Mapear recursos da versão de referência e ligar cada um a um teste ou pendência. Cobrir bandeja, Alt+C, colagem, histórico de texto, imagens e arquivos, modelos, emojis, símbolos, Print Screen, OCR, preferências, idiomas, monitores e atualização. Rodar os testes internos antes e depois. Registrar ambientes indisponíveis como não validados.

## Aceite proposto

Investigar pausas acima de 200 ms na interface. Para gargalos reproduzidos, demonstrar melhora além da variação entre execuções. Repetir medições se o p95 piorar mais de 10% e 20 ms. Bloquear a recomendação de publicação se restarem regressões confirmadas, perda de dados, exposição de segredos, falhas críticas ou testes essenciais pendentes. Entregar tabela comparativa, achados por risco com evidência, correções, pendências e prévia local para validação. Instrumentação, ferramentas e ordem das correções ficam a cargo da implementação. Aprovação da proposta autoriza planejar, sem publicar.

## Decisões aprovadas

1A. Permitir revelar e colar intencionalmente itens protegidos. Excluir seu conteúdo de buscas, armazenamento, backup, exportação e sincronização, inclusive quando revelados.
2B. Adotar gradualmente assinatura própria do manifesto de atualização. Não exigir certificado comercial. Manter a primeira distribuição compatível com a base instalada e testar a transição localmente. Publicação separada da validação.
