# Medir o Clipora no Windows

Execute o mesmo script para a base e a candidata, com a mesma configuração de monitor e escala. Use um checkout confiável em `-Source`. O script compila e executa os fontes indicados com um ponto de entrada exclusivo para o ensaio.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Measure-Clipora.ps1 -Source . -Iterations 30
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Measure-Clipora.ps1 -Source . -Windows -Iterations 30
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Measure-Clipora.ps1 -Source . -Windows -StressSeconds 1800
```

- **Microteste padrão.** Renderiza controles ocultos com `DrawToBitmap`. Serve para investigar custos internos. Compare somente resultados do mesmo modo.
- **Janelas com `-Windows`.** Uma thread STA abre as janelas em uma área de trabalho privada do Windows. O teste falha se não conseguir isolá-la. Mede `ShowAt` até a lista visível, preenchida e atualizada, incluindo o carregamento diferido, `QuickMenu.Show` até o menu apresentar itens e a abertura da sobreposição com um quadro sintético. A busca confere o resultado e os catálogos aguardam uma seleção. O OCR executa em segundo plano enquanto a interface processa mensagens. A duração inclui o reconhecimento do texto de teste.
- **Estresse.** Cada ciclo insere cinco textos e uma imagem em um histórico de 500 itens, solicita `SaveInBackground` e alterna abas. A submissão de cada lote é direta, sem esperar o intervalo normal de inatividade. A fila de produção trata a escrita concorrente e o reagendamento. Ao final, o ensaio espera a fila com a interface ativa e reabre o perfil para verificar o tamanho e a última cópia de texto. Nas execuções sem estresse, a preparação e a escrita dos snapshots continuam como microtestes separados.
- **Leitura.** `first_ms` separa o primeiro ciclo dos demais. `worst_message_delay_ms` inclui o primeiro ciclo, e `warm_message_delay_ms` considera apenas os ciclos seguintes. São atrasos de um temporizador de 25 ms, sujeitos à granularidade do Windows. CPU é tempo acumulado do processo. Picos de memória e GDI são amostras por ciclo. O perfil e o executável temporários são descartados ao terminar normalmente.

O executável de teste compila uma cópia temporária de App como classe parcial para acessar a fila sem inicializar a bandeja e omite a simulação de tecla do menu rápido. A medição não inclui inicialização do processo, clique na bandeja, despacho de Alt+C ou Print Screen, área de transferência real, leitura de pixels do monitor, fundo acrílico, apresentação pelo compositor nem interação física. Essas etapas exigem validação adicional em ambiente descartável.

Para validar a sincronização, execute `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Measure-Clipora.ps1 -TestSync`. O ensaio usa modelos fictícios, mantém um bloqueio exclusivo por 180 ms e depois por toda a janela de novas tentativas. Verifica o aviso de falha, o XML anterior, a limpeza dos temporários, a recuperação e a preservação da mesclagem antes da próxima gravação. O estresse também conta tentativas e falhas de sincronização na cópia temporária do aplicativo. Um retorno zero com a pasta configurada ou uma exceção reprovam a execução.

O teste de sincronização também altera a abreviação antes da publicação, modifica o XML durante o bloqueio sem mudar sua data, reabre o perfil após conflito e verifica XML inválido e exclusão remota. Em caso de falha, `modelos.sync-pendente` guarda apenas o resumo SHA-256 da última versão conhecida ou fica vazio. A próxima leitura válida mescla as versões divergentes e a publicação bem-sucedida remove o marcador. A comparação ocorre antes de cada substituição. Outro processo ainda pode trocar o arquivo entre a última verificação e a substituição, e serviços de nuvem podem gerar conflitos após a gravação local.
