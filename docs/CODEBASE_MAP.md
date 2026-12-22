---
last_mapped: 2026-12-07T23:38:15Z
---

# Mapa do código: Clipora

> Gerado pelo Cartographer. Último mapeamento: 2026-12-07T23:38:15Z.
> Cobre o código-fonte. Ficam de fora a cache do graphify e os dados (`*.tsv`, atlas de emojis, fixtures binárias).
> Os números de linha são aproximados.

App C# WinForms sobre .NET Framework 4.8, compilado com `csc.exe` (C# 5). Verificação: `Clipora.exe --selftest`. Dados em `%APPDATA%\Clipora`; instância única pelo mutex `Clipora_SingleInstance`.

## Visão geral

```mermaid
graph TB
        Prog[Program.cs<br/>Main / --selftest / --preview / --apply-update]
        App[App.cs<br/>bandeja, atalhos, área de transferência, timers]
        Popup[PopupForm*<br/>janela completa]
        Quick[QuickMenu*<br/>menu Alt+C]
        Snip[Snip*<br/>captura Print Screen]
        Sett[SettingsForm*<br/>configurações]
        Store1[Store.cs<br/>modelo + persistência]
        Theme[Theme / Workspace / Visual<br/>paleta, vidro, DPI]
        Native[Native.cs / Expander.cs<br/>P/Invoke, hooks]
        Upd[Updater / AutomaticUpdate]
        Prog --> App
        App --> Popup & Quick & Snip & Sett & Upd
        Popup --> Sett
        App --> Store1 & Native
        Popup & Quick & Sett --> Theme
    Data[(%APPDATA%\Clipora<br/>config.ini, historico.dat,<br/>imagens\, modelos.dat)]
    Store1 <--> Data
```

## Estrutura de pastas

```
E:\Programas\Clipora
├── src\                     código C# (~50 arquivos, namespace ClclModerno)
├── build.ps1                compila src\*.cs com csc.exe + recursos embutidos
├── Clipora.iss              instalador Inno Setup 6 (gerar-instalador.cmd)
├── emoji_atlas.png, *.tsv, *.tsv.gz   recursos embutidos (emojis, símbolos, notas de versão)
├── CHANGELOG.txt, LEIAME.txt, README.md, AGENTS.md
├── design-system\clipora\MASTER.md   design system (modelo web; o código segue o Theme.cs)
└── docs\                    assinatura de atualizações, imagens, licença CLDR, este mapa
```

## Guia dos módulos

### Entrada e ciclo de vida
**Arquivos:** `Program.cs` (1438 linhas) e `App.cs` (1433 linhas).

**`Program.Main`**, decidido pelos argumentos:
- `--preview <dir>`: gera PNGs de todas as telas com dados falsos.
- `--selftest`: cerca de 100 asserções; sai com 0 ou 1.
- `--apply-update`: só para o auxiliar `Update.exe`.
- Sem argumento:
  1. pega o mutex `Clipora_SingleInstance`;
  2. liga o DPI PerMonitorV2;
  3. roda `Theme.Init()`;
  4. instala os ganchos de exceção, que gravam no `CrashLog`;
  5. roda `Application.Run(new App())`.

**`App : ApplicationContext`**, o orquestrador.
- **Partida:** `Store.Load`, `ApplyLook`, ícone gerado pelo tema, `PopupForm`, `WatchForeground`, `MessageWindow`, `AddClipboardFormatListener`, `SnipService`, `QuickMenu`, `RegisterHotkey`, `Expander`, `PullSync`, `ApplyStartup`, timers e avisos na bandeja.
- **IDs dos atalhos:**

  | Função | ID |
  |---|---|
  | Abrir (Alt+C) | `0xC1C1` |
  | Colar sem formatação | `0xC1C3` |
  | Item anterior | `0xC1C4` |
  | Captura | `0xC1C5` |
  | Janela completa | `0xC1C6` |
  | Modelos | `0xD000` em diante |

- **Print Screen:** usa um gancho de teclado (`KeyboardShortcutOverride`) e desliga temporariamente o `PrintScreenKeyForSnippingEnabled` do Windows no registro. O valor é restaurado ao sair.
- **Timers:**

  | Timer | Intervalo |
  |---|---|
  | Gravação (debounce) | 1,5 s |
  | Segredos | 15 s |
  | Sincronização | 60 s |
  | Atualização | 60 s, com consulta a cada 6 h |

### Dados e persistência
**Arquivos:** `Store.cs` (1594 linhas), `BackupProtection.cs`, `ClclDat.cs`, `CrashLog.cs`.

**Tipos:** `ClipItem`, `Template`, `Settings`, `Store` e `ThumbQueue`. As chaves de deduplicação são:
- texto: `0:` mais o texto normalizado;
- arquivos: `2:` mais os caminhos ordenados;
- imagens: `I:len:sha256b64`.

**Gravação segura:** todo arquivo passa por `SafeWrite`, que grava um `.tmp` e depois faz `File.Replace` ou `MoveFileEx`, com cerca de 3 s de novas tentativas se um antivírus ou o OneDrive estiver segurando o arquivo.

**Proteções do histórico:**
- Histórico ilegível vai para a quarentena `historico-danificado-*.dat`.
- Se uma imagem falha ao carregar, `HistoryReadFailed` bloqueia a gravação.
- Imagens órfãs não são apagadas enquanto existir algum arquivo de quarentena.

**Backup `.clipora`:** XML (versão 5) com a config e os modelos, sem o histórico. Pode ser cifrado com senha: PBKDF2-SHA256 (600k iterações), AES-256-CBC e HMAC-SHA256.

### Interface
| Arquivo | Papel |
|---|---|
| `PopupForm.cs` (+ `.Actions`, `.Chrome`, `.Menus`) | Janela completa. Cartões sobre vidro: `WorkspaceSidebar` à esquerda, `PopupHeader` no topo, lista e `PreviewPane` com `SplitterBar`, `StatusStrip` embaixo. Abas: Histórico 0, Modelos 1, Emojis 2, Símbolos 3. Mostra as configurações embutidas (`ShowEmbedded`). |
| `QuickMenu.cs`, `QuickMenu.Chrome.cs` | Menu Alt+C, feito com `ContextMenuStrip` (`DarkMenu`). Abre a partir de um `MenuHost` invisível de 1×1 px, para pegar o foco sobre qualquer programa. Submenus de modelos e emojis são carregados preguiçosamente. |
| `Theme.cs` | Paleta (predefinições 2 = escuro, 3 = claro, 0 = seguir o sistema), destaque, fontes em px, `S()`/`Sf()` para DPI, desenho de vidro e acrílico, `Text1`, ícones vetoriais. |
| `Workspace.cs` | `WStyle` (fontes e cores de design), `WIcons`, `WorkspaceSidebar`, `CardHeading`, `StatusStrip`. |
| `Controls.cs`, `Controls.Inputs.cs` | Controles pintados: `ItemList` (lista virtual, multisseleção, arrastar, acessibilidade), `ToggleSwitch`, `HotkeyBox`, `Segmented`, `PresetPicker`, `SwatchPicker`, `FilterChips`, `ThemedScrollHost`. |
| `SettingsForm*.cs` | 7 páginas: Geral, Aparência, Menu rápido, Histórico e privacidade, Modelos e pastas, Captura, Sobre. Usa `Row`/`Block`/`SettingsColumns`/`AttachFlow` para o layout e verifica mudanças comparando o texto do `config.ini` a cada 400 ms. |
| `Emoji.cs`, `EmojiPanel.cs`, `Symbols.cs` | Catálogo (`emoji_pt.tsv` + atlas), busca bilíngue, `EmojiGrid`, `EmojiCategoryBar`, `VariantPicker`. O `EmojiPanel` é o seletor do menu Alt+C. |
| `Snip.cs`, `SnipShared.cs`, `Ocr.cs` | Sobreposição de captura (seleção, 10 ferramentas de anotação, conta-gotas, OCR, fixar). O OCR usa o WinRT por reflexão. |
| `Visual.cs` | `Acrylic` (desfoque), `Fill.Bg` (fundo de vidro), `GlassSurface`, `Anim`. |
| `DarkForm.cs`, `*Dialog.cs` | Janelas modais temáticas (confirmar, perguntar, editar, editor de modelo, cor RGB, changelog). |

### Sistema
- **`Native.cs`:** P/Invoke (clipboard, `SendInput`, `ForceForeground`, DWM).
- **`Expander.cs`:** ganchos de baixo nível numa thread STA própria, abreviações, `Toast`, `ClickOutsideHook`.
- **`AutomaticUpdate.cs` e `Updater.cs`:** atualização pelo GitHub `cwbffm/clipora`. O manifesto é assinado com RSA quando a chave está embutida; senão, vale só o SHA-256 (`ALLOW_UNSIGNED_UPDATES`). Um auxiliar `Update.exe` instala em silêncio com o Inno Setup.
- **`AppIconSync.cs`:** mantém os ícones dos atalhos e o AUMID das notificações com as cores do tema.
- **`I18n.cs`:** 10 idiomas. A chave é o próprio texto em pt-BR, e cada string tem uma linha `A(...)` com todas as traduções.

## Fluxos de dados

### Captura da área de transferência
```mermaid
sequenceDiagram
    participant Win as Windows
    participant MW as Janela de mensagens
    participant Cap as Captura (App.cs)
    participant H as Histórico
    participant Disk as historico.dat
    Win->>MW: WM_CLIPBOARDUPDATE
    MW->>Cap: OnClipboardUpdate
    Cap->>Cap: pausado? restaurando? cópia própria (2 s)?
    Cap->>Win: ler (até 5 tentativas, 45 ms)
    Cap->>Cap: ignorar Exclude/CanIncludeInClipboardHistory=0 e apps ignorados
    Cap->>Cap: limpar links, detectar segredo (expira em N min), acumular
    Cap->>H: adicionar item (dedup move para o topo)
    Cap-->>Disk: agendar gravação (1,5 s, DPAPI, sem segredos)
```

### Colar (clique no item ou no emoji)
```mermaid
sequenceDiagram
    participant UI
    participant Back as Backend
    participant CB as Área de transferência
    participant Alvo as Último programa externo
    UI->>Back: colar item, emoji ou modelo
    Back->>Back: mover para o topo, recentes, agendar gravação
    Back->>CB: escrever (marcado como cópia própria)
    alt colar automaticamente ligado
        Back->>UI: esconder janela
        Back->>Alvo: ForceForeground, 90 ms, SendInput Ctrl+V
        Back->>Alvo: setas ← para {cursor}
    else
        Back->>UI: aviso "Copiado ✓"
    end
```

### Configurações
1. Ao abrir, a tela tira uma cópia dos valores. A prévia de tema, destaque e idioma é aplicada ao vivo.
2. O **Salvar** só fica ativo quando algo mudou.
3. Ao salvar, o app compara o atalho principal com os outros atalhos e com os dos modelos. Se houver conflito, mostra um aviso e não grava.
4. O **Cancelar** desfaz o tema e o idioma.
5. Sair por Voltar, pela barra lateral ou trocando de aba **salva** quando há mudanças, como no app Configurações do Windows.
6. **Limpar histórico** só é executado depois do Salvar.

## Convenções
- **Idioma:** textos, comentários e nomes de testes em português. A chave do i18n é o próprio texto em pt-BR.
- **C#:**
  - Tudo é `internal` no namespace `ClclModerno`, em sintaxe de C# 5 e com CRLF (`.gitattributes`).
  - Medidas passam por `Theme.S()`.
  - Os controles são pintados à mão, com `PaintedControl`, `Fill.Bg` e `Theme.Text1`.
  - O papel de um controle nativo no tema vai na propriedade `Tag` (`"sub"`, `"faint"`, `"glass"`, `"opaque"`…).

## Armadilhas
- **Cópias do próprio app:** a captura ignora o que o app escreve por 2 s, comparando a chave do item. Escritas temporárias e de teste usam `CanIncludeInClipboardHistory=0`. Sem isso, o histórico entra em laço.
- **Gancho lento:** um gancho de baixo nível lento trava a digitação no sistema inteiro, e o Windows pode removê-lo sem avisar.
- **DPAPI:** os dados só abrem na mesma conta do Windows. Imagens sem o cabeçalho `MCLE` são recusadas.
- **Selftest:** acessa campos privados por reflexão (`_ok`, `_acrylic`, `_presets`, `_dirtyWatch`…). Renomeá-los quebra o selftest.
- **Medição de texto:** o GDI desenha 13,5 px como 14 px. O `TextRenderer` soma `2·floor(0,22·px+1)` de margem. Medir e desenhar com flags diferentes gera reticências indevidas.
- **Atalhos ao editar:** enquanto um `HotkeyBox` está focado, o app suspende todos os atalhos globais (`HotkeyBox.EditingChanged`).

## Navegação: o que mexer para…
| Tarefa | Onde mexer |
|---|---|
| Nova configuração | campo em `Settings` + `LoadSettings`/`SettingsText` (`Store.cs`), controle em `SettingsForm.<Página>.cs`, `Apply()` em `SettingsForm.cs` |
| Novo atalho global | IDs e `RegisterHotkey` em `App.cs` |
| Novo tipo de item ou filtro | `ClipTypes.cs` |
| Nova transformação "Colar como" | `Transforms.cs` |
| Mudar formato de arquivo | `Store.cs` + migração + selftest |
| Texto novo na interface | linha `A(...)` em `I18n.cs` (10 idiomas) |
| Cores e tema | `Theme.cs` (`Presets`, `Apply`) |
