# Clipora 1.0.146 — prévia local de 14/12/2026

Base 1290fae e candidata bdaf7f6. Desktop privado, 1920 × 1080, 96 DPI, histórico fictício. Primeira abertura separada de 30 repetições. Abaixo, tempos em ms, memória privada em bytes, CPU acumulada em ms, pico GDI em objetos.

## Base
mode=private_desktop
dpi=96 width=1920 height=1080
start private_bytes=29982720 gdi=50 cpu_ms=406
worst_message_delay_ms=247 warm_message_delay_ms=69
end private_bytes=87199744 gdi=94 cpu_ms=8046
elapsed_ms=6872 peak_private_bytes=91541504 peak_gdi=94 cycles=31
popup_show first_ms=271 n=30 median_ms=38 p95_ms=55 max_ms=78
search first_ms=53 n=30 median_ms=14 p95_ms=19 max_ms=21
ocr first_ms=77 n=30 median_ms=24 p95_ms=34 max_ms=38
prepare first_ms=1 n=30 median_ms=0 p95_ms=3 max_ms=4
history_write first_ms=76 n=30 median_ms=12,5 p95_ms=18 max_ms=19
templates_sync first_ms=5 n=30 median_ms=8 p95_ms=12 max_ms=18
emoji first_ms=84 n=30 median_ms=41 p95_ms=54 max_ms=63
symbols first_ms=67 n=30 median_ms=26 p95_ms=37 max_ms=40
quick_show first_ms=231 n=30 median_ms=29,5 p95_ms=45 max_ms=52
overlay_show first_ms=25 n=30 median_ms=7 p95_ms=11 max_ms=25
## Candidata
mode=private_desktop
dpi=96 width=1920 height=1080
start private_bytes=30179328 gdi=50 cpu_ms=390
worst_message_delay_ms=219 warm_message_delay_ms=44
end private_bytes=85446656 gdi=93 cpu_ms=7312
elapsed_ms=6261 peak_private_bytes=91578368 peak_gdi=94 cycles=31
popup_show first_ms=243 n=30 median_ms=36 p95_ms=41 max_ms=57
search first_ms=56 n=30 median_ms=13 p95_ms=16 max_ms=19
ocr first_ms=65 n=30 median_ms=22 p95_ms=29 max_ms=29
prepare first_ms=1 n=30 median_ms=0 p95_ms=4 max_ms=4
history_write first_ms=73 n=30 median_ms=12 p95_ms=14 max_ms=14
emoji first_ms=75 n=30 median_ms=39 p95_ms=42 max_ms=43
templates_sync first_ms=8 n=30 median_ms=8 p95_ms=9 max_ms=20
symbols first_ms=37 n=30 median_ms=25,5 p95_ms=30 max_ms=46
quick_show first_ms=201 n=30 median_ms=28 p95_ms=34 max_ms=41
overlay_show first_ms=22 n=30 median_ms=6 p95_ms=8 max_ms=8

## Interpretação

Uma comparação não demonstra ganho causal. A primeira abertura inclui inicialização e JIT, sem todo o pré-carregamento da bandeja. Estresse intermediário concorrente de 1801 s com 500 itens, 5821 ciclos, 5818 sincronizações sem falha e reabertura correta. Pausa máxima 1055 ms sem causa isolada. Um ensaio anterior falhou na sincronização. Corrigidos bloqueios e conflitos. TestSync passou após ajuste de reinício com data inalterada. Não repetimos 30 minutos após esse último ajuste. A conferência antes da troca do XML não garante exclusão mútua entre computadores.

203 autotestes aprovados. Cobertura sintética de privacidade, expiração, desfazer, restauração, histórico, modelos, idiomas, backup e configurações. Simulação de atualização e rejeição de adulterações passou. Windows Sandbox sem rede confirmou instalação 1.0.145, atualização 1.0.146 com marcador preservado, portátil, desinstalação e instalação limpa. Revisões independentes concluídas. O executável no ZIP tem o mesmo SHA-256 do binário testado.

Usar ZIP portátil em pasta inédita com a versão estável encerrada. Instalador compartilha identificação com a versão estável. Chave de teste descartada, assinatura do manifesto sem Authenticode. Recompilar com chave definitiva antes da distribuição. Não publicar. Pendentes validação física de bandeja, teclado, colagem concorrente, Print Screen, múltiplos monitores, nuvem real e matriz Windows 10/11. Lentidão intermitente ainda em investigação.
