# Clipora

Gerenciador de área de transferência moderno + captura de tela com anotações e **OCR 100% offline** para **Windows 10 e 11** (.NET Framework 4.8, zero dependências externas, sem telemetria).

## Baixar para Windows

[Baixar o instalador do Clipora 1.0.3](https://github.com/cwbffm/clipora/releases/download/v1.0.3/Clipora-1.0.3-Setup.exe) · [Notas da versão](https://github.com/cwbffm/clipora/releases/tag/v1.0.3)

O assistente permite escolher entre instalação no Windows e modo portátil. Após abrir o Clipora, pressione **Alt+C** para acessar o histórico ou **Print Screen** para iniciar uma captura.

## Recursos Principais
- **Área de transferência ágil:** menu rápido configurável (padrão `Alt+C`), janela completa com cards ricos, busca instantânea, modelos em pastas com variáveis (`{data}`, `{hora}`, `{area}`, `{cursor}`), abreviações automáticas e 30 transformações de texto.
- **Captura de tela + OCR 100% offline:** seleção livre ou de janela, 10 ferramentas de anotação, conta-gotas, fixação na tela e extração de texto (OCR) nativa do Windows.
- **Emojis & Símbolos:** 3.786 emojis com tons de pele em 1 clique, favoritos `★`, 13 categorias de símbolos e busca em português e inglês.
- **4 temas padronizados + cor RGB:** Verde Menta, Cinza Fosco, Preto e Branco, aplicados em todas as janelas, menus e barras de rolagem.
- **10 idiomas + Automático:** Português (Brasil), Português (Portugal), English, Español, Français, Deutsch, Italiano, 中文 (简体), 日本語 e Русский.
- **Privacidade, Backup & Atualização:** histórico criptografado localmente (DPAPI), detecção de senhas/tokens/OTPs, backup completo em arquivo único (`.clipora`), modo portátil (`portable.flag`) e botão manual *Verificar atualizações* em **Configurações › Sobre**.

## Clipora em uso

As imagens abaixo mostram a interface com dados fictícios.

### Salvamento automático do histórico

Os itens copiados ficam disponíveis no histórico para reutilização.

![Janela do Clipora com exemplos no histórico](docs/imagens/salvamento-automatico.png)

### Configurações do Alt+C

Ajuste a quantidade de itens exibidos no menu rápido.

![Configurações de exibição do menu rápido](docs/imagens/configuracoes-alt-c.png)

### Emojis e símbolos

Busque emojis, reutilize os recentes e escolha um tom de pele na lateral.

![Seletor de emojis com busca, recentes e tons de pele](docs/imagens/emojis.png)

### Menu do Print Screen

Selecione uma área da tela para abrir a barra de captura e usar as ferramentas de anotação.

![Barra de ferramentas de captura do Clipora sobre uma tela de exemplo](docs/imagens/print-screen.png)

## Compilação Local (Windows)
```powershell
.\build.ps1
.\Clipora.exe --selftest
```
Para gerar o instalador universal (Inno Setup 6):
```powershell
ISCC.exe Clipora.iss
```

## Créditos

- Arte dos emojis no atlas adaptada de [Twemoji](https://github.com/twitter/twemoji), de Twitter, Inc. e colaboradores, sob [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
- Nomes de emojis derivados de [Emojibase](https://github.com/milesj/emojibase), sob licença MIT.

## Licença
Distribuído sob a licença [MIT](LICENSE).
