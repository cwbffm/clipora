<p align="center">
  <img src="docs/imagens/clipora.png" width="108" height="108" alt="Ícone do Clipora">
</p>

<h1 align="center">Clipora</h1>

<p align="center">
  <strong>Copie uma vez. Reutilize quando quiser.</strong><br>
  Histórico da área de transferência, capturas de tela com anotações e OCR offline para Windows 10 e 11.
</p>

<p align="center">
  <a href="https://github.com/cwbffm/clipora/releases/latest"><img alt="Última versão" src="https://img.shields.io/github/v/release/cwbffm/clipora?label=vers%C3%A3o&amp;color=7957ff&amp;style=flat-square"></a>
  <a href="https://github.com/cwbffm/clipora/releases"><img alt="Downloads no GitHub" src="https://img.shields.io/github/downloads/cwbffm/clipora/total?color=38a8ed&amp;style=flat-square"></a>
  <img alt="OCR offline" src="https://img.shields.io/badge/OCR-offline-22a767?style=flat-square">
  <a href="LICENSE"><img alt="Licença MIT" src="https://img.shields.io/badge/licen%C3%A7a-MIT-24b89a?style=flat-square"></a>
  <img alt="Windows 10 e 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078d4?style=flat-square">
</p>

<p align="center">
  <strong><a href="https://github.com/cwbffm/clipora/releases/latest">⬇️ Baixar para Windows</a></strong> ·
  <a href="#instalação">Instalação</a> ·
  <a href="#recursos-principais">Recursos</a> ·
  <a href="#clipora-em-uso">Ver imagens</a> ·
  <a href="https://github.com/cwbffm/clipora/releases">Notas das versões</a> ·
  <a href="https://github.com/cwbffm/clipora/issues">Relatar problema</a>
</p>

## Instalação

Na [versão mais recente](https://github.com/cwbffm/clipora/releases/latest), baixe e execute o instalador cujo nome termina em **-Setup.exe**. O aplicativo requer o .NET Framework 4.8.

O assistente permite escolher entre instalação no Windows e modo portátil. Após abrir o Clipora, pressione **Alt+C** para acessar o histórico ou **Print Screen** para iniciar uma captura.

## Recursos Principais
- **Área de transferência ágil:** menu rápido configurável (padrão `Alt+C`), janela completa com cards ricos, busca instantânea, modelos em pastas com variáveis (`{data}`, `{hora}`, `{area}`, `{cursor}`), abreviações automáticas e 30 transformações de texto.
- **Captura de tela + OCR 100% offline:** seleção livre ou de janela, 10 ferramentas de anotação, conta-gotas, fixação na tela e extração de texto (OCR) nativa do Windows.
- **Emojis & Símbolos:** 3.786 emojis com tons de pele em 1 clique, favoritos `★`, 30 categorias de símbolos e busca de emojis pelo nome no idioma da interface.
- **Aparência:** modos Claro, Escuro e Seguir o sistema, destaque do Windows ou RGB e materiais de vidro.
- **10 idiomas + Automático:** Português (Brasil), Português (Portugal), English, Español, Français, Deutsch, Italiano, 中文 (简体), 日本語 e Русский.
- **Privacidade, Backup & Atualização:** histórico criptografado localmente (DPAPI), detecção de senhas/tokens/OTPs, backup completo em arquivo único (`.clipora`), modo portátil (`portable.flag`) e botão manual *Verificar atualizações* em **Configurações › Sobre**.

## Clipora em uso

As imagens foram geradas pela interface do próprio Clipora, com dados fictícios.

### Salvamento automático do histórico

Os itens copiados ficam disponíveis no histórico para reutilização.

![Janela do Clipora com exemplos no histórico](docs/imagens/salvamento-automatico.png)

### Menu rápido (Alt+C)

O menu abre com busca, itens numerados do histórico e acesso a Modelos, Emojis e símbolos.

![Menu Alt+C aberto com itens fictícios do histórico](docs/imagens/alt-c.png)

### Configurações do Alt+C

Ajuste a quantidade de itens exibidos no menu rápido.

![Página Menu rápido nas configurações do Clipora](docs/imagens/configuracoes-alt-c.png)

### Emojis e símbolos

Busque emojis, reutilize os recentes e escolha um tom de pele na lateral.

![Aba Emojis do Clipora com categorias, recentes, prévia e tons de pele](docs/imagens/emojis.png)

### Menu do Print Screen

Selecione uma área da tela para abrir a barra de captura e usar as ferramentas de anotação.

![Barra de ferramentas de captura do Clipora sobre uma tela de exemplo](docs/imagens/print-screen.png)

## Recuperação após migrar o histórico

Na primeira migração de um histórico v1, o Clipora guarda `historico-v1.backup` na pasta de dados. A cópia é protegida pela conta do Windows e contém o histórico anterior à migração.

Para voltar a uma versão que só lê v1, feche o Clipora pela bandeja e guarde uma cópia de toda a pasta de dados, inclusive `historico.dat` e `imagens`. Em seguida, copie `historico-v1.backup` sobre `historico.dat`. Abra a versão anterior com a mesma conta do Windows. Esse procedimento recupera o estado anterior à migração. Itens copiados depois dela continuam na cópia da pasta v2.
