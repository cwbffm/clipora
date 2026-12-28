using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Linq;

[assembly: AssemblyTitle("Clipora")]
[assembly: AssemblyProduct("Clipora")]
[assembly: AssemblyCompany("Clipora")]
[assembly: AssemblyCopyright("Copyright © 2026 Clipora")]
[assembly: AssemblyDescription("Clipora · Gerenciador de área de transferência e captura de tela")]
[assembly: AssemblyVersion("1.0.157.0")]
[assembly: AssemblyFileVersion("1.0.157.0")]
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace ClclModerno
{
    internal static class Program
    {
        static void TestProtectedHistory(string dir, Action<string, bool> check)
        {
            const string marker = "privatecanary146";
            var store = new Store(dir);
            var secret = new ClipItem { Text = marker, Sensitive = true, Expires = DateTime.Now.AddMinutes(2) };
            store.Add(new ClipItem { Text = marker, Pinned = true });
            store.Add(secret);
            check("Duplicata no topo recebe proteção e perde fixação", store.History[0].Sensitive && !store.History[0].Pinned);
            var normal = new ClipItem { Text = "public-control" };
            store.Add(normal);
            store.Add(new ClipItem { Text = marker });
            var current = store.History[0];
            check("Recópia fora do topo mantém proteção e validade", current.Sensitive && current.Expires == secret.Expires);
            current.Reveal = true;
            check("Revelar não indexa conteúdo", current.Preview.Contains(marker) && !current.SearchText.Contains(marker));
            current.Reveal = false;
            check("Ocultar remove prévia e mantém busca protegida", !current.Preview.Contains(marker) && !current.SearchText.Contains(marker));
            var pair = new[] { current, normal };
            check("Prévia múltipla oculta segredo", !store.Join(pair, true).Contains(marker));
            Image owned;
            check("Colagem explícita simples e múltipla mantém conteúdo", App.DataFor(current, out owned).GetText() == marker && store.Join(pair).Contains(marker));
            current.Reveal = true;
            var recopy = new ClipItem { Text = marker };
            store.ProtectText(recopy, "editor");
            check("Acumular reconhece recópia de outra origem", recopy.Sensitive && recopy.Expires == current.Expires);
            var edited = new ClipItem { Text = "control", Pinned = true };
            edited.SetText(marker);
            store.ProtectText(edited, "editor");
            check("Edição para texto protegido remove fixação", edited.Sensitive && !edited.Pinned && !edited.SearchText.Contains(marker));
            store.Settings.SyncFolder = Path.Combine(dir, "sync");
            Directory.CreateDirectory(store.Settings.SyncFolder);
            store.Templates.Add(new Template { Name = "control", Text = normal.Text });
            store.SaveTemplates();
            store.ExportTemplates(Path.Combine(dir, "export.xml"));
            var backup = Path.Combine(dir, "test.clipora");
            store.ExportBackup(backup, "test-only-passphrase");
            string xml = Store.ReadBackup(backup, "test-only-passphrase").OuterXml;
            check("Backup decifrado e sincronização sem segredo", xml.Contains(normal.Text) && !xml.Contains(marker)
                && File.ReadAllText(store.SyncFile).Contains(normal.Text) && Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                    .All(path => !System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(marker)));
            store.PrepareHistorySave()();
            var manifest = Path.Combine(dir, "historico.dat");
            var original = File.ReadAllBytes(manifest);
            File.WriteAllBytes(manifest + ".interrupted.tmp", original.Take(8).ToArray());
            var reopened = new Store(dir);
            reopened.Load();
            check("Histórico recupera última gravação íntegra sem segredo revelado", reopened.History.Count == 1
                && reopened.History[0].Text == normal.Text && File.ReadAllBytes(manifest).SequenceEqual(original));
            original[original.Length - 1] ^= 1;
            File.WriteAllBytes(manifest, original);
            var damaged = new Store(dir);
            CrashLog.BeginSession(dir);
            try
            {
                CrashLog.Muted = false;
                damaged.Load();
            }
            finally { CrashLog.Muted = true; CrashLog.EndSession(); }
            check("Falha gera log isolado sem conteúdo protegido", File.ReadAllText(Path.Combine(dir, "erros.log")).Contains("LoadHistory")
                && Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Where(p => p.EndsWith(".tmp") || p.EndsWith(".log"))
                    .All(p => !System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(p)).Contains(marker)));
            damaged.PrepareHistorySave()();
            check("DPAPI corrompida preserva bytes em quarentena", damaged.HistoryQuarantine != null
                && File.ReadAllBytes(damaged.HistoryQuarantine).SequenceEqual(original));
            current.Expires = DateTime.Now.AddSeconds(-1);
            var snapshot = new App.ProtectedCopy(76, current);
            var expired = store.ExpireSecrets();
            check("Expiração respeita cópia diferente até com espaço adicional", expired.Contains(current) && snapshot.Due(76, marker, DateTime.Now)
                && !snapshot.Due(76, marker + " ", DateTime.Now) && !snapshot.Due(76, normal.Text, DateTime.Now));
            store.History.Clear();
            var earlier = DateTime.Now.AddMinutes(1);
            var otp = new ClipItem { Text = "123456" };
            store.ProtectText(otp, "Excel");
            store.Add(otp);
            store.History.Remove(otp);
            var undo = new List<KeyValuePair<int, ClipItem>> { new KeyValuePair<int, ClipItem>(0, otp) };
            store.ProtectedItem += item => PopupForm.ProtectUndoBatch(undo, item);
            var fromBrowser = new ClipItem { Text = otp.Text };
            store.ProtectText(fromBrowser, "Chrome");
            store.Add(fromBrowser);
            check("Desfazer atualiza duplicata excluída antes da classificação", otp.Sensitive && otp.Expires == fromBrowser.Expires);
            PopupForm.ExpireUndoBatch(undo, fromBrowser.Expires);
            check("Desfazer não restaura o código vencido", undo.Count == 0);
            fromBrowser.Expires = earlier;
            check("Restauração temporária respeita prazo e sequência", App.CanRestore(44, 44, fromBrowser, earlier.AddSeconds(-1))
                && !App.CanRestore(44, 45, fromBrowser, earlier.AddSeconds(-1)) && !App.CanRestore(44, 44, fromBrowser, earlier));
            var parts = new[] { secret, normal, fromBrowser };
            var combined = ClipItem.DerivedText(store.Join(parts), parts);
            var transformed = ClipItem.DerivedText(marker.ToUpperInvariant(), new[] { secret });
            check("Seleção múltipla vence no primeiro prazo", combined.Sensitive && combined.Expires == earlier
                && combined.CanCopy(earlier.AddSeconds(-1)) && !combined.CanCopy(earlier));
            check("Transformação mantém validade", transformed.Sensitive && transformed.Expires == secret.Expires);
            var tracked = new App.ProtectedCopy(77, fromBrowser);
            store.History.Remove(fromBrowser);
            check("Cópia excluída ainda expira", tracked.Due(77, otp.Text, earlier) && !tracked.Due(77, otp.Text, earlier.AddSeconds(-1)));
            check("Cópia posterior não é apagada", !tracked.Due(78, otp.Text, earlier) && !tracked.Due(77, otp.Text + " ", earlier));
            check("Seleção e transformação expiram pelo conteúdo efetivamente copiado",
                new App.ProtectedCopy(80, combined).Due(80, combined.Text, earlier)
                && new App.ProtectedCopy(81, transformed).Due(81, transformed.Text, secret.Expires));
            store.History.Add(new ClipItem { Text = marker, Pinned = true });
            store.History.Add(new ClipItem { Text = marker });
            store.Add(secret);
            check("Proteção alcança todas as duplicatas após edições", store.History.All(h => h.Sensitive && !h.Pinned));
            store.History.Insert(0, new ClipItem { Text = marker, Pinned = true });
            store.RemoveDuplicates();
            check("Deduplicação manual mantém proteção", store.History.Count == 1 && store.History[0].Sensitive && !store.History[0].Pinned);
        }

        static int SelfTest()
        {
            CrashLog.Muted = true;
            int passed = 0, failed = 0;
            Action<string, bool> check = (name, ok) =>
            {
                if (ok) { passed++; Console.WriteLine("[OK] " + name); }
                else { failed++; Console.WriteLine("[FAIL] " + name); }
            };
            Func<string, string, string> tx = (n, input) => Transforms.All.First(t => t.Key == n).Value(input);

            var fullHd = new Rectangle(-1920, 0, 1920, 1040);
            var largeWindow = new Rectangle(-500, 720, 2560, 1440);
            check("Launcher cabe no Full HD com origem negativa", PopupForm.FitWithinWorkingArea(fullHd, largeWindow, new Size(600, 420)) == fullHd);
            var smallArea = new Rectangle(100, 100, 480, 360);
            check("Launcher respeita área menor que o mínimo", PopupForm.FitWithinWorkingArea(smallArea, largeWindow, new Size(600, 420)) == smallArea);
            var userBounds = new Rectangle(2100, 110, 1170, 800);
            check("Launcher preserva tamanho e posição válidos", PopupForm.FitWithinWorkingArea(new Rectangle(1920, 0, 2560, 1400), userBounds, new Size(600, 420)) == userBounds);

            // Transforms
            check("CleanUrl utm/fbclid", Transforms.CleanUrl("https://loja.com/p/123?utm_source=x&cor=azul&fbclid=abc#top") == "https://loja.com/p/123?cor=azul#top");
            check("CleanUrl youtu.be si", Transforms.CleanUrl("https://youtu.be/abc?si=XYZ&t=30") == "https://youtu.be/abc?t=30");
            check("CleanUrl sem mudança", Transforms.CleanUrl("https://site.com/a?b=1") == null);
            check("Formatar JSON", tx("Formatar JSON", "{\"a\":1,\"d\":{}}").Contains("\r\n  \"a\": 1"));
            check("Compactar JSON", tx("Compactar JSON", "{ \"a\" : 1,\n \"b\": [ 1, 2 ] }") == "{\"a\":1,\"b\":[1,2]}");
            check("camelCase", tx("camelCase", "Nome do Cliente Ativo") == "nomeDoClienteAtivo");
            check("snake_case", tx("snake_case", "nomeDoCliente ativo") == "nome_do_cliente_ativo");
            check("kebab-case", tx("kebab-case", "Relatório Mensal 2026") == "relatorio-mensal-2026");
            check("Cor HEX->RGB", tx("Cor: HEX ⇄ RGB", "#7C6CF6") == "rgb(124, 108, 246)");
            check("Cor RGB->HEX", tx("Cor: HEX ⇄ RGB", "rgb(124, 108, 246)") == "#7C6CF6");
            check("Base64 roundtrip", tx("Decodificar Base64", tx("Codificar Base64", "Olá Clipora!")) == "Olá Clipora!");
            check("TextKey normaliza trailing", ClipItem.TextKey("abc  \r\n\r\n") == ClipItem.TextKey("abc"));

            // Espaços seguidos sem quebra de linha não podem congelar o "Em uma linha só"
            var oneLine = "Em uma linha só (remover quebras)";
            var lineCases = new[] { "a\r\nb", "  a  \n\n \t b\t\n", "a\rb", "a\u00A0\n\u00A0b", "   ", "sem quebra  aqui", "\n\na\n\n" };
            check("Uma linha só mantém o resultado anterior", lineCases.All(c =>
                tx(oneLine, c) == System.Text.RegularExpressions.Regex.Replace(c, @"\s*\r?\n\s*", " ").Trim()));
            var spaced = "a" + new string(' ', 20000) + "x";
            var lineWatch = System.Diagnostics.Stopwatch.StartNew();
            check("Uma linha só preserva espaços no meio", tx(oneLine, spaced) == spaced);
            check("Uma linha só não demora com muitos espaços", lineWatch.ElapsedMilliseconds < 500);

            // Unidade de rede mapeada: a interface não consulta o disco (simulada em C:, sem mapear nada)
            var mappedDir = Path.Combine(Path.GetTempPath(), "clipora-mapeada-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(mappedDir);
            try
            {
                Func<ClipItem> folderClip = () => new ClipItem { Kind = ClipKind.Files, Text = mappedDir };
                check("Pasta local é navegável", folderClip().HasLocalDir && folderClip().Type.Filter == "pasta");
                ClipTypes.DriveTypeOf = letter => DriveType.Network;
                check("Pasta em unidade de rede não é consultada", !folderClip().HasLocalDir);
                check("Tipo em unidade de rede não consulta a pasta", folderClip().Type.Filter != "pasta");
                check("Unidade mapeada continua abrindo no Explorer", !Store.IsRemotePath(mappedDir));
            }
            finally { ClipTypes.DriveTypeOf = ClipTypes.LocalDriveType; Directory.Delete(mappedDir); }

            // Emoji cortado que já vem no texto copiado não pode quebrar a busca
            check("Busca aceita emoji incompleto", new ClipItem { Text = "a\uD83D b" }.SearchText != null &&
                new Template { Name = "n", Text = "a\uD83D b" }.SearchText != null && new Template { Name = "\uDE00", Text = "x" }.SearchText != null);

            var throwing = Transforms.All.Where(t => t.Value != null).Where(t => { try { t.Value("a\uD83D b \uDE00"); return false; } catch (Exception) { return true; } }).Select(t => t.Key).ToArray();
            check("Nenhuma transformação quebra com emoji incompleto " + string.Join("; ", throwing), throwing.Length == 0);

            using (var pinned = new Bitmap(4, 4))
            {
                var missing = Path.Combine(Path.GetTempPath(), "clipora-sem-pasta-" + Guid.NewGuid().ToString("N"), "x.png");
                bool saveFailed = false;
                try { saveFailed = !SnipService.TrySaveImage(pinned, missing, false); } catch (Exception) { }
                check("Falha ao salvar imagem fixada é informada", saveFailed);
            }

            var longText = string.Concat(Enumerable.Repeat("ação & \uD83D\uDE00 ", 12000));
            string encoded = null;
            try { encoded = tx("Codificar para URL", longText); } catch (UriFormatException) { }
            check("Codificar para URL aceita texto grande", encoded != null && Uri.UnescapeDataString(encoded.Replace("%20", " ")) == longText);

            // Texto copiado do Word e afins traz caracteres de controle: o backup precisa restaurar assim mesmo
            var oddDir = Path.Combine(Path.GetTempPath(), "clipora-controle-" + Guid.NewGuid().ToString("N"));
            try
            {
                var oddText = "linha\u000Boutra\u0001fim \uD83D x";
                var odd = new Store(Path.Combine(oddDir, "origem"));
                odd.Templates.Add(new Template { Name = "n\u000Bome", Text = oddText, Abbrev = "ab\uD83D" });
                odd.Settings.LastFolder = "pasta\uD83D\uFFFE";
                var oddBackup = Path.Combine(oddDir, "b.clipora");
                Directory.CreateDirectory(oddDir);
                string oddFailure = "";
                try
                {
                    odd.ExportBackup(oddBackup);
                    var restored = new Store(Path.Combine(oddDir, "destino"));
                    restored.ImportBackup(oddBackup);
                    if (restored.Templates.Count != 1 || restored.Templates[0].Text != EmojiData.WellFormed(oddText)) oddFailure = "texto diferente";
                }
                catch (Exception ex) { oddFailure = ex.GetType().Name; }
                check("Backup preserva caracteres de controle " + oddFailure, oddFailure == "");
            }
            finally { if (Directory.Exists(oddDir)) Directory.Delete(oddDir, true); }

            var nonChars = "a\uFFFE b\uFFFF c";
            var nonCharFail = Transforms.All.Where(t => t.Value != null).Where(t => { try { t.Value(nonChars); return false; } catch (Exception) { return true; } }).Select(t => t.Key).ToList();
            try { var unused = new ClipItem { Text = nonChars }.SearchText; } catch (ArgumentException) { nonCharFail.Add("busca"); }
            check("Não caracteres não quebram busca nem transformações " + string.Join("; ", nonCharFail), nonCharFail.Count == 0);

            // Arquivo de terceiros com referências a caracteres proibidos não pode estragar o perfil
            var hostileDir = Path.Combine(Path.GetTempPath(), "clipora-xml-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(hostileDir);
                var xml = Path.Combine(hostileDir, "m.xml");
                File.WriteAllText(xml, "<clipora versao=\"1\"><pasta caminho=\"p&#x0;q&#x1B;r\"/><modelo nome=\"m&#x0;\" pasta=\"p&#x0;q&#x1B;r\">t&#x0;u&#x1B;v&#xFFFE;</modelo></clipora>");
                var profile = Path.Combine(hostileDir, "perfil");
                var target = new Store(profile);
                target.Settings.MaxItems = 77;
                string hostileFail = "";
                try
                {
                    target.ImportTemplates(xml);
                    target.Settings.LastFolder = target.Folders.Count > 0 ? target.Folders[0] : "";
                    target.SaveTemplates(); target.SaveSettings();
                    var again = new Store(profile); again.Load();
                    if (again.Settings.MaxItems != 77 || again.Templates.Count != 1) hostileFail = "perfil alterado";
                    again.ExportBackup(Path.Combine(hostileDir, "b.clipora"));
                    new Store(Path.Combine(hostileDir, "outro")).ImportBackup(Path.Combine(hostileDir, "b.clipora"));
                }
                catch (Exception ex) { hostileFail = ex.GetType().Name; }
                check("XML com caracteres proibidos não estraga o perfil " + hostileFail, hostileFail == "");
            }
            finally { if (Directory.Exists(hostileDir)) Directory.Delete(hostileDir, true); }

            // Contorno de vidro acompanha o canto arredondado da janela
            using (var rimBitmap = new Bitmap(60, 40))
            using (var rimGraphics = Graphics.FromImage(rimBitmap))
            {
                var rimArea = new Rectangle(0, 0, 59, 39);
                Theme.DrawAcrylicRim(rimGraphics, rimArea, 8);
                check("Contorno arredondado não pinta a ponta do canto", rimBitmap.GetPixel(0, 0).A == 0 && rimBitmap.GetPixel(59, 39).A == 0);
                check("Contorno arredondado pinta topo, base e laterais", rimBitmap.GetPixel(30, 0).A > 0 && rimBitmap.GetPixel(30, 39).A > 0 && rimBitmap.GetPixel(0, 20).A > 0 && rimBitmap.GetPixel(59, 20).A > 0);
                rimGraphics.Clear(Color.Transparent);
                Theme.DrawAcrylicRim(rimGraphics, rimArea);
                check("Contorno sem raio continua reto", rimBitmap.GetPixel(0, 0).A > 0);
                rimGraphics.Clear(Color.Transparent);
                Theme.DrawWindowRim(rimGraphics, rimBitmap.Size, true, 8);
                check("Contorno da janela de vidro não some na base nem na direita", rimBitmap.GetPixel(30, 39).A >= 200 && rimBitmap.GetPixel(59, 20).A >= 200);
            }

            // "Mais histórico" não pode cobrir o menu nem sair do monitor
            {
                bool right;
                int width = QuickMenu.PlaceSubmenu(new Rectangle(628, 0, 703, 900), new Rectangle(0, 0, 1920, 1040), 680, 360, out right);
                check("Submenu largo encolhe para caber à direita", right && width == 589);
                width = QuickMenu.PlaceSubmenu(new Rectangle(-703, 0, 703, 900), new Rectangle(-2560, 0, 2560, 1400), 680, 360, out right);
                check("Menu encostado na borda abre o submenu à esquerda", !right && width == 680);
                width = QuickMenu.PlaceSubmenu(new Rectangle(300, 0, 703, 600), new Rectangle(0, 0, 1280, 720), 680, 360, out right);
                check("Sem espaço dos dois lados o submenu usa o maior sem cobrir o menu", !right && width == 300);
                width = QuickMenu.PlaceSubmenu(new Rectangle(100, 0, 703, 900), new Rectangle(0, 0, 1920, 1040), 463, 360, out right);
                check("Submenu que já cabe mantém a largura", right && width == 463);
                width = QuickMenu.PlaceSubmenu(new Rectangle(0, 0, 1880, 900), new Rectangle(0, 0, 1920, 1040), 680, 360, out right);
                check("Menu quase da largura da tela não espreme o submenu", width == 240);
            }

            // ClipTypes + UNC safety
            check("Tipo arquivos mistos doc", new ClipItem { Kind = ClipKind.Files, Text = @"C:\D\orcamento.xlsx" + "\n" + @"C:\D\contrato.pdf" }.Type.Filter == "documento");
            check("Tipo audio", new ClipItem { Kind = ClipKind.Files, Text = @"C:\D\a.mp3" }.Type.Filter == "midia");
            check("Tipo zip", new ClipItem { Kind = ClipKind.Files, Text = @"C:\D\b.zip" }.Type.Filter == "compactado");
            check("Tipo caminho txt", new ClipItem { Text = @"C:\D\notas.txt" }.Type.Filter == "documento");
            check("UNC não trava FileIcon", ClipTypes.FileIcon(@"\\servidor-inexistente-clipora\comp\teste.pdf") == null);

            // Secrets
            check("Segredo senha forte", Secrets.IsSecret("Abc!2345xyz", ""));
            check("Segredo OTP com espaço", Secrets.IsSecret("123 456", ""));
            check("Segredo OTP 6 dígitos no navegador", Secrets.IsSecret("123456", "Google Chrome"));
            check("Não-segredo 6 dígitos sem contexto", !Secrets.IsSecret("123456", "Excel"));
            check("Segredo JWT", Secrets.IsSecret("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U", ""));
            check("Segredo JWT longo (mais de 300 caracteres)", Secrets.IsSecret("eyJhbGciOiJIUzI1NiJ9.eyJ" + new string('a', 600) + ".dozjgNryP4J3jVmNHl0w5N", ""));
            {
                var fontBefore = WStyle.Font(19f, true);
                float oldScale = Theme.Scale;
                Theme.Scale = oldScale + 0.5f;
                WStyle.Font(19f, true);
                bool alive = true;
                try { fontBefore.GetHeight(); } catch (ArgumentException) { alive = false; }
                Theme.Scale = oldScale;
                check("Fonte em uso não é descartada ao mudar a escala", alive);
            }
            foreach (var damage in new[] { "lixo", "vazio", "travado" })
            {
                var dir = Path.Combine(Path.GetTempPath(), "clipora-cfg-" + Guid.NewGuid().ToString("N"));
                var first = new Store(dir);
                first.Settings.MaxItems = 200;
                for (int n = 0; n < 100; n++) first.History.Add(new ClipItem { Text = "item " + n });
                first.SaveSettings(); first.PrepareHistorySave()();
                var ini = Path.Combine(dir, "config.ini");
                if (damage == "lixo") File.WriteAllBytes(ini, new byte[] { 1, 2, 3, 4, 5 });
                if (damage == "vazio") File.WriteAllBytes(ini, new byte[0]);
                var held = damage == "travado" ? File.Open(ini, FileMode.Open, FileAccess.Read, FileShare.None) : null;
                var second = new Store(dir);
                second.Load();
                if (held != null) held.Dispose();
                second.Trim();
                check("config.ini " + damage + " não apaga o histórico", second.History.Count == 100);
                if (damage != "travado")
                {
                    second.SaveSettings(); second.PrepareHistorySave()();
                    var third = new Store(dir);
                    third.Load(); third.Trim();
                    check("config.ini " + damage + " volta a ser salvo sem cortar o histórico",
                        third.History.Count == 100 && Directory.GetFiles(dir, "config.ini.danificado-*").Length == 1);
                    third.Settings.PausedUntil = DateTime.UtcNow.AddMinutes(15).Ticks;
                    third.SaveSettings();
                    var fourth = new Store(dir);
                    fourth.Load();
                    check("Fim da pausa temporizada sobrevive à reabertura (" + damage + ")", fourth.Settings.PausedUntil == third.Settings.PausedUntil);
                }
                try { Directory.Delete(dir, true); } catch (IOException) { }
            }
            check("Apps ignorados: .exe em qualquer caixa", App.StripExe(" notepad.EXE ") == "notepad" && App.StripExe("a.executor") == "a.executor");
            check("Segredo GitHub PAT", Secrets.IsSecret("ghp_" + new string('A', 32), ""));
            check("Segredo AWS Key", Secrets.IsSecret("AKIAIOSFODNN7EXAMPLE", ""));
            check("Não-segredo frase comum", !Secrets.IsSecret("Olá, tudo bem?", ""));
            check("Não-segredo GUID", !Secrets.IsSecret("550e8400-e29b-41d4-a716-446655440000", ""));
            check("Não-segredo URL", !Secrets.IsSecret("https://a.com/?x=Ab1!", ""));

            // ExpandTemplate + {cursor}
            int back;
            string exp = Store.ExpandTemplate("Olá {cursor}, bem-vindo!", "", out back);
            check("ExpandTemplate {cursor} texto", exp == "Olá , bem-vindo!");
            check("ExpandTemplate {cursor} offset", back == ", bem-vindo!".Length);
            string exp2 = Store.ExpandTemplate("Item: {area}{|} fim", "Café", out back);
            check("ExpandTemplate {area} + {|}", exp2 == "Item: Café fim" && back == 4);

            // Store: pastas, templates, histórico DPAPI, quarentena e XML seguro
            var tempDir = Path.Combine(Path.GetTempPath(), "clipora_selftest_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                check("Fechar aguarda escrita e preserva a segunda cópia", App.CheckPendingSave(Path.Combine(tempDir, "pending")));
                check("Desligamento salva no primeiro aviso", App.CheckSessionEndSave(Path.Combine(tempDir, "session")));
                check("Falha ao salvar no desligamento mantém a marca de sessão", App.CheckSessionEndFailure(Path.Combine(tempDir, "session-fail")));
                check("Histórico não lido no desligamento mantém a marca de sessão", App.CheckSessionEndUnreadHistory(Path.Combine(tempDir, "session-unread")));
                check("Salvar no aviso não deixa o timer religado", App.CheckSessionEndTimer(Path.Combine(tempDir, "session-timer")));
                {
                    CrashLog.BeginSession(Path.Combine(tempDir, "session-log"));
                    CrashLog.ShutdownTrace("primeiro desligamento");
                    CrashLog.ShutdownTrace("segundo desligamento");
                    var trace = File.ReadAllText(Path.Combine(tempDir, "session-log", "desligamento.log"));
                    check("Registro de desligamento guarda os anteriores", trace.Contains("primeiro") && trace.Contains("segundo"));
                    for (int i = 0; i < 600; i++) CrashLog.ShutdownTrace(new string('x', 100));
                    check("Registro de desligamento tem limite de tamanho", new FileInfo(Path.Combine(tempDir, "session-log", "desligamento.log")).Length < 40 * 1024);
                    CrashLog.EndSession();
                }
                {
                    var popupStore = new Store(Path.Combine(tempDir, "session-popup"));
                    using (var popup = new PopupForm(popupStore))
                    {
                        int asked = 0, cancelled = 0;
                        popup.SessionEnding += () => asked++;
                        popup.SessionEndCancelled += () => cancelled++;
                        var handle = popup.Handle;
                        Native.SendMessage(handle, Native.WM_QUERYENDSESSION, IntPtr.Zero, null);
                        Native.SendMessage(handle, Native.WM_ENDSESSION, IntPtr.Zero, null);
                        check("Janela repassa o aviso de desligamento e o cancelamento", asked == 1 && cancelled == 1);
                    }
                }
                {
                    var tmpDir = Path.Combine(tempDir, "orphans");
                    var tmpStore = new Store(tmpDir);
                    tmpStore.AddClipboardItem(new ClipItem { Text = "synthetic" });
                    using (var pixels = new Bitmap(4, 4))
                        tmpStore.AddClipboardItem(new ClipItem { Kind = ClipKind.Image, ImagePng = Store.ToPng(pixels), ImageW = 4, ImageH = 4 });
                    tmpStore.PrepareHistorySave()();
                    Func<string, int, string> leftover = (name, days) =>
                    {
                        var path = Path.Combine(tmpDir, name);
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllText(path, "x");
                        File.SetLastWriteTime(path, DateTime.Now.AddDays(-days));
                        return path;
                    };
                    var hex = new string('a', 32);
                    var old = leftover("historico.dat." + hex + ".tmp", 2);
                    var oldImage = leftover(@"imagens\" + Path.GetFileName(Directory.GetFiles(Path.Combine(tmpDir, "imagens"), "*.img").Single()) + "." + hex + ".tmp", 2);
                    // gravação de imagem nova interrompida: não existe arquivo final
                    var lostImage = leftover(@"imagens\" + new string('b', 32) + ".img." + hex + ".tmp", 2);
                    var newImage = leftover(@"imagens\" + new string('c', 32) + ".img." + hex + ".tmp", 0);
                    var recent = leftover("modelos.dat." + hex + ".tmp", 0);
                    var other = leftover("historico.dat.interrupted.tmp", 2);
                    var quarantine = leftover("historico-danificado-1.dat", 2);
                    // o temporário mais novo que o arquivo bom pode ser a única cópia da última gravação
                    File.SetLastWriteTime(leftover("config.ini", 0), DateTime.Now.AddDays(-3));
                    var newerThanGood = leftover("config.ini." + hex + ".tmp", 2);
                    tmpStore.PrepareHistorySave()();
                    check("Temporários são mantidos enquanto há histórico em quarentena", File.Exists(old));
                    File.Delete(quarantine);
                    tmpStore.PrepareHistorySave()();
                    check("Temporários órfãos antigos são apagados", !File.Exists(old) && !File.Exists(oldImage));
                    check("Temporários recentes ou de outro padrão ficam", File.Exists(recent) && File.Exists(other) && File.Exists(newImage));
                    check("Temporário antigo de imagem sem arquivo final é apagado", !File.Exists(lostImage));
                    check("Temporário mais novo que o arquivo bom fica", File.Exists(newerThanGood));
                }
                I18n.SetLang("pt-BR");
                check("Contagem do histórico usa o singular", PopupForm.HistorySummary(1, 1) == "1 item · 1 fixado" && PopupForm.HistorySummary(16, 0) == "16 itens · 0 fixados");
                I18n.SetLang("auto");
                {
                    var narrowStore = new Store(Path.Combine(tempDir, "narrow"));
                    narrowStore.Settings.ShowPreview = true;
                    using (var popup = new PopupForm(narrowStore))
                    {
                        popup.Size = new Size(Theme.S(900), Theme.S(600)); popup.PerformLayout();
                        check("Janela estreita esconde a prévia e dá o espaço à lista", !popup.PreviewShown && popup.ListCardWidth >= Theme.S(500));
                        narrowStore.Settings.PreviewW = Theme.S(900);
                        popup.Size = new Size(Theme.S(1200), Theme.S(600)); popup.PerformLayout();
                        check("Janela larga mostra a prévia sem espremer a lista", popup.PreviewShown && popup.ListCardWidth >= Theme.S(500));
                        popup.Size = new Size(Theme.S(900), Theme.S(600)); popup.PerformLayout();
                        popup.TogglePreview();
                        check("Ctrl+I na janela estreita alarga em vez de desligar a prévia", popup.PreviewShown && narrowStore.Settings.ShowPreview);
                    }
                }
                {
                    float previousScale = Theme.Scale;
                    foreach (float scale in new[] { 1f, 1.25f })
                    {
                        Theme.Scale = scale;
                        var minStore = new Store(Path.Combine(tempDir, "minimum" + scale));
                        minStore.Settings.ShowPreview = true;
                        using (var popup = new PopupForm(minStore))
                        {
                            popup.Size = new Size(popup.MinimumWidthNeeded, Theme.S(600)); popup.PerformLayout();
                            check("Na largura mínima a lista mostra os títulos (escala " + scale + ")", popup.ListCardWidth >= Theme.S(500));
                        }
                        var imgStore = new Store(Path.Combine(tempDir, "image-narrow" + scale));
                        imgStore.Settings.ShowPreview = false;
                        using (var pixels = new Bitmap(40, 30))
                            imgStore.AddClipboardItem(new ClipItem { Kind = ClipKind.Image, ImagePng = Store.ToPng(pixels), ImageW = 40, ImageH = 30 });
                        using (var popup = new PopupForm(imgStore))
                        {
                            popup.Size = new Size(Theme.S(900), Theme.S(600));
                            typeof(PopupForm).GetMethod("Refilter", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(popup, new object[] { false });
                            popup.PerformLayout();
                            check("Imagem com prévia desligada não espreme a lista (escala " + scale + ")", popup.PreviewShown && popup.ListCardWidth >= Theme.S(500));
                        }
                    }
                    Theme.Scale = previousScale;
                }
                I18n.SetLang("pt-BR");
                check("Resultado da busca usa o singular", PopupForm.SearchSummary(1, 1, null) == "1 de 1 item" && PopupForm.SearchSummary(0, 1, "Links") == "0 de 1 item · Links"
                    && PopupForm.SearchSummary(2, 16, null) == "2 de 16 itens");
                I18n.SetLang("auto");
                check("Selo de resumo não corta o primeiro texto quando há espaço", HeroBanner.SummaryDivider(300, 120, 800) == 300
                    && HeroBanner.SummaryDivider(300, 120, 350) < 300);
                check("Desempenho exclui conteúdo e caminhos", PerfProbe.CheckPrivacy(tempDir));
                check("Imagem em codificação é salva na ordem da cópia", App.CheckPendingImage(Path.Combine(tempDir, "image")));
                check("Caminho de rede em qualquer grafia", Store.IsRemotePath(@"\\s\a") && Store.IsRemotePath("//s/a") &&
                    Store.IsRemotePath(@"\/s/a") && Store.IsRemotePath("/\\s/a") && !Store.IsRemotePath(@"C:\a") &&
                    !new ClipItem { Kind = ClipKind.Files, Text = "//127.0.0.1/c$" }.HasLocalDir);
                int areaBack;
                check("Área copiada não vira marcador", Store.ExpandTemplate("a {area} b", "{data}{cursor}", out areaBack) == "a {data}{cursor} b" && areaBack == 0);
                check("Cursor conta a área copiada", Store.ExpandTemplate("x{cursor}[{area}]", "12", out areaBack) == "x[12]" && areaBack == 4);
                check("Cursor enorme é ignorado", Store.ExpandTemplate("{cursor}{area}", new string('a', Store.MaxCursorBack + 1), out areaBack).Length > 0 && areaBack == 0);
                Func<string, int> caret = tail => { int steps; Store.ExpandTemplate("{cursor}" + tail, "", out steps); return steps; };
                check("Cursor conta caracteres visíveis", caret("\U0001F600") == 1 && caret("a\r\nb") == 3 && caret("e\u0301") == 1 &&
                    caret("\U0001F468\u200D\U0001F469\u200D\U0001F467") == 1 && caret("\U0001F44D\U0001F3FD") == 1 &&
                    caret("\U0001F1E7\U0001F1F7\U0001F1E7\U0001F1F7") == 2);
                {
                    var source = new Store(Path.Combine(tempDir, "restore-source"));
                    source.Templates.Add(new Template { Name = "n", Text = "t" });
                    var backup = Path.Combine(tempDir, "restore.xml");
                    source.ExportBackup(backup);
                    var broken = Path.Combine(tempDir, "restore-broken");
                    Directory.CreateDirectory(broken);
                    File.WriteAllBytes(Path.Combine(broken, "modelos.dat"), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                    File.WriteAllBytes(Path.Combine(broken, "config.ini"), new byte[] { 0x4D, 0x43, 0x4C, 0x45, 1, 2, 3, 4 });
                    var target = new Store(broken);
                    target.Load();
                    target.ImportBackup(backup);
                    target.SaveSettings();
                    var again = new Store(broken);
                    again.Load();
                    again.SaveTemplates();
                    check("Backup recupera arquivos danificados e guarda cópia", again.Templates.Count == 1 &&
                        Directory.GetFiles(broken, "modelos.dat.danificado-*").Length == 1 &&
                        Directory.GetFiles(broken, "config.ini.danificado-*").Length == 1);

                    var lines = new Store(Path.Combine(tempDir, "lines"));
                    var evil = Path.Combine(tempDir, "evil.xml");
                    File.WriteAllText(evil, "<clipora><modelo nome=\"x\" pasta=\"p&#10;MaxItems=5\">t</modelo></clipora>");
                    lines.ImportTemplates(evil);
                    lines.Settings.LastFolder = lines.Templates[0].Folder;
                    lines.Settings.SideTypes = "a\r\nMaxItems=6";
                    lines.SaveSettings();
                    var reread = new Store(Path.Combine(tempDir, "lines"));
                    reread.Load();
                    check("Nome de pasta não altera a configuração", reread.Settings.MaxItems == 60 &&
                        lines.Folders.Contains(lines.Templates[0].Folder));

                    var big = new Store(Path.Combine(tempDir, "big"));
                    big.Settings.SyncFolder = Path.Combine(tempDir, "big-remote");
                    big.StartSync();
                    for (int i = 0; i < 105; i++) big.Templates.Add(new Template { Name = "n" + i, Text = new string('a', 100000) });
                    big.SaveTemplates();
                    var other = new Store(Path.Combine(tempDir, "big-other"));
                    other.Settings.SyncFolder = big.Settings.SyncFolder;
                    var bigBackup = Path.Combine(tempDir, "big-backup.xml");
                    big.ExportBackup(bigBackup);
                    check("Modelos acima de 10 milhões de caracteres sincronizam e restauram", other.PullSync() &&
                        other.Templates.Count == 105 && new Store(Path.Combine(tempDir, "big-restore")).ImportBackup(bigBackup) == 105);
                }
                using (var own = new Control())
                using (var current = System.Diagnostics.Process.GetCurrentProcess())
                    check("Nome do processo dono da janela", Native.ProcessName(own.Handle) == current.ProcessName);
                {
                    var bulk = new Store(Path.Combine(tempDir, "bulk"));
                    var xml = new System.Text.StringBuilder("<clipora>");
                    for (int i = 0; i < 20000; i++)
                        xml.Append("<modelo nome=\"n").Append(i).Append("\" pasta=\"p").Append(19999 - i).Append("\" abreviacao=\";a\">t</modelo>");
                    var file = Path.Combine(tempDir, "bulk.xml");
                    File.WriteAllText(file, xml.Append("</clipora>").ToString());
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    int first = bulk.ImportTemplates(file);
                    long ms = watch.ElapsedMilliseconds;
                    Console.WriteLine("Importação de 20 mil modelos: " + ms + " ms");
                    check("Importação grande sem repetir e com pastas em ordem", first == 20000 && bulk.ImportTemplates(file) == 0 &&
                        bulk.Folders.Count == 20000 && bulk.Folders.SequenceEqual(bulk.Folders.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)) && ms < 30000);
                    Store.Disarm(bulk.Templates);
                    check("Atalhos importados podem ser removidos", bulk.Templates.All(t => t.Abbrev == "" && t.HotKey == 0));
                }
                check("JSON muito aninhado não esgota a memória", Transforms.All.First(t => t.Key == "Formatar JSON")
                    .Value(new string('[', 100000)).Length < 20000000);
                {
                    var same = new Store(Path.Combine(tempDir, "same"));
                    same.Settings.SyncFolder = Path.Combine(tempDir, "same-remote");
                    same.Templates.Add(new Template { Name = "n", Text = "t" });
                    same.StartSync();
                    same.SaveTemplates(); same.SaveSettings();
                    var files = new[] { Path.Combine(same.Dir, "config.ini"), Path.Combine(same.Dir, "modelos.dat"), same.SyncFile };
                    var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                    foreach (var file in files) File.SetLastWriteTimeUtc(file, old);
                    same.SaveTemplates();
                    long sentStamp = same.Settings.SyncStamp;
                    same.SaveSettings();
                    File.SetLastWriteTimeUtc(files[0], old);
                    same.SaveSettings();
                    check("Sem mudança não regrava", files.All(file => File.GetLastWriteTimeUtc(file) == old) && same.Settings.SyncStamp == sentStamp);
                    File.Delete(files[1]);
                    same.Templates[0].Text = "u"; same.Settings.MaxItems++;
                    same.SaveTemplates(); same.SaveSettings();
                    check("Mudança volta a gravar", files.All(file => File.GetLastWriteTimeUtc(file) != old));
                    File.Delete(files[2]);
                    same.SaveTemplates();
                    check("Arquivo remoto apagado é recriado", File.Exists(files[2]));
                    var date = File.GetLastWriteTimeUtc(files[2]);
                    File.WriteAllText(files[2], "<clipora><modelo nome=\"outro\">outro</modelo></clipora>");
                    File.SetLastWriteTimeUtc(files[2], date);
                    bool conflict = false;
                    try { same.SaveTemplates(); } catch (IOException) { conflict = true; }
                    check("Edição remota com a mesma data é percebida", conflict &&
                        File.Exists(Path.Combine(same.Dir, "modelos.sync-pendente")));
                }
                using (var pixels = new Bitmap(80, 40))
                {
                    using (var g = Graphics.FromImage(pixels)) g.Clear(Color.OrangeRed);
                    foreach (var imageFormat in new[] { ImageFormat.Jpeg, ImageFormat.Png, ImageFormat.Bmp, ImageFormat.Gif, ImageFormat.Tiff })
                    {
                        string path = Path.Combine(tempDir, "preview." + (imageFormat == ImageFormat.Jpeg ? "jpg" : imageFormat.ToString().ToLowerInvariant()));
                        pixels.Save(path, imageFormat);
                        var file = new ClipItem { Kind = ClipKind.Files, Text = path };
                        using (var thumb = ImagePreview.Create(file, 32, 32))
                            check("Miniatura de arquivo " + imageFormat, thumb != null && thumb.Width == 32 && thumb.Height == 16 && thumb.GetPixel(16, 8).R > 180 && file.Kind == ClipKind.Files);
                    }
                    var image = new ClipItem { Kind = ClipKind.Image, ImagePng = Store.ToPng(pixels) };
                    using (var thumb = ImagePreview.Create(image, 32, 32))
                        check("Miniatura de imagem copiada da área de transferência", thumb != null && thumb.Size == new Size(32, 16));
                    var missing = new ClipItem { Kind = ClipKind.Files, Text = Path.Combine(tempDir, "missing.jpg") };
                    using (var thumb = ImagePreview.Create(missing, 32, 32))
                        check("Miniatura de arquivo ausente retorna sem erro", thumb == null);
                }

                string nested = Path.Combine(tempDir, "imagens", "subpasta");
                Directory.CreateDirectory(nested);
                string iconPath = Path.Combine(nested, "preview.ico");
                using (var iconFile = File.Create(iconPath)) SystemIcons.Information.Save(iconFile);
                var ico = new ClipItem { Kind = ClipKind.Files, Text = iconPath };
                using (var thumb = ImagePreview.Create(ico, 24, 24))
                    check("Miniatura ICO em subpasta", thumb != null && thumb.Width == 24 && thumb.Height == 24);
                string nestedJpeg = Path.Combine(nested, "preview.jpg");
                File.Copy(Path.Combine(tempDir, "preview.jpg"), nestedJpeg);
                using (var thumb = ImagePreview.Create(new ClipItem { Kind = ClipKind.Files, Text = nestedJpeg }, 32, 32))
                    check("Miniatura JPG em subpasta", thumb != null && thumb.Size == new Size(32, 16));

                string boundedPath = Path.Combine(tempDir, "bounded.bin");
                File.WriteAllBytes(boundedPath, new byte[] { 97, 98, 99 });
                bool oversizedBlocked = false;
                try { Store.ReadBounded(boundedPath, 2); } catch (IOException) { oversizedBlocked = true; }
                check("Leitura limitada preserva o arquivo original",
                    oversizedBlocked && Store.ReadBounded(boundedPath, 3).SequenceEqual(new byte[] { 97, 98, 99 }));
                check("Atualizador verifica o SHA-256 do instalador",
                    AutomaticUpdate.Verify(boundedPath, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad") &&
                    !AutomaticUpdate.Verify(boundedPath, new string('0', 64)));

                using (var lease = AutomaticUpdate.OpenInstallerReadOnly(boundedPath))
                {
                    bool writeBlocked = false, deleteBlocked = false;
                    try { using (File.Open(boundedPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { } }
                    catch (IOException) { writeBlocked = true; }
                    try { File.Move(boundedPath, boundedPath + ".moved"); }
                    catch (IOException) { deleteBlocked = true; }
                    check("Instalador verificado permanece protegido contra escrita e troca", writeBlocked && deleteBlocked &&
                        AutomaticUpdate.Verify(lease, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
                }
                using (var full = new ClipItem { ImagePng = File.ReadAllBytes(Path.Combine(tempDir, "preview.jpg")) }.FullImage())
                    check("Imagem ampliada preserva dimensões e rejeita conteúdo inválido",
                        full != null && full.Width == 80 && full.Height == 40 &&
                        new ClipItem { ImagePng = new byte[] { 1, 2, 3 } }.FullImage() == null);

                TestProtectedHistory(Path.Combine(tempDir, "protected"), check);
                var protectedData = new System.Windows.Forms.DataObject();
                App.ExcludeProtectedCopy(protectedData);
                check("Cópia protegida sem nuvem e histórico do Windows",
                    protectedData.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") &&
                    new[] { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" }.All(k =>
                        BitConverter.ToInt32(((MemoryStream)protectedData.GetData(k)).ToArray(), 0) == 0));
                string safeIni = Store.RestoredPreferences("SyncFolder=Z:\\remote\nCaptureFolder=C:\\remote\nLocalSyncKey=marker\nSnipAutoSave=1\nProtectSecrets=0\nMaxItems=20");
                check("Restauração não ativa destinos ou desliga proteção", !safeIni.Contains("remote") && !safeIni.Contains("marker") &&
                    !safeIni.Contains("SnipAutoSave=1") && !safeIni.Contains("ProtectSecrets=0") && safeIni.Contains("MaxItems=20"));
                check("Pasta de rede requer caminho mapeado", Store.SafeLocalDir(@"\\server\share") == "" && Store.SafeLocalDir(@"Z:\models") != "");
                var captures = Path.Combine(tempDir, "new-captures");
                check("Criar pasta de capturas", SettingsForm.EnsureCaptureFolder(captures) &&
                    Directory.Exists(captures) && SettingsForm.EnsureCaptureFolder(captures));
                check("Recusar destino inválido", !SettingsForm.EnsureCaptureFolder("") &&
                    !SettingsForm.EnsureCaptureFolder(Path.Combine(captures, "..", "bad")));
                var prev = new Store(Path.Combine(tempDir,"previous"));
                prev.Settings.SyncFolder = Path.Combine(prev.Dir,"remote");
                Directory.CreateDirectory(prev.Settings.SyncFolder);
                prev.Templates.Add(new Template { Name = "old", Text = "private-old" });
                File.WriteAllText(prev.SyncFile, "<clipora><modelo nome=\"new\">new</modelo></clipora>");
                var recoveryPath = Path.Combine(prev.Dir, "modelos-antes-sync.dat");
                File.WriteAllText(recoveryPath, "sentinel");
                var canceled = prev.PreparePull()();
                check("Cancelamento preserva recuperação", canceled != null && !canceled(false) && File.ReadAllText(recoveryPath) == "sentinel");
                var pendingPull = System.Threading.Tasks.Task.Run(prev.PreparePull()).Result;
                prev.Templates[0].Text = "edit";
                check("Preservar edição durante sincronização", pendingPull != null && !pendingPull(true) && prev.Templates[0].Text == "edit");
                prev.Templates[0].Text = "private-old";
                var stalePull = prev.PreparePull()();
                prev.Settings.SyncFolder = "";
                check("Descartar leitura de outra pasta", stalePull != null && !stalePull(true));
                prev.Settings.SyncFolder = Path.Combine(prev.Dir,"remote");
                check("Leitura obsoleta preserva recuperação", File.ReadAllText(recoveryPath) == "sentinel" &&
                    Directory.GetFiles(prev.Dir, "*.pending").Length == 0);
                var edgeTemplate = new Template { Name = "a", Text = new string('x', 4093) + "😀" };
                check("Busca com emoji no limite", edgeTemplate.SearchText.Length == 4095);
                edgeTemplate.Text = new string('x', 4092) + "😀";
                check("Busca mantém emoji inteiro", edgeTemplate.SearchText.EndsWith("😀", StringComparison.Ordinal));
                foreach (string glyph in new[] { "a", "😀", "👍🏽", "👩‍💻", "🇧🇷", "e\u0301" })
                    check("Apagar caractere na captura", SnipOverlay.RemoveLastElement("x" + glyph) == "x");
                check("Atualização da pasta", prev.PullSync() && prev.Templates.Count == 1 && prev.Templates[0].Text == "new");
                prev.RestoreBeforeSync();
                check("Recuperação cifrada de modelos", prev.Templates.Count == 2 && prev.Templates.Any(t => t.Text == "private-old")
                    && !File.ReadAllText(Path.Combine(prev.Dir,"modelos-antes-sync.dat")).Contains("private-old"));
                var privateDir = Path.Combine(tempDir, "private-test");
                var secure = new Store(privateDir);
                var modelFile = Path.Combine(privateDir, "modelos.dat");
                var iniFile = Path.Combine(privateDir, "config.ini");
                const string demo = "fixture-private-147";
                using (var w = new BinaryWriter(File.Create(modelFile))) { w.Write(1); w.Write("demo"); w.Write(demo); }
                File.WriteAllText(iniFile, "IgnoreApps=" + demo);
                secure.Load();
                check("Migração de modelos e preferências", secure.Templates.Single().Text == demo && secure.Settings.IgnoreApps == demo);
                secure.Settings.SyncPassword = "fixture-key";
                secure.Settings.SyncFolder = Path.Combine(privateDir, "remote");
                secure.SaveTemplates(); secure.SaveSettings();
                check("DPAPI e sincronização protegida", new[] { modelFile, iniFile, secure.SyncFile }.All(f => !File.ReadAllText(f).Contains(demo))
                    && !File.ReadAllText(iniFile).Contains("fixture-key") && BackupProtection.IsEncryptedFile(secure.SyncFile));
                var reopenedSecure = new Store(privateDir); reopenedSecure.Load();
                check("Reabertura protegida", reopenedSecure.Templates.Single().Text == demo && reopenedSecure.Settings.SyncPassword == "fixture-key");
                var peer = new Store(Path.Combine(privateDir, "peer"));
                peer.Settings.SyncFolder = secure.Settings.SyncFolder;
                peer.Settings.SyncPassword = "wrong";
                var originalSync = File.ReadAllBytes(secure.SyncFile);
                peer.StartSync();
                bool rejected = false;
                try { peer.SaveTemplates(); } catch (InvalidDataException) { rejected = true; } catch (IOException) { rejected = true; } catch (System.Security.Cryptography.CryptographicException) { rejected = true; }
                check("Senha errada preserva sincronização", rejected && peer.Templates.Count == 0 && originalSync.SequenceEqual(File.ReadAllBytes(secure.SyncFile)));
                peer.Settings.SyncPassword = "fixture-key"; peer.StartSync();
                check("Outro perfil importa com senha", peer.Templates.Any(t => t.Text == demo));
                var damaged = File.ReadAllBytes(modelFile); damaged[damaged.Length-1] ^= 1; File.WriteAllBytes(modelFile, damaged);
                var lockedStore = new Store(privateDir); lockedStore.Load();
                try { lockedStore.SaveTemplates(); } catch (InvalidDataException) {}
                check("Falha de leitura preserva modelos", damaged.SequenceEqual(File.ReadAllBytes(modelFile)));

                var st = new Store(tempDir);
                st.EnsureFolder("A/B"); st.EnsureFolder("C");
                st.Templates.Add(new Template { Name = "t", Text = "x", Folder = "A/B", Abbrev = ";ass", HotMods = 3, HotKey = 0x31 });
                check("MoveFolder B->C", st.MoveFolder("A/B", "C") == "C/B" && st.Templates[0].Folder == "C/B");
                check("MoveFolder ciclo rejeitado", st.MoveFolder("C", "C/B") == null);
                st.Settings.JoinSep = 3;
                check("Join vírgula", st.Join(new[] { new ClipItem { Text = "A" }, new ClipItem { Text = "B\r\n" }, new ClipItem { Text = "C" } }) == "A, B, C");
                st.Add(new ClipItem { Text = "Histórico persistido" });
                st.Add(new ClipItem { Text = "Abc!2345xyz", Sensitive = true, Expires = DateTime.Now.AddMinutes(5) });
                st.PrepareHistorySave()();
                st.SaveTemplates();
                st.SaveSettings();

                var st2 = new Store(tempDir);
                st2.Load();
                check("Aviso de atualizações desabilitado persiste", !st2.Settings.AutoUpdate);
                st.Settings.AutoUpdate = true;
                st.SaveSettings();
                var updateStore = new Store(tempDir);
                updateStore.Load();
                check("Aviso de atualizações habilitado persiste", updateStore.Settings.AutoUpdate);
                var searchable = new ClipItem { Text = "examplebody", Source = "firstsource" };
                string cached = searchable.SearchText;
                check("Busca reaproveita texto normalizado", Object.ReferenceEquals(cached, searchable.SearchText));
                searchable.Sensitive = true;
                searchable.Source = "secondsource";
                check("Busca atualiza origem e oculta conteúdo sensível", searchable.SearchText.Contains("secondsource") && !searchable.SearchText.Contains("examplebody"));

                check("DPAPI history roundtrip sem segredos", st2.History.Count == 1 && st2.History[0].Text == "Histórico persistido");
                var t2 = st2.Templates.FirstOrDefault(x => x.Name == "t");
                check("Templates v3 roundtrip", t2 != null && t2.Abbrev == ";ass" && t2.Folder == "C/B");

                // XML DTD/XXE deve ser rejeitado
                var badXml = Path.Combine(tempDir, "xxe.xml");
                File.WriteAllText(badXml, "<!DOCTYPE foo [<!ENTITY x \"bar\">]><clipora><modelo nome=\"a\" pasta=\"\">&x;</modelo></clipora>");
                bool xmlBlocked = false;
                try { st2.ImportTemplates(badXml); } catch (System.Xml.XmlException) { xmlBlocked = true; }
                check("ImportTemplates bloqueia DTD/XXE", xmlBlocked);
                var importedClcl = new Store(tempDir);
                string dat = Path.Combine(tempDir, "regist.dat");
                byte[] clclText = System.Text.Encoding.Unicode.GetBytes("Olá, Clipora!\0");
                byte[] clclHeader = System.Text.Encoding.UTF8.GetBytes("\u0004Pasta\0\u0001Saudação\0\0\0\0\0\0\u0002" +
                    "1\0HTML Format\0\0\0\0\u0003x" + clclText.Length + "\0UNICODE TEXT\0\0\0\0\u0003");
                var clclFile = clclHeader.Concat(clclText).Concat(new byte[] { 5 }).ToArray();
                File.WriteAllBytes(dat, clclFile);
                int skippedClcl;
                int imported = importedClcl.ImportClclTemplates(dat, out skippedClcl);
                check("Importa modelo DAT Unicode com pasta", imported == 1 && skippedClcl == 0 &&
                    importedClcl.Templates.Single().Text == "Olá, Clipora!" && importedClcl.Folders.Contains("Pasta"));
                check("Reimportação DAT ignora duplicados",
                    importedClcl.ImportClclTemplates(dat, out skippedClcl) == 0 && skippedClcl == 1);
                File.WriteAllBytes(dat, clclFile.Take(clclFile.Length - 3).ToArray());
                bool badClcl = false;
                try { importedClcl.ImportClclTemplates(dat, out skippedClcl); } catch (InvalidDataException) { badClcl = true; }
                check("DAT truncado não altera modelos", badClcl && importedClcl.Templates.Count == 1);
                var defaults = new Settings();
                check("Instalação nova usa Menta, material desligado e lista compacta",
                    defaults.ThemePreset == 0 && defaults.Acrylic == 0 && defaults.Compact && defaults.PopupPos == 2);


                // Histórico v2: imagens em arquivos separados, gravadas uma vez só
                var png = new byte[3000]; new Random(7).NextBytes(png);
                st2.Add(new ClipItem { Kind = ClipKind.Image, ImagePng = png, ImageW = 10, ImageH = 20, Text = "img" });
                st2.PrepareHistorySave()();
                var imgDir = Path.Combine(tempDir, "imagens");
                var imgs = Directory.Exists(imgDir) ? Directory.GetFiles(imgDir, "*.img") : new string[0];
                check("Imagem do histórico em arquivo separado", imgs.Length == 1);
                var stamp = imgs.Length == 1 ? File.GetLastWriteTimeUtc(imgs[0]) : DateTime.MinValue;
                System.Threading.Thread.Sleep(30);
                st2.Add(new ClipItem { Text = "Outro texto" });
                st2.PrepareHistorySave()();
                check("Imagem não é regravada a cada salvamento", imgs.Length == 1 && File.GetLastWriteTimeUtc(imgs[0]) == stamp);
                var st4 = new Store(tempDir); st4.Load();
                var backImg = st4.History.FirstOrDefault(h => h.Kind == ClipKind.Image);
                check("Histórico v2 roundtrip com imagem", backImg != null && backImg.ImagePng.SequenceEqual(png) && backImg.ImageW == 10 && backImg.ImageH == 20 && st4.History.Count == 3);
                st4.History.RemoveAll(h => h.Kind == ClipKind.Image);
                st4.PrepareHistorySave()();
                check("Imagem removida do histórico some da pasta", Directory.GetFiles(imgDir, "*.img").Length == 0);
                // arquivo marcado como somente leitura não impede salvar
                var histFile = Path.Combine(tempDir, "historico.dat");
                File.SetAttributes(histFile, FileAttributes.ReadOnly);
                bool roOk = true;
                try { st4.PrepareHistorySave()(); } catch { roOk = false; }
                try { File.SetAttributes(histFile, FileAttributes.Normal); } catch { }
                check("Salva mesmo com historico.dat somente leitura", roOk);

                // formato antigo (v1, imagem dentro do arquivo) continua abrindo
                using (var ms1 = new MemoryStream())
                {
                    using (var w1 = new BinaryWriter(ms1, System.Text.Encoding.UTF8, true))
                    {
                        w1.Write(0x434C434D); w1.Write(1); w1.Write(2);
                        w1.Write((byte)ClipKind.Text); w1.Write(DateTime.Now.Ticks); w1.Write(false); w1.Write("texto antigo"); w1.Write(""); w1.Write(0); w1.Write(0); w1.Write(0);
                        w1.Write((byte)ClipKind.Image); w1.Write(DateTime.Now.Ticks); w1.Write(true); w1.Write("img"); w1.Write("Paint"); w1.Write(png.Length); w1.Write(png); w1.Write(4); w1.Write(5);
                    }
                    File.WriteAllBytes(histFile, ms1.ToArray());
                }
                var st5 = new Store(tempDir); st5.Load();
                check("Histórico antigo (v1) continua abrindo", st5.History.Count == 2 && st5.History[0].Text == "texto antigo" && st5.History[1].ImagePng.SequenceEqual(png) && st5.History[1].Pinned);
                st5.PrepareHistorySave()();
                var st6 = new Store(tempDir); st6.Load();
                check("Histórico antigo é convertido ao salvar", st6.History.Count == 2 && st6.History[1].ImagePng.SequenceEqual(png) && Directory.GetFiles(imgDir, "*.img").Length == 1);

                var recoveryDir = Path.Combine(tempDir, "recuperacao-v1");
                Directory.CreateDirectory(recoveryDir);
                var migrationBackup = Path.Combine(tempDir, "historico-v1.backup");
                byte[] backupBytes = File.ReadAllBytes(migrationBackup);
                File.Copy(migrationBackup, Path.Combine(recoveryDir, "historico.dat"));
                var recovered = new Store(recoveryDir); recovered.Load();
                st6.PrepareHistorySave()();
                check("Migração preserva cópia v1 criptografada recuperável",
                    (!Native.IsWindows || BitConverter.ToInt32(backupBytes, 0) == 0x454C434D) && // sem DPAPI fora do Windows
                    recovered.History.Count == 2 && recovered.History[0].Text == "texto antigo" &&
                    recovered.History[1].ImagePng.SequenceEqual(png) &&
                    File.ReadAllBytes(migrationBackup).SequenceEqual(backupBytes));

                var manifestPath = Path.Combine(tempDir, "historico.dat");
                var imagePath = Directory.GetFiles(Path.Combine(tempDir, "imagens"), "*.img").Single();
                byte[] manifestBefore = File.ReadAllBytes(manifestPath);
                using (var locked = new FileStream(imagePath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    var blocked = new Store(tempDir);
                    blocked.Load();
                    blocked.PrepareHistorySave()();
                    check("Imagem temporariamente bloqueada preserva o manifesto",
                        blocked.HistoryReadFailed && blocked.HistoryQuarantine == null &&
                        File.ReadAllBytes(manifestPath).SequenceEqual(manifestBefore));
                }

                // Quarentena de histórico corrompido
                File.WriteAllBytes(Path.Combine(tempDir, "historico.dat"), new byte[] { 1, 2, 3, 4, 5, 6 });
                var st3 = new Store(tempDir);
                st3.Load();
                check("Histórico corrompido vai para quarentena", st3.HistoryQuarantine != null && File.Exists(st3.HistoryQuarantine));
                st3.PrepareHistorySave()();
                var afterQuarantine = new Store(tempDir);
                afterQuarantine.Load();
                afterQuarantine.PrepareHistorySave()();
                check("Imagens de manifesto em quarentena sobrevivem a novos salvamentos", File.Exists(imagePath));

            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }

            // Emojis & 5 Temas adaptativos
            int previousPreset = Theme.Preset, previousAccent = Theme.AccentChoice;
            var previousMode = Theme.Mode;
            var previousCustom = Theme.CustomAccent;
            bool editableColors = true;
            foreach (int preset in Theme.PresetNames.Keys)
            {
                Theme.Preset = preset;
                Theme.Mode = ThemeMode.Dark;
                Theme.AccentChoice = 0;
                Theme.Apply();
                var original = Theme.Accent;
                Theme.Mode = ThemeMode.Light;
                Theme.AccentChoice = 7;
                Theme.CustomAccent = Color.Magenta;
                Theme.Apply();
                editableColors &= Theme.Accent != original;
                Theme.AccentChoice = 1;
                Theme.Apply();
                editableColors &= (Theme.IsDark ? Theme.AccentDim : Theme.Accent).ToArgb() == Theme.WindowsAccent().ToArgb();
            }
            Theme.Preset = previousPreset;
            Theme.AccentChoice = previousAccent;
            Theme.Mode = previousMode;
            Theme.CustomAccent = previousCustom;
            Theme.Apply();
            check("Três modos aceitam destaque do Windows e RGB", editableColors);
            check("Texto secundário atende 4,5:1 em todos os temas", Theme.WorstFaintContrast() >= 4.5);
            using (var accessibleList = new ItemList())
            {
                accessibleList.Items.Add(new ClipItem { Text = "item acessível", Time = DateTime.Now });
                accessibleList.Items.Add(new ClipItem { Text = "segundo item", Time = DateTime.Now });
                var accessible = accessibleList.AccessibilityObject;
                var first = accessible == null ? null : accessible.GetChild(0);
                check("Lista expõe itens e seleção para leitores de tela",
                    accessible != null && accessible.Role == AccessibleRole.List && accessible.GetChildCount() == 2 &&
                    first != null && first.Role == AccessibleRole.ListItem &&
                    first.Name.IndexOf("acessível", StringComparison.Ordinal) >= 0);
            }

            string langBeforeNotes = I18n.ActiveLang;
            I18n.SetLang("pt-BR"); // base em português, qualquer que seja o idioma da máquina de teste
            var releaseNotes = ChangelogDialog.Entries();
            I18n.SetLang(langBeforeNotes);
            check("Notas offline incluem a versão instalada e as anteriores",
                releaseNotes.Count > 1 && releaseNotes[0].Version == Updater.CurrentVersionText &&
                releaseNotes.Any(entry => entry.Version == "1.0.38") && releaseNotes.All(entry => entry.Body.Length > 0) &&
                releaseNotes[0].Body != releaseNotes[0].Version && releaseNotes[0].Body.Length > 20);

            EmojiData.Load();
            check("EmojiData carregado", EmojiData.All.Count > 1000 && EmojiData.Search("coração", 0).Count > 0);
            check("Três modos e migração de temas removidos",
                Theme.PresetNames.Count == 3 &&
                new[] { 0, 2, 3 }.All(preset => Theme.NormalizePreset(preset) == preset) &&
                new[] { 1, 4, 5, 6, -1, 999 }.All(preset => Theme.NormalizePreset(preset) == Theme.DefaultPreset));
            Theme.Preset = 0; Theme.AccentChoice = 0; Theme.Apply();
            check("Modo automático segue o Windows", Theme.IsDark != Theme.WindowsUsesLight());
            Theme.Preset = 2; Theme.Apply();
            check("Modo escuro", Theme.IsDark);
            Theme.Preset = 3; Theme.Apply();
            check("Modo claro", !Theme.IsDark);
            Theme.Preset = 3; Theme.CustomAccent = Color.FromArgb(0x12, 0xAB, 0x34); Theme.AccentChoice = 7; Theme.Apply();
            check("Cor RGB personalizada aplicada", Theme.Accent == Color.FromArgb(0x12, 0xAB, 0x34));
            Theme.AccentChoice = 0; Theme.Preset = 0; Theme.Mode = ThemeMode.Dark; Theme.Apply();

            // Smoke test QuickMenu (Alt+C) sem exceções
            bool qmOk = false;
            try
            {
                var qmStore = new Store(Path.Combine(Path.GetTempPath(), "clipora_qm_" + Guid.NewGuid().ToString("N")));
                string tempJson = Path.Combine(Path.GetTempPath(), "clipora_test_" + Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(tempJson, "{\"ok\":true}");
                try
                {
                qmStore.Add(new ClipItem { Text = "Teste Alt+C" });
                qmStore.Add(new ClipItem { Kind = ClipKind.Files, Text = tempJson });
                var qm = new QuickMenu(qmStore);
                qm.BuildForTest();
                qmOk = qm.MenuForTest != null && qm.MenuForTest.Items.Count >= 4;
                var jsonRow = qm.MenuForTest.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Tag is ClipItem && ((ClipItem)i.Tag).Kind == ClipKind.Files);
                bool jsonMenuOk = jsonRow != null && jsonRow.Image != null && !ClipTypes.IsShellIconPath(tempJson) && ClipTypes.FileBadge(tempJson) == "JSON";
                check("Alt+C exibe emblema e badge para arquivo .json", jsonMenuOk);
                qm.SearchForTest("coracao");
                bool emojiHit = qm.MenuForTest.Items.OfType<ToolStripMenuItem>().Any(i => i.Tag is EmojiEntry && !((EmojiEntry)i.Tag).IsText);
                qm.SearchForTest("seta");
                var setaRows = qm.MenuForTest.Items.OfType<ToolStripMenuItem>().ToList();
                bool symbolHit = setaRows.Any(i => i.Tag is EmojiEntry && ((EmojiEntry)i.Tag).IsText);
                bool moreEmoji = setaRows.Any(i => (i.Tag as string) == "more-emoji");
                qmStore.Add(new ClipItem { Text = "coracao copiado" });
                qm.SearchForTest("coracao");
                var mixed = qm.MenuForTest.Items.OfType<ToolStripMenuItem>().Where(i => i.Enabled).ToList();
                int clipAt = mixed.FindIndex(i => i.Tag is ClipItem);
                int emojiAt = mixed.FindIndex(i => i.Tag is EmojiEntry);
                check("Alt+C compacto busca emoji e símbolo no topo", emojiHit && symbolHit && moreEmoji && clipAt >= 0 && emojiAt > clipAt);
                qm.DisposeForTest();
                using (var qm2 = new QuickMenu(qmStore))
                {
                    qm2.BuildForTest();
                    qm2.Dispose();
                }
                }
                finally
                {
                    try { if (File.Exists(tempJson)) File.Delete(tempJson); } catch { }
                    try { Directory.Delete(qmStore.Dir, true); } catch { }
                }
            }
            catch (Exception ex) { Console.WriteLine("QM DEBUG: " + ex.Message); qmOk = false; }
            check("QuickMenu (Alt+C) monta sem erro", qmOk);

            check("Idioma automático usa a primeira opção Windows compatível",
                I18n.ResolveSystemLanguage(new[] { "nl-NL", "fr-CA", "en-US" }) == "fr" &&
                I18n.ResolveSystemLanguage(new[] { "pt-PT" }) == "pt-PT" &&
                I18n.ResolveSystemLanguage(new[] { "pt-BR" }) == "pt-BR" &&
                I18n.ResolveSystemLanguage(new[] { "ko-KR" }) == "en");
            I18n.SetLang("auto");
            check("Idioma automático detecta o Windows", I18n.ActiveLang == I18n.DetectSystem());
            I18n.SetLang("en");
            check("Seletor automático traduzido em inglês", I18n.LanguageOptions()[0] == "Automatic (Windows)");

            I18n.SetLang("pt-PT");
            check("I18n PT-PT traduz UI", I18n.T("Configurações") == "Definições" && I18n.T("Salvar") == "Guardar");
            I18n.SetLang("en");
            check("I18n inglês traduz UI", I18n.T("Histórico") == "History" && I18n.T("Configurações") == "Settings");
            I18n.SetLang("es");
            check("I18n espanhol traduz UI", I18n.T("Histórico") == "Historial" && I18n.T("Salvar") == "Guardar");
            I18n.SetLang("fr");
            check("I18n francês traduz UI", I18n.T("Histórico") == "Historique" && I18n.T("Salvar") == "Enregistrer");
            I18n.SetLang("de");
            check("I18n alemão traduz UI", I18n.T("Histórico") == "Verlauf" && I18n.T("Salvar") == "Speichern");
            I18n.SetLang("zh");
            check("I18n chinês traduz UI", I18n.T("Histórico") == "历史记录" && I18n.T("Salvar") == "保存");
            I18n.SetLang("ja");
            check("I18n japonês traduz UI", I18n.T("Histórico") == "履歴" && I18n.T("Salvar") == "保存");
            I18n.SetLang("pt-BR");
            check("I18n PT-BR fallback seguro", I18n.T("Histórico") == "Histórico" && I18n.T("Texto inexistente") == "Texto inexistente");
            int enKeys = I18n.KeyCount("en");
            bool allSame = enKeys >= 200;
            for (int li = 2; li < I18n.Codes.Length; li++) if (I18n.KeyCount(I18n.Codes[li]) != enKeys) allSame = false;
            check("I18n cobertura completa nos 10 idiomas (" + enKeys + " chaves)", allSame);
            I18n.SetLang("en");
            check("I18n.F e I18n.TA traduzem", I18n.F("{0} segundos", 5) == "5 seconds" && I18n.TA(new[] { "Claro", "Escuro" })[0] == "Light");
            I18n.SetLang("pt-BR");
            check("Busca de emojis em inglês", EmojiData.Search("heart", 0).Count > 0 && EmojiData.Search("fire", 0).Count > 0);
            check("Busca de símbolos em inglês", SymbolData.Search("arrow").Count > 0 && SymbolData.Search("degree").Count > 0);
            check("Catálogo de emojis e bandeiras", EmojiData.All.Count == 1914 && EmojiData.All.Count(e => e.Group == 9) == 270 && EmojiData.All.Count(e => e.Index < 0) == 8);
            var emoji = EmojiData.ByChar["😀"];
            var localizedEmojiNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (string language in I18n.Codes.Skip(1))
            {
                I18n.SetLang(language);
                var masked = new ClipItem { Sensitive = true, Text = "demo-only" };
                check("Conteúdo protegido " + language, !masked.Preview.Contains(masked.Text) &&
                    masked.Preview.EndsWith(I18n.T("Conteúdo oculto")) &&
                    (language.StartsWith("pt") || I18n.T("Conteúdo oculto") != "Conteúdo oculto"));
                string name = EmojiData.DisplayName(emoji);
                localizedEmojiNames.Add(name);
                var entries = ChangelogDialog.Entries();
                check("Notas offline localizadas " + language, entries.Count == releaseNotes.Count && entries.All(e => e.Body.Length > 0) &&
                    (language.StartsWith("pt") || entries[0].Body != releaseNotes[0].Body));
                check("Catálogo localizado " + language, name != emoji.Char &&
                    EmojiData.Search(name, 0).Any(e => e.Char == emoji.Char) &&
                    SymbolData.Sections.Count == 30 &&
                    I18n.F("Captura {0}", "TEST").Contains("TEST") &&
                    (language == "pt-BR" || language == "pt-PT" || I18n.T("Modelos compatíveis") != "Modelos compatíveis"));
            }
            check("Nomes de emoji variam conforme o idioma", localizedEmojiNames.Count >= 8);
            I18n.SetLang("pt-BR");
            var flagCatalog = EmojiData.Browse(new Settings()).ToList();
            var places = flagCatalog.Single(e => e.Title == I18n.T("Países e territórios")).Items;
            var otherFlags = flagCatalog.Single(e => e.Title == I18n.T("Outras bandeiras")).Items;
            var ukCountries = new[]
            {
                "\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F",
                "\U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F",
                "\U0001F3F4\U000E0067\U000E0062\U000E0077\U000E006C\U000E0073\U000E007F"
            };
            check("Inglaterra, Escócia e Gales ficam junto às bandeiras geográficas",
                ukCountries.All(flag => places.Any(e => e.Char == flag)) &&
                otherFlags.All(e => !ukCountries.Contains(e.Char)));
            check("Bandeiras preservadas e separadas por tipo",
                places.Count + otherFlags.Count == EmojiData.All.Count(e => e.Group == 9) &&
                otherFlags.Any(e => e.Char == "🇺🇳") && otherFlags.Any(e => e.Char == "🏴"));
            var corrections = new[] { new[] { "✡", "Crenças e profissões", "Estrelas" },
                new[] { "❄", "Clima e medidas", "Estrelas" }, new[] { "☞", "Setas", "Marcas e escritório" },
                new[] { "⚙", "Técnicos", "Crenças e profissões" } };
            check("Símbolos revisados nas categorias correspondentes", corrections.All(test =>
                SymbolData.Sections.Single(section => section.Title == test[1]).Items.Any(e => e.Char == test[0]) &&
                !SymbolData.Sections.Single(section => section.Title == test[2]).Items.Any(e => e.Char == test[0])));
            check("Catálogo de símbolos com Kaomoji", SymbolData.Sections.Count == 30 && SymbolData.Find("\U000130E0") != null);
            check("Categorias de símbolos diretas, com Kaomoji ao final",
                SymbolData.Sections.Select(section => section.Title).Distinct().Count() == SymbolData.Sections.Count &&
                SymbolData.Sections.Last().Wide);
            var headings = new Dictionary<int, string>();
            var grouped = SymbolData.GroupedSections(headings, 1).ToList();
            check("Grupos laterais mantêm acesso a todas as categorias",
                headings.Count == 4 && headings.ContainsKey(1) && grouped.Count == SymbolData.Sections.Count &&
                grouped.Distinct().Count() == grouped.Count && grouped.Last().Wide);
            check("Divisória alterna ícones e nomes respeitando a largura disponível",
                EmojiCategoryBar.RequestedWidth(Theme.S(48), Theme.S(240)) == Theme.S(46) &&
                EmojiCategoryBar.RequestedWidth(Theme.S(110), Theme.S(240)) == Theme.S(146) &&
                EmojiCategoryBar.RequestedWidth(Theme.S(250), Theme.S(180)) == Theme.S(180));

            using (var categories = new EmojiCategoryBar { WrapHorizontal = true })
            {
                categories.Icons = Enumerable.Repeat(EmojiData.All[0], 31).ToList();
                categories.Width = Theme.S(1024);
                bool wide = categories.Height == Theme.S(36);
                categories.Width = Theme.S(580);
                bool narrow = categories.Height == Theme.S(36) * 2;
                categories.Width = Theme.S(1024);
                check("Categorias de símbolos quebram e voltam conforme a largura", wide && narrow && categories.Height == Theme.S(36));
            }
            int savedIconPreset = Theme.Preset;
            bool iconContrast = true;
            foreach (int preset in Theme.PresetNames.Keys)
            {
                Theme.Preset = preset;
                Theme.Apply();
                foreach (string glyph in new[] { "history", "templates", "emoji", "symbols", "gear", "settings",
                    "palette", "menu", "privacy", "folder", "capture-settings", "info" })
                foreach (bool enabled in new[] { false, true })
                {
                    Color tile, ink;
                    Theme.NavigationIconColors(glyph, enabled, !enabled, out tile, out ink);
                    iconContrast &= Theme.IconContrast(ink, tile) >= 3;
                }
            }
            Theme.Preset = savedIconPreset;
            Theme.Apply();
            check("Ícones da barra lateral mantêm contraste nos quatro temas", iconContrast);
            var recentSymbols = SymbolData.RecentSection(new Settings { RecentSymbols = "♥\u001F☆\u001F♥" });
            check("Símbolos recentes preservam ordem e removem duplicados",
                recentSymbols.Items.Select(e => e.Char).SequenceEqual(new[] { "♥", "☆" }) && recentSymbols.Items.All(e => e.IsText));
            check("Categoria de símbolos recentes existe com histórico vazio", SymbolData.RecentSection(new Settings()).Items.Count == 0);
            var browseSettings = new Settings { RecentEmojis = EmojiData.All[0].Char, FavEmojis = EmojiData.All[1].Char };
            var emojiBrowse = EmojiData.Browse(browseSettings).ToList();
            check("Recentes, favoritos e grupos de bandeiras",
                emojiBrowse.Take(2).All(section => section.SingleRow && section.Items.Count == 1) &&
                emojiBrowse.Skip(2).Sum(section => section.Items.Count) == EmojiData.All.Count &&
                emojiBrowse.Skip(emojiBrowse.Count - 2).Sum(section => section.Items.Count) == 270);

            {
                string bkDir1 = Path.Combine(Path.GetTempPath(), "clipora_bk1_" + Guid.NewGuid().ToString("N"));
                string bkDir2 = Path.Combine(Path.GetTempPath(), "clipora_bk2_" + Guid.NewGuid().ToString("N"));
                string bkFile = Path.Combine(Path.GetTempPath(), "clipora_bk_" + Guid.NewGuid().ToString("N") + ".clipora");
                try
                {
                    var st1 = new Store(bkDir1);
                    st1.Settings.ThemePreset = 4;
                    st1.Settings.Language = "en";
                    st1.Settings.FavEmojis = "🔥|❤️";
                    st1.EnsureFolder("Trabalho/VIP");
                    st1.Templates.Add(new Template { Name = "Assinatura", Text = "Atenciosamente", Folder = "Trabalho/VIP", Abbrev = ";ass" });
                    st1.ExportBackup(bkFile);

                    var st2 = new Store(bkDir2);
                    int impN = st2.ImportBackup(bkFile);
                    check("Backup completo export/import roundtrip",
                        impN == 1 && st2.Settings.ThemePreset == Theme.DefaultPreset && st2.Settings.Language == "en"
                        && st2.Settings.FavEmojis == "🔥|❤️" && st2.Folders.Contains("Trabalho/VIP")
                        && st2.Templates.Count == 1 && st2.Templates[0].Abbrev == ";ass");

                    string protectedFile = Path.Combine(bkDir1, "protected.clipora");
                    st1.ExportBackup(protectedFile, "teste portátil aleatório");
                    bool invalidPassword = false, tamperedBackup = false;
                    try { st2.ImportBackup(protectedFile, "senha diferente"); } catch (InvalidDataException) { invalidPassword = true; }
                    int protectedCount = st2.ImportBackup(protectedFile, "teste portátil aleatório");
                    var corrupt = File.ReadAllBytes(protectedFile);
                    corrupt[corrupt.Length - 1] ^= 1;
                    File.WriteAllBytes(protectedFile, corrupt);
                    try { st2.ImportBackup(protectedFile, "teste portátil aleatório"); } catch (InvalidDataException) { tamperedBackup = true; }
                    check("Backup protegido valida senha e integridade", invalidPassword && tamperedBackup &&
                        protectedCount == 1 && st2.Templates.Count == 1 && st2.Templates[0].Abbrev == ";ass");

                    var pinnedSecret = new ClipItem { Sensitive = true, Pinned = true, Expires = DateTime.Now.AddMinutes(-1) };
                    st2.History.Add(pinnedSecret);
                    check("Expiração remove segredo fixado", st2.ExpireSecrets().Contains(pinnedSecret) && !st2.History.Contains(pinnedSecret));

                    // Backup com XML de modelos corrompido/XXE deve falhar sem perder os modelos atuais
                    string badBk = Path.Combine(Path.GetTempPath(), "clipora_badbk_" + Guid.NewGuid().ToString("N") + ".clipora");
                    try
                    {
                        File.WriteAllText(badBk, "<clipora-backup version=\"5\"><config>ThemePreset=3</config><templates>&lt;!DOCTYPE x [&lt;!ENTITY e \"a\"&gt;]&gt;&lt;clipora/&gt;</templates></clipora-backup>", System.Text.Encoding.UTF8);
                        bool badThrew = false;
                        try { st2.ImportBackup(badBk); } catch { badThrew = true; }
                        check("Backup corrompido faz rollback sem perder modelos",
                            badThrew && st2.Templates.Count == 1 && st2.Folders.Contains("Trabalho/VIP") && st2.Settings.ThemePreset == Theme.DefaultPreset);
                    }
                    finally { try { if (File.Exists(badBk)) File.Delete(badBk); } catch { } }

                    // Backup com caminhos UNC em SyncFolder/CaptureFolder deve rejeitar UNC
                    string uncBk = Path.Combine(Path.GetTempPath(), "clipora_uncbk_" + Guid.NewGuid().ToString("N") + ".clipora");
                    try
                    {
                        File.WriteAllText(uncBk, "<clipora-backup version=\"5\"><config>SyncFolder=\\\\attacker\\share\r\nCaptureFolder=\\\\attacker\\cap</config><templates>&lt;clipora versao=\"1\"/&gt;</templates></clipora-backup>", System.Text.Encoding.UTF8);
                        st2.ImportBackup(uncBk);
                        check("Backup rejeita SyncFolder/CaptureFolder UNC", st2.Settings.SyncFolder == "" && st2.Settings.CaptureFolder == "");
                    }
                    finally { try { if (File.Exists(uncBk)) File.Delete(uncBk); } catch { } }
                    check("ImageKey usa SHA-256 (FIPS)", ClipItem.ImageKey(new byte[] { 1, 2, 3 }).Length == 4 + 44);
                    check("Segredo detecta Bearer / npm_ / hf_",
                        Secrets.IsSecret("Bearer abcdefghijklmnop123456", "")
                        && Secrets.IsSecret("npm_1234567890abcdefghij1234", "")
                        && Secrets.IsSecret("hf_1234567890abcdefghij1234", ""));
                    check("SafeLocalDir aceita local e rejeita UNC/traversal",
                        Store.SafeLocalDir(@"C:\Clipora\Capturas").Length > 0
                        && Store.SafeLocalDir(@"\\srv\share") == ""
                        && Store.SafeLocalDir(@"C:\Clipora\..\Windows") == ""
                        && Store.SafeLocalDir(@"relativo\pasta") == "");
                    var tplCache = new Template { Name = "Saudação", Text = "Bom dia", Folder = "Geral" };
                    bool cacheHit1 = tplCache.SearchText.Contains("saudacao");
                    tplCache.Name = "Despedida";
                    check("Template.SearchText invalida ao editar", cacheHit1 && tplCache.SearchText.Contains("despedida") && !tplCache.SearchText.Contains("saudacao"));
                    check("LooksLikeCode detecta código e lida com texto > 4KB",
                        ClipTypes.LooksLikeCode("public class Demo { return 1; }")
                        && !ClipTypes.LooksLikeCode(new string('a', 6000)));
                    string badTplDir = Path.Combine(Path.GetTempPath(), "clipora_badtpl_" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        Directory.CreateDirectory(badTplDir);
                        using (var bw = new BinaryWriter(File.Create(Path.Combine(badTplDir, "modelos.dat"))))
                        {
                            bw.Write(0x544C434D); bw.Write(3); bw.Write(999999);
                        }
                        var stBad = new Store(badTplDir);
                        stBad.Load();
                        check("LoadTemplates rejeita contagem corrompida", stBad.Templates.Count == 0 && stBad.Folders.Count == 0);
                    }
                    finally { try { if (Directory.Exists(badTplDir)) Directory.Delete(badTplDir, true); } catch { } }
                    string portDir = Path.Combine(Path.GetTempPath(), "clipora_port_" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        Directory.CreateDirectory(portDir);
                        bool pFlag1, pFlag2;
                        string d1 = Store.ResolveDefaultDir(portDir, out pFlag1);
                        File.WriteAllText(Path.Combine(portDir, "portable.flag"), "1");
                        string d2 = Store.ResolveDefaultDir(portDir, out pFlag2);
                        check("Modo portátil detecta portable.flag e usa pasta Dados",
                            !pFlag1 && pFlag2 && d2 == Path.Combine(portDir, "Dados") && d1 != d2);
                    }
                    finally { try { if (Directory.Exists(portDir)) Directory.Delete(portDir, true); } catch { } }
                    check("Updater compara versões corretamente",
                        Updater.IsNewerVersion("v1.2.0", new Version(1, 1, 0))
                        && !Updater.IsNewerVersion("v1.1.0", new Version(1, 1, 0))
                        && !Updater.IsNewerVersion("v1.0.0", new Version(1, 1, 0)));
                    var editClip = new ClipItem { Kind = ClipKind.Text, Text = "Texto antigo" };
                    string oldKey = editClip.Key;
                    editClip.SetText("https://github.com/cwbffm/clipora");
                    check("ClipItem.SetText recalcula Key, Preview, SearchText e Type",
                        editClip.Key != oldKey && editClip.Preview.Contains("github.com")
                        && editClip.SearchText.Contains("cwbffm") && editClip.Type.Filter == "link");
                    string missingDoc = Path.Combine(Path.GetTempPath(), "clipora_missing_" + Guid.NewGuid().ToString("N") + ".txt");
                    string existingDoc = Path.Combine(Path.GetTempPath(), "clipora_existing_" + Guid.NewGuid().ToString("N") + ".txt");
                    try
                    {
                        File.WriteAllText(existingDoc, "ok");
                        var iconMissing = ClipTypes.FileIcon(missingDoc);
                        var iconExisting = ClipTypes.FileIcon(existingDoc);
                        check("FileIcon não contamina cache de extensão quando arquivo não existe", iconMissing == null && iconExisting != null);
                    }
                    finally { try { if (File.Exists(existingDoc)) File.Delete(existingDoc); } catch { } }
                }
                finally
                {
                    try { if (File.Exists(bkFile)) File.Delete(bkFile); } catch { }
                    try { if (Directory.Exists(bkDir1)) Directory.Delete(bkDir1, true); } catch { }
                    try { if (Directory.Exists(bkDir2)) Directory.Delete(bkDir2, true); } catch { }
                }
            }
            if (OcrService.IsAvailable)
            {
                using (var ob = new Bitmap(420, 100))
                {
                    using (var og = Graphics.FromImage(ob))
                    {
                        og.Clear(Color.White);
                        og.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        using (var of = new Font("Segoe UI", 30, FontStyle.Regular, GraphicsUnit.Pixel))
                            og.DrawString("TESTE OCR 2026", of, Brushes.Black, 20, 30);
                    }
                    string ocrOut = OcrService.ExtractText(ob) ?? "";
                    check("OCR offline extrai texto de imagem", ocrOut.IndexOf("TESTE", StringComparison.OrdinalIgnoreCase) >= 0 && ocrOut.Contains("2026"));
                }
            }
            // Acentos em fonte pequena de tela. Só faz sentido com o reconhecedor em português.
            if (OcrService.IsAvailable && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt")
            {
                string[] frases =
                {
                    "Não é possível concluir a operação.",
                    "Atenção: ação, informação e coração.",
                    "Você já pôde ver o avião às três?",
                    "A configuração padrão será aplicada após a reinicialização.",
                    "Serviços de manutenção: preço, endereço e licença.",
                    "As opções avançadas estão disponíveis no módulo principal."
                };
                Func<string, int, int, int, byte[]> desenhar = (texto, largura, altura, corpo) =>
                {
                    using (var img = new Bitmap(largura, altura))
                    using (var ms = new MemoryStream())
                    {
                        using (var ig = Graphics.FromImage(img))
                        using (var fonte = new Font("Calibri", corpo, FontStyle.Regular, GraphicsUnit.Pixel))
                        {
                            ig.Clear(Color.White);
                            TextRenderer.DrawText(ig, texto, fonte, new Point(6, 3), Color.Black, Color.White);
                        }
                        img.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                        return ms.ToArray();
                    }
                };
                Func<string, string, int> perdidos = (esperado, lido) =>
                {
                    int total = 0;
                    foreach (char ac in "áàâãéêíóôõúçÁÀÂÃÉÊÍÓÔÕÚÇ")
                        total += Math.Max(0, esperado.Split(ac).Length - (lido ?? "").Split(ac).Length);
                    return total;
                };
                string bloco = string.Join("\n", frases);
                byte[] pngBloco = desenhar(bloco, 900, 400, 11);
                using (var ms = new MemoryStream(pngBloco))
                using (var img = new Bitmap(ms))
                    check("OCR preserva acentos em captura grande", perdidos(bloco, OcrService.ExtractText(img)) <= 3);
                check("OCR do histórico preserva acentos", perdidos(bloco, OcrService.ExtractFromPng(pngBloco)) <= 3);
                check("OCR não encolhe imagem muito alta",
                    perdidos(bloco, OcrService.ExtractFromPng(desenhar(bloco, 900, 6000, 14))) <= 3);
                check("OCR preserva acentos em captura 4K",
                    perdidos(bloco, OcrService.ExtractFromPng(desenhar(bloco, 3840, 2160, 11))) <= 3);
                check("OCR preserva acentos em captura pouco menor que 1440p",
                    perdidos(bloco, OcrService.ExtractFromPng(desenhar(bloco, 2400, 1300, 11))) <= 3);
                check("OCR do histórico lê recorte de uma linha",
                    perdidos(frases[4], OcrService.ExtractFromPng(desenhar(frases[4], 320, 25, 11))) <= 1);
            }

            using (var rsa = new System.Security.Cryptography.RSACryptoServiceProvider(2048))
            {
                rsa.PersistKeyInCsp = false;
                var version = new Version(1, 2, 3);
                var hash = new string('a', 64);
                string publicKey = rsa.ToXmlString(false);
                var signature = rsa.SignData(AutomaticUpdate.ReleaseManifest(version, hash), "SHA256");
                check("Assinatura de atualização vincula versão e hash",
                    AutomaticUpdate.VerifyReleaseSignature(publicKey, version, hash, signature) &&
                    !AutomaticUpdate.VerifyReleaseSignature(publicKey, new Version(1, 2, 4), hash, signature) &&
                    !AutomaticUpdate.VerifyReleaseSignature(publicKey, version, new string('b', 64), signature));
            }

            // Transforms: casos de borda
            check("Transforms maiúsculas/minúsculas/título/frase",
                tx("MAIÚSCULAS", "olá ação") == "OLÁ AÇÃO" &&
                tx("minúsculas", "OLÁ AÇÃO") == "olá ação" &&
                tx("Primeira Letra De Cada Palavra", "olá mundo clipora") == "Olá Mundo Clipora" &&
                tx("Primeira letra da frase", "") == "" &&
                tx("Primeira letra da frase", "   ") == "   " &&
                tx("Primeira letra da frase", "  olá MUNDO") == "Olá mundo");
            check("Transforms linhas e espaços",
                tx("Em uma linha só (remover quebras)", "  a\r\n  b\n c  ") == "a b c" &&
                tx("Remover espaços extras", "  a   b\t\tc  ") == "a b c" &&
                tx("Remover linhas vazias", "a\r\n   \r\nb\n\nc") == "a\r\nb\r\nc" &&
                tx("Remover linhas duplicadas", "b\r\na\r\nb") == "b\r\na" &&
                tx("Ordenar linhas (A–Z)", "c\r\na\r\nb") == "a\r\nb\r\nc");
            check("Transforms listas, aspas, citação, acentos e números",
                tx("Lista com marcadores (•)", "x\r\n\r\ny") == "• x\r\n• y" &&
                tx("Lista numerada", "x\r\n\r\ny") == "1. x\r\n2. y" &&
                tx("Entre aspas “ ”", "oi") == "“oi”" &&
                tx("Citação (> no início)", "a\r\nb") == "> a\r\n> b" &&
                tx("Remover acentos", "São Paulo — Café!") == "Sao Paulo — Cafe!" &&
                tx("Só números", "(41) 99988-7766") == "41999887766");
            check("Transforms URL/Base64/JSON/Cor casos de borda",
                tx("Decodificar URL", tx("Codificar para URL", "a b+c")) == "a b+c" &&
                tx("Decodificar URL", "a+b%20c") == "a b c" &&
                tx("Decodificar URL", "%ZZ") == "%ZZ" &&
                tx("Decodificar Base64", "!!!invalido!!!") == "!!!invalido!!!" &&
                tx("Formatar JSON", "{\"s\":\"a{b}:[1,\\\"x\\\"]\",\"e\":{}}") == "{\r\n  \"s\": \"a{b}:[1,\\\"x\\\"]\",\r\n  \"e\": {}\r\n}" &&
                tx("Cor: HEX ⇄ RGB", "#0f8") == "rgb(0, 255, 136)" &&
                tx("Cor: HEX ⇄ RGB", "rgba(10, 20, 30, 0.5)") == "#0A141E" &&
                tx("Cor: HEX ⇄ RGB", "não é cor") == "não é cor" &&
                Transforms.CleanUrl("https://open.spotify.com/track/1?si=abc&t=2") == "https://open.spotify.com/track/1?t=2" &&
                Transforms.CleanUrl("https://www.youtube.com/watch?v=1&feature=share&pp=ygU") == "https://www.youtube.com/watch?v=1" &&
                Transforms.CleanUrl("https://site.com/p?utm_source=x") == "https://site.com/p" &&
                Transforms.CleanUrl("https://site.com/sem-query") == null &&
                Transforms.CleanUrl("https://site.com/?a=1 com espaco") == null);

            // ClipTypes e Secrets: casos de borda
            check("Secrets casos de borda",
                !Secrets.IsSecret(null, "") &&
                !Secrets.IsSecret("", "") &&
                Secrets.IsSecret("-----BEGIN RSA PRIVATE KEY-----\nMIIE...", "") &&
                Secrets.IsSecret("Bearer 1234567890abcdefg", "") &&
                !Secrets.IsSecret("Bearer curto", "") &&
                !Secrets.IsSecret("Bearer abc def ghij klmn opqr", "") &&
                !Secrets.IsSecret(new string('A', 301) + "a1!", "") &&
                !Secrets.IsSecret("0123456789abcdef0123456789abcdef", "") &&
                !Secrets.IsSecret("user@example.com!A1", "") &&
                Secrets.IsSecret("abcd", "KeePassXC") &&
                Secrets.IsSecret("654321", "WhatsApp Web") &&
                !Secrets.IsSecret("654321", "Bloco de Notas") &&
                Secrets.IsSecret("1234", "Google Chrome") &&
                Secrets.IsSecret("12345678", "Google Chrome") &&
                !Secrets.IsSecret("1234", "Excel") &&
                !Secrets.IsSecret("12345678", "Excel") &&
                !Secrets.IsSecret("123", "Google Chrome") &&
                !Secrets.IsSecret("123456789", "Google Chrome"));
            check("ClipTypes classificação de texto, arquivos e cores",
                new ClipItem { Sensitive = true, Text = "segredo" }.Type.Filter == "sensivel" &&
                new ClipItem { Kind = ClipKind.Image }.Type.Filter == "imagem" &&
                new ClipItem { Kind = ClipKind.Files, Text = @"C:\A\x.cs" + "\n" + @"C:\A\y.py" }.Type.Filter == "codigo" &&
                new ClipItem { Kind = ClipKind.Files, Text = @"C:\A\x.pdf" + "\n" + @"C:\A\y.mp3" }.Type.Filter == "arquivo" &&
                new ClipItem { Text = "www.clipora.app" }.Type.Filter == "link" &&
                new ClipItem { Text = "contato@clipora.app" }.Type.Filter == "email" &&
                new ClipItem { Text = "#0f8" }.Type.Swatch == Color.FromArgb(0, 255, 136) &&
                new ClipItem { Text = "R$ 1.234,56" }.Type.Filter == "texto" &&
                ClipTypes.ParseColor("7C6CF6") == Color.FromArgb(124, 108, 246) &&
                ClipTypes.ParseColor("123456").IsEmpty &&
                ClipTypes.ParseColor("rgb(300, 0, 0)").IsEmpty &&
                ClipTypes.IsImageExtension("foto.heic") &&
                !ClipTypes.IsImageExtension("doc.pdf") &&
                ClipTypes.Filters.All(f => !string.IsNullOrEmpty(ClipTypes.FilterGlyph(f[0])) && (f[0] == "" || !ClipTypes.FilterColor(f[0]).IsEmpty)));

            check("ClipTypes reconhece novos tipos de arquivo, nomes sem extensão e badges",
                ClipTypes.OfFile(@"C:\p\pkg.json").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\tsconfig.jsonc").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\data.jsonl").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\app.yaml").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\Cargo.toml").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\.env").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\.env.local").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\pom.xml").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\q.sql").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\schema.graphql").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\svc.proto").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\App.vue").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\Page.svelte").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\Index.astro").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\App.csproj").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\App.sln").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\Dockerfile").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\Makefile").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\.gitignore").Filter == "codigo" &&
                ClipTypes.OfFile(@"C:\p\cert.pem").Label == "CERT PEM" &&
                ClipTypes.OfFile(@"C:\p\ca.crt").Label == "CERT CRT" &&
                ClipTypes.OfFile(@"C:\p\id.pfx").Label == "CERT PFX" &&
                ClipTypes.OfFile(@"C:\p\vault.kdbx").Label == "CERT KDBX" &&
                ClipTypes.OfFile(@"C:\p\part.stl").Label == "3D STL" &&
                ClipTypes.OfFile(@"C:\p\mesh.obj").Label == "3D OBJ" &&
                ClipTypes.OfFile(@"C:\p\scene.glb").Label == "3D GLB" &&
                ClipTypes.OfFile(@"C:\p\model.blend").Label == "3D BLEND" &&
                ClipTypes.OfFile(@"C:\p\plan.dwg").Label == "3D DWG" &&
                ClipTypes.OfFile(@"C:\p\cut.dxf").Label == "3D DXF" &&
                ClipTypes.OfFile(@"C:\p\movie.srt").Filter == "documento" &&
                ClipTypes.OfFile(@"C:\p\caps.vtt").Filter == "documento" &&
                ClipTypes.OfFile(@"C:\p\net.har").Label == "LOG HAR" &&
                ClipTypes.OfFile(@"C:\p\cap.pcap").Label == "LOG PCAP" &&
                ClipTypes.OfFile(@"C:\p\sys.evtx").Label == "LOG EVTX" &&
                ClipTypes.OfFile(@"C:\p\a.zst").Filter == "compactado" &&
                ClipTypes.OfFile(@"C:\p\a.lz4").Filter == "compactado" &&
                ClipTypes.OfFile(@"C:\p\a.deb").Filter == "compactado" &&
                ClipTypes.OfFile(@"C:\p\a.rpm").Filter == "compactado" &&
                ClipTypes.OfFile(@"C:\p\a.dmg").Filter == "compactado" &&
                ClipTypes.OfFile(@"C:\p\iso.torrent").Label == "TORRENT" &&
                ClipTypes.FileBadge(@"C:\p\pkg.json") == "JSON" &&
                ClipTypes.FileBadge(@"C:\p\Dockerfile") == "DOCKER" &&
                ClipTypes.FileBadge(@"C:\p\Makefile") == "MAKE" &&
                ClipTypes.FileBadge(@"C:\p\.gitignore") == "GIT" &&
                ClipTypes.FileBadge(@"C:\p\.env.production") == "ENV" &&
                ClipTypes.FileBadge(@"C:\p\schema.graphql") == "GQL" &&
                ClipTypes.FileBadge(@"C:\p\iso.torrent") == "TOR" &&
                ClipTypes.IsShellIconPath(@"C:\p\app.exe") &&
                ClipTypes.IsShellIconPath(@"C:\p\app.lnk") &&
                ClipTypes.IsShellIconPath(@"C:\p\app.ico") &&
                !ClipTypes.IsShellIconPath(@"C:\p\pkg.json") &&
                !ClipTypes.IsShellIconPath(@"C:\p\Dockerfile"));

            // BackupProtection: bordas de criptografia, autenticação e formato
            {
                byte[] plainBk = System.Text.Encoding.UTF8.GetBytes("dados-backup-clipora-✓");
                byte[] encBk = BackupProtection.Encrypt(plainBk, "SenhaPortátil#2026");
                bool encEmptyBlocked = false, encNullBlocked = false;
                try { BackupProtection.Encrypt(plainBk, ""); } catch (ArgumentException) { encEmptyBlocked = true; }
                try { BackupProtection.Encrypt(plainBk, null); } catch (ArgumentException) { encNullBlocked = true; }
                bool emptyPassBlocked = false, truncBlocked = false, ivTamperBlocked = false, plainHeaderOk = false;
                try { BackupProtection.Decrypt(encBk, ""); } catch (InvalidDataException) { emptyPassBlocked = true; }
                try { BackupProtection.Decrypt(encBk.Take(encBk.Length - 5).ToArray(), "SenhaPortátil#2026"); } catch (InvalidDataException) { truncBlocked = true; }
                byte[] ivTampered = (byte[])encBk.Clone();
                ivTampered[20] ^= 0x55;
                try { BackupProtection.Decrypt(ivTampered, "SenhaPortátil#2026"); } catch (InvalidDataException) { ivTamperBlocked = true; }
                plainHeaderOk = !BackupProtection.IsEncrypted(new byte[] { 1, 2, 3 }) && BackupProtection.IsEncrypted(encBk);
                string bpDir = Path.Combine(Path.GetTempPath(), "clipora_bp_" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(bpDir);
                    string encFile = Path.Combine(bpDir, "enc.clipora");
                    string plainFile = Path.Combine(bpDir, "plain.clipora");
                    File.WriteAllBytes(encFile, encBk);
                    File.WriteAllText(plainFile, "<clipora-backup version=\"5\"/>");
                    check("BackupProtection roundtrip, IsEncryptedFile e rejeições",
                        encEmptyBlocked && encNullBlocked &&
                        plainHeaderOk && emptyPassBlocked && truncBlocked && ivTamperBlocked &&
                        BackupProtection.IsEncryptedFile(encFile) && !BackupProtection.IsEncryptedFile(plainFile) &&
                        BackupProtection.Decrypt(encBk, "SenhaPortátil#2026").SequenceEqual(plainBk));
                }
                finally { try { if (Directory.Exists(bpDir)) Directory.Delete(bpDir, true); } catch { } }
            }

            // Store: INI/config roundtrip, histórico Trim/Deduplicação, pastas/modelos XML
            {
                string stEdgeDir = Path.Combine(Path.GetTempPath(), "clipora_st_edge_" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(stEdgeDir);
                    var s1 = new Store(stEdgeDir);
                    s1.Settings.MaxItems = 12;
                    s1.Settings.Language = "fr";
                    s1.Settings.PlainMods = Native.MOD_CONTROL | Native.MOD_SHIFT;
                    s1.Settings.PlainKey = 0x50;
                    s1.Settings.MenuItems = 35;
                    s1.Settings.MaxAgeDays = 7;
                    s1.Settings.IgnoreApps = "App1;App2";
                    s1.Settings.MenuPosition = new Point(123, 456);
                    s1.Settings.SideTypes = "texto,link";
                    s1.SaveSettings();

                    var s2 = new Store(stEdgeDir);
                    s2.Load();
                    check("INI config roundtrip preserva tipos e MenuPosition",
                        s2.Settings.MaxItems == 12 && s2.Settings.Language == "fr" &&
                        s2.Settings.PlainMods == (Native.MOD_CONTROL | Native.MOD_SHIFT) && s2.Settings.PlainKey == 0x50 &&
                        s2.Settings.MenuItems == 35 && s2.Settings.MaxAgeDays == 7 &&
                        s2.Settings.IgnoreApps == "App1;App2" &&
                        s2.Settings.MenuPosition.HasValue && s2.Settings.MenuPosition.Value == new Point(123, 456) &&
                        s2.Settings.SideTypes == "texto,link");

                    File.WriteAllText(Path.Combine(stEdgeDir, "config.ini"), s2.SettingsText() + "\r\nMaxItems=nao_numero\r\nMenuPosition=invalido\r\n");
                    var s3 = new Store(stEdgeDir);
                    s3.Load();
                    check("INI tolera valores inválidos sem falhar", s3.Settings.MaxItems == 12);

                    s2.Settings.MaxItems = 2;
                    s2.AddClipboardItem(new ClipItem { Text = "primeiro" });
                    s2.AddClipboardItem(new ClipItem { Text = "fixo", Pinned = true });
                    s2.AddClipboardItem(new ClipItem { Text = "segundo" });
                    s2.AddClipboardItem(new ClipItem { Text = "terceiro" });
                    s2.AddClipboardItem(new ClipItem { Text = "primeiro" }); // duplicado move para o topo
                    check("AddClipboardItem deduplica e Trim preserva fixados",
                        s2.History[0].Text == "primeiro" && s2.History.Any(h => h.Pinned && h.Text == "fixo") &&
                        s2.History.Count(h => !h.Pinned) <= s2.Settings.MaxItems);

                    var sTpl = new Store(Path.Combine(stEdgeDir, "tpl_only"));
                    sTpl.EnsureFolder("Trab/Sub");
                    sTpl.Templates.Add(new Template { Name = "M1", Text = "T1", Folder = "Trab/Sub", Abbrev = ";m1" });
                    sTpl.RenameFolder("Trab", "Trabalho");
                    bool renamedOk = sTpl.Folders.Contains("Trabalho/Sub") && sTpl.Templates[0].Folder == "Trabalho/Sub" && sTpl.CountIn("Trabalho") == 1;
                    string xmlExport = Path.Combine(stEdgeDir, "modelos.xml");
                    sTpl.ExportTemplates(xmlExport);
                    sTpl.DeleteFolder("Trabalho");
                    bool deletedOk = !sTpl.Folders.Contains("Trabalho/Sub") && sTpl.Templates.Count == 0;
                    int xmlImp = sTpl.ImportTemplates(xmlExport);
                    check("Pastas Rename/Delete", renamedOk && deletedOk);
                    check("Export/ImportTemplates XML roundtrip",
                        xmlImp == 1 && sTpl.Folders.Contains("Trabalho/Sub") && sTpl.Templates.Count == 1 && sTpl.Templates[0].Abbrev == ";m1");
                }
                finally { try { if (Directory.Exists(stEdgeDir)) Directory.Delete(stEdgeDir, true); } catch { } }
            }

            // Expander + ExpandTemplate placeholders
            {
                int cbNone, cbCrLf;
                string eEmpty = Store.ExpandTemplate("", "x", out cbNone);
                string eCrLf = Store.ExpandTemplate("A{cursor}B\r\nC", "", out cbCrLf);
                string eDates = Store.ExpandTemplate("{data}|{hora}|{datahora}|{diasemana}|{area}-{area}", "OK");
                check("ExpandTemplate placeholders e normalização CRLF",
                    eEmpty == "" && cbNone == 0 && eCrLf == "AB\r\nC" && cbCrLf == 3 &&
                    !eDates.Contains("{data}") && !eDates.Contains("{hora}") && !eDates.Contains("{diasemana}") && eDates.EndsWith("OK-OK"));

                using (var hostCtrl = new Control())
                using (var expander = new Expander(hostCtrl))
                {
                    expander.Load(new[]
                    {
                        new Template { Name = "vazio", Abbrev = "" },
                        new Template { Name = "curto", Abbrev = "a" },
                        new Template { Name = "ok1", Abbrev = ";ok", Text = "Primeiro" },
                        new Template { Name = "dup", Abbrev = ";ok", Text = "Segundo" },
                        new Template { Name = "ok2", Abbrev = ";oi", Text = "Terceiro" }
                    });
                    check("Expander.Load filtra abreviações curtas e duplicadas", expander.Count == 2);
                }
            }

            // I18n: paridade nos 10 idiomas e funções auxiliares
            {
                string savedLang = I18n.ActiveLang;
                bool codesOk = I18n.Codes.Length == 11 && I18n.Labels.Length == 11;
                int expectedKeys = I18n.KeyCount("en");
                bool parityOk = expectedKeys >= 200;
                for (int i = 2; i < I18n.Codes.Length; i++)
                {
                    if (I18n.KeyCount(I18n.Codes[i]) != expectedKeys) parityOk = false;
                }
                I18n.SetLang("en");
                string retrEs = I18n.Retranslate("Settings", "en");
                I18n.SetLang("es");
                string retrFromEn = I18n.Retranslate("Settings", "en");
                string retrUnknown = I18n.Retranslate("TextoLivreSemChave", "en");
                string[] newKeys = new[]
                {
                    "Senha do backup (opcional)", "Confirme a senha do backup", "As senhas não coincidem.",
                    "Senha do backup", "Senha incorreta ou backup danificado.", "Lista", "Símbolo",
                    "Verificação da assinatura da atualização"
                };
                bool newKeysOk = true;
                foreach (string code in I18n.Codes.Skip(2))
                {
                    I18n.SetLang(code);
                    foreach (string nk in newKeys)
                    {
                        string tr = I18n.T(nk);
                        if (string.IsNullOrEmpty(tr) || (code == "en" && tr == nk)) newKeysOk = false;
                    }
                }
                I18n.SetLang(savedLang);
                check("I18n paridade nos 10 idiomas, Retranslate e ResolveSystemLanguage",
                    codesOk && parityOk && newKeysOk && retrEs == "Settings" && retrFromEn == "Configuración" && retrUnknown == "TextoLivreSemChave" &&
                    I18n.IndexOf("inexistente") == 0 &&
                    I18n.ResolveSystemLanguage(new[] { "es-MX" }) == "es" &&
                    I18n.ResolveSystemLanguage(new[] { "de-AT" }) == "de" &&
                    I18n.ResolveSystemLanguage(new[] { "zh-TW" }) == "zh" &&
                    I18n.ResolveSystemLanguage(new[] { "it-CH" }) == "it" &&
                    I18n.ResolveSystemLanguage(new[] { "ru-RU" }) == "ru" &&
                    I18n.ResolveSystemLanguage(new[] { "ja-JP" }) == "ja" &&
                    I18n.ResolveSystemLanguage(new string[0]) == "en");
            }

            // Theme: Blend, Scale, FontScale, RowH, OnAccent e Previews
            {
                float savedScale = Theme.Scale;
                int savedTextSize = Theme.TextSize;
                bool savedCompact = Theme.Compact;
                try
                {
                    Theme.SetScale(0.5f); // deve limitar no mínimo 1.0
                    bool minScaleOk = Math.Abs(Theme.Scale - 1f) < 0.001f && Theme.S(10) == 10;
                    Theme.SetScale(1.5f);
                    bool scaleOk = Math.Abs(Theme.Scale - 1.5f) < 0.001f && Theme.S(10) == 15 && Math.Abs(Theme.Sf(10f) - 15f) < 0.01f;
                    Theme.TextSize = 0; float fs0 = Theme.FontScale;
                    Theme.TextSize = 2; float fs2 = Theme.FontScale;
                    Theme.Compact = true; int rCompact = Theme.RowH;
                    Theme.Compact = false; int rFull = Theme.RowH;
                    bool blendOk = Theme.Blend(Color.Black, Color.White, 0f).ToArgb() == Color.Black.ToArgb() &&
                        Theme.Blend(Color.Black, Color.White, 1f).ToArgb() == Color.White.ToArgb() &&
                        Theme.Blend(Color.Black, Color.White, 0.5f).R == 127;
                    bool previewOk = Theme.PresetNames.Keys.All(p =>
                        !Theme.PresetPreviewBg(p).IsEmpty && !Theme.PresetPreviewSurface(p).IsEmpty &&
                        !Theme.PresetPreviewBorder(p).IsEmpty && !Theme.PresetPreviewAccent(p).IsEmpty &&
                        !Theme.PresetPreviewText(p).IsEmpty) &&
                        Theme.PresetPreviewBg(999) == Theme.PresetPreviewBg(Theme.DefaultPreset);
                    bool contrastOk = Theme.Contrast(Color.Black, Color.White) >= 20.9 &&
                        Math.Abs(Theme.Contrast(Color.Gray, Color.Gray) - 1.0) < 0.01 &&
                        !Theme.OnAccent.IsEmpty && Theme.Contrast(Theme.OnAccent, Theme.AccentDim) >= 4.0;
                    check("Theme Blend, Scale, FontScale, RowH, Previews e Contrast",
                        minScaleOk && scaleOk && fs0 < 1f && fs2 > 1f && rCompact < rFull && blendOk && previewOk && contrastOk);
                }
                finally
                {
                    Theme.TextSize = savedTextSize;
                    Theme.Compact = savedCompact;
                    Theme.SetScale(savedScale);
                }
            }
            // SettingsForm embutido: UpdateDirtyState habilita Salvar ao alterar Material (Acrylic) ou Tema (ThemePreset)
            {
                string cfgDir = Path.Combine(Path.GetTempPath(), "clipora_cfg_dirty_" + Guid.NewGuid().ToString("N"));
                int savedPreset = Theme.Preset, savedAccent = Theme.AccentChoice, savedCustomAccent = Theme.CustomAccent.ToArgb();
                ThemeMode savedMode = Theme.Mode;
                try
                {
                    Directory.CreateDirectory(cfgDir);
                    var cfgStore = new Store(cfgDir);
                    cfgStore.Load();
                    using (var host = new PopupForm(cfgStore))
                    using (var sf = new SettingsForm(cfgStore))
                    {
                        host.Opacity = 0;
                        host.Show();
                        host.ShowEmbedded(sf);
                        Application.DoEvents();

                        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                        var okBtn = (DarkButton)typeof(SettingsForm).GetField("_ok", flags).GetValue(sf);
                        var acrylic = (Segmented)typeof(SettingsForm).GetField("_acrylic", flags).GetValue(sf);
                        var presets = (PresetPicker)typeof(SettingsForm).GetField("_presets", flags).GetValue(sf);
                        var hasChangesProp = typeof(SettingsForm).GetProperty("HasChanges", flags);

                        bool initialClean = sf.DlgOwner == host && !sf.Visible && !okBtn.Enabled && !(bool)hasChangesProp.GetValue(sf, null);
                        int origAcrylic = acrylic.Selected;
                        acrylic.Selected = origAcrylic == 0 ? 1 : 0;
                        sf.UpdateDirtyState();
                        bool acrylicDirty = (bool)hasChangesProp.GetValue(sf, null) && okBtn.Enabled;

                        acrylic.Selected = origAcrylic;
                        sf.UpdateDirtyState();
                        bool revertedClean = !(bool)hasChangesProp.GetValue(sf, null) && !okBtn.Enabled;

                        int origPreset = presets.Selected;
                        presets.Selected = origPreset == 0 ? 2 : 0;
                        sf.UpdateDirtyState();
                        bool presetDirty = (bool)hasChangesProp.GetValue(sf, null) && okBtn.Enabled;

                        sf.Finish(false);
                        Application.DoEvents();
                        var watchField = typeof(SettingsForm).GetField("_dirtyWatch", flags).GetValue(sf);

                        check("SettingsForm embutido atualiza Salvar/HasChanges ao alterar Acrylic e ThemePreset",
                            initialClean && acrylicDirty && revertedClean && presetDirty && watchField == null);
                    }
                }
                finally
                {
                    Theme.Mode = savedMode;
                    Theme.Preset = savedPreset;
                    Theme.AccentChoice = savedAccent;
                    Theme.CustomAccent = Color.FromArgb(savedCustomAccent);
                    Theme.Apply();
                    try { if (Directory.Exists(cfgDir)) Directory.Delete(cfgDir, true); } catch { }
                }
            }
            Console.WriteLine("Resultado: " + passed + " passou, " + failed + " falhou.");
            return failed == 0 ? 0 : 1;
        }

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--preview") { Preview.Run(args[1]); return 0; }
            if (args.Length >= 1 && args[0] == "--selftest") return SelfTest();

            if (args.Length > 0 && args[0] == "--apply-update") return AutomaticUpdate.Apply(args);

            bool created;
            using (var mutex = new Mutex(true, "Clipora_SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("O Clipora já está aberto. Procure o ícone perto do relógio ou use o atalho.", "Clipora",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Native.EnableDpiAwareness();
                Theme.Init();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // erros da interface: registra e o Clipora continua aberto
                try { Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); } catch (InvalidOperationException) { }
                Application.ThreadException += (s, e) => CrashLog.Write("ERRO", e.Exception);
                // erros fora da thread da interface fecham o processo: ficam registrados antes
                AppDomain.CurrentDomain.UnhandledException += (s, e) => CrashLog.Write(e.IsTerminating ? "FATAL" : "ERRO", e.ExceptionObject as Exception);
                System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { CrashLog.Write("ERRO em tarefa", e.Exception); e.SetObserved(); };
                Application.Run(new App());
                CrashLog.EndSession();
            }
            return 0;
        }
    }

    internal static class SelfTestHost { }

    /// <summary>Gera imagens da interface com dados de exemplo (usado para conferência).</summary>
    internal static class Preview
    {
        static void Shot(Rectangle r, string file)
        {
            using (var b = new Bitmap(r.Width, r.Height))
            {
                using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                b.Save(file, ImageFormat.Png);
            }
        }

        static void QuickMenuShots(Store store, string outDir)
        {
            var qm = new QuickMenu(store);
            for (int sz = 0; sz < 4; sz += 2)
            {
                store.Settings.MenuWidthPx = sz == 0 ? 360 : 560; store.Settings.MenuHeightPx = sz == 0 ? 0 : 700; store.Settings.MenuFontPx = sz == 0 ? 13 : 18; store.Settings.MenuItems = sz == 0 ? 5 : 20;
                qm.Show(new Point(40, 30));
                for (int i = 0; i < 5; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                var m = qm.MenuForTest;
                Console.WriteLine("menu " + sz + ": " + m.Bounds + " itens=" + m.Items.Count);
                var grow = m.Bounds; grow.Inflate(4, 4);
                // abre Modelos › Trabalho e Emojis › Smileys para a foto
                var tm = m.Items.OfType<ToolStripMenuItem>().FirstOrDefault(x => (x.Tag as string) == (sz == 0 ? "Modelos" : "Emojis"));
                Rectangle all = grow;
                if (tm != null)
                {
                    tm.Select(); tm.ShowDropDown();
                    for (int i = 0; i < 5; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                    all = Rectangle.Union(all, tm.DropDown.Bounds);
                    var sub = tm.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(x => x.HasDropDownItems);
                    if (sub != null)
                    {
                        sub.Select(); sub.ShowDropDown();
                        for (int i = 0; i < 8; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                        all = Rectangle.Union(all, sub.DropDown.Bounds);
                    }
                }
                all.Inflate(6, 6); all.Intersect(new Rectangle(0, 0, 1600, 1000));
                Shot(all, Path.Combine(outDir, "menu_" + sz + ".png"));
                var pnl = typeof(QuickMenu).GetField("_panel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(qm) as EmojiPanel;
                if (pnl != null)
                {
                    pnl.SetQuery("coração");
                    for (int i = 0; i < 6; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                    Shot(all, Path.Combine(outDir, "menu_busca.png"));
                    pnl.SetQuery("");
                    for (int i = 0; i < 4; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
                    Shot(all, Path.Combine(outDir, "tom_antes.png"));
                    pnl.SelectTone(5);
                    for (int i = 0; i < 6; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                    Shot(all, Path.Combine(outDir, "tom_depois.png"));
                    Console.WriteLine("tom salvo=" + store.Settings.SkinTone);
                }
                qm.Close();
                for (int i = 0; i < 5; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
            }
            // validação: soltar o Alt / troca de foco não podem fechar o menu; Esc e clicar fora fecham
            qm.Show(new Point(40, 30));
            for (int i = 0; i < 5; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
            var mm = (QuickMenu.DarkMenu)qm.MenuForTest;
            mm.Close(ToolStripDropDownCloseReason.Keyboard); Application.DoEvents();
            Console.WriteLine("após Alt (teclado): aberto=" + mm.Visible);
            mm.Close(ToolStripDropDownCloseReason.AppFocusChange); Application.DoEvents();
            Console.WriteLine("após troca de foco ao abrir: aberto=" + mm.Visible);
            mm.EscPressed = true; mm.Close(ToolStripDropDownCloseReason.Keyboard); Application.DoEvents();
            Console.WriteLine("após Esc: aberto=" + mm.Visible);
            qm.Show(new Point(40, 30)); Application.DoEvents();
            mm = (QuickMenu.DarkMenu)qm.MenuForTest;
            mm.Close(ToolStripDropDownCloseReason.AppClicked); Application.DoEvents();
            Console.WriteLine("após clicar fora: aberto=" + mm.Visible);
            store.Settings.MenuWidthPx = 0; store.Settings.MenuHeightPx = 0; store.Settings.MenuFontPx = 0;
        }

        public static void Run(string outDir)
        {
            float scale;
            if (!float.TryParse(Environment.GetEnvironmentVariable("PREVIEW_SCALE"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out scale)) scale = 1.25f;
            Theme.Scale = scale;
            CrashLog.Muted = true;
            Application.EnableVisualStyles();
            // sem laço de mensagens, o DoEvents tira o contexto e as continuações assíncronas cairiam em outra thread
            WindowsFormsSynchronizationContext.AutoInstall = false;
            System.Threading.SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            Directory.CreateDirectory(outDir);
            var dir = Path.Combine(Path.GetTempPath(), "clcl_preview");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var store = new Store(dir);
            store.Load();
            var now = DateTime.Now;
            var img = new Bitmap(320, 200);
            using (var g = Graphics.FromImage(img))
            using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 320, 200), Color.SteelBlue, Color.MediumPurple, 30f))
                g.FillRectangle(br, 0, 0, 320, 200);
            store.History.Add(new ClipItem { Text = "SELECT * FROM clientes WHERE ativo = 1\nORDER BY nome;\n\n-- revisar índices { id; nome; }", Time = now.AddMinutes(-50), Source = "Visual Studio Code", Pinned = true });
            store.History.Add(new ClipItem { Text = "Reunião confirmada para quinta às 15h — sala 2. Levar o orçamento revisado e o contrato assinado.", Time = now.AddSeconds(-20), Source = "WhatsApp" });
            store.History.Add(new ClipItem { Text = "https://exemplo.com.br/relatorio-2026", Time = now.AddMinutes(-4), Source = "Google Chrome" });
            store.History.Add(new ClipItem { Kind = ClipKind.Image, ImagePng = Store.ToPng(img), ImageW = 1920, ImageH = 1080, Time = now.AddMinutes(-12), Source = "Ferramenta de Captura" });
            store.History.Add(new ClipItem { Kind = ClipKind.Files, Text = @"C:\Users\Voce\Documents\orcamento.xlsx" + "\n" + @"C:\Users\Voce\Documents\contrato.pdf", Time = now.AddHours(-3), Source = "Explorador de Arquivos" });
            store.History.Add(new ClipItem { Text = "Abc!2345xyz", Time = now.AddMinutes(-1), Source = "Navegador", Sensitive = true, Expires = now.AddMinutes(4) });
            store.History.Add(new ClipItem { Text = "#7C6CF6", Time = now.AddHours(-5), Source = "Figma" });
            store.History.Add(new ClipItem { Text = "contato@exemplo.com.br", Time = now.AddHours(-6), Source = "Outlook" });
            store.History.Add(new ClipItem { Kind = ClipKind.Files, Text = @"C:\Users\Voce\Videos\apresentacao.mp4", Time = now.AddHours(-7), Source = "Explorador de Arquivos" });
            store.History.Add(new ClipItem { Kind = ClipKind.Files, Text = @"C:\Users\Voce\Documents\relatorio.pdf", Time = now.AddHours(-8), Source = "Explorador de Arquivos" });
            store.History.Add(new ClipItem { Text = "R$ 1.250,90", Time = now.AddHours(-9), Source = "Excel" });
            store.History.Add(new ClipItem { Kind = ClipKind.Files, Text = @"C:\Users\Voce\Documents\proposta.docx" + "\n" + @"C:\Users\Voce\Documents\custos.xlsx", Time = now.AddHours(-10), Source = "Explorador de Arquivos" });
            store.History.Add(new ClipItem { Text = @"C:\Users\Voce\Documents\notas da reuniao.txt", Time = now.AddHours(-11), Source = "Explorador de Arquivos" });
            store.History.Add(new ClipItem { Kind = ClipKind.Files, Text = @"C:\Users\Voce\Downloads\fotos.zip", Time = now.AddHours(-12), Source = "Explorador de Arquivos" });
            store.History.Add(new ClipItem { Kind = ClipKind.Files, Text = @"C:\Users\Voce\Music\podcast.mp3", Time = now.AddHours(-13), Source = "Explorador de Arquivos" });
            store.History.Add(new ClipItem { Text = "Maria Souza — Financeiro", Time = now.AddDays(-1), Source = "Outlook" });
            store.EnsureFolder("Trabalho/E-mails");
            store.EnsureFolder("Pessoal");
            store.Templates.Add(new Template { Name = "Bom dia, equipe", Text = "Bom dia, pessoal!\r\nSegue a pauta de {diasemana}:", Folder = "", Abbrev = ";bd", HotMods = 3, HotKey = 0x31 });
            store.Templates.Add(new Template { Name = "Endereço de entrega", Text = "Rua Exemplo, 123 — São Paulo/SP", Folder = "" });
            store.Templates.Add(new Template { Name = "Resposta padrão", Text = "Olá! Recebi sua mensagem e retorno até {hora}.", Folder = "Trabalho/E-mails" });
            store.Settings.RecentEmojis = "👍|😂|❤️|🔥|🙏|😊|🎉|✅";
            store.Settings.SkinTone = 3;

            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                Theme.Preset = store.Settings.ThemePreset = mode == ThemeMode.Dark ? 2 : 3; store.Settings.Acrylic = Theme.AcrylicLevel = 0; Theme.Apply();
                string tag = mode == ThemeMode.Dark ? "escuro" : "claro";
                var pop = new PopupForm(store);
                for (int tab = 0; tab < 4; tab++)
                {
                    store.Settings.LastTab = tab;
                    pop.ShowAt(new Point(200, 100), false);
                    Application.DoEvents();
                    Save(pop, Path.Combine(outDir, tag + "_aba" + tab + ".png"));
                }
                // seleção múltipla
                store.Settings.LastTab = 0;
                pop.ShowAt(new Point(200, 100), false);
                var hl = (ItemList)typeof(PopupForm).GetField("_history", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pop);
                hl.Multi.Clear(); hl.Multi.Add(hl.Items[3]); hl.Multi.Add(hl.Items[2]); hl.Multi.Add(hl.Items[7]);
                typeof(PopupForm).GetMethod("SyncPreview", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(pop, null);
                hl.Invalidate(); Application.DoEvents();
                Save(pop, Path.Combine(outDir, tag + "_multi.png"));
                pop.Hide();
                // captura estilo Lightshot
                var fake = new Bitmap(1280, 760);
                using (var g = Graphics.FromImage(fake))
                {
                    using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 1280, 760), Color.FromArgb(0x1E, 0x3A, 0x8A), Color.FromArgb(0x0F, 0x76, 0x6E), 35f)) g.FillRectangle(br, 0, 0, 1280, 760);
                    g.FillRectangle(Brushes.White, 160, 90, 760, 520);
                    g.FillRectangle(new SolidBrush(Color.FromArgb(0xF1, 0xF3, 0xF5)), 160, 90, 760, 44);
                    using (var f = new Font("DejaVu Sans", 22)) g.DrawString("Relatório de vendas — Novembro", f, Brushes.Black, 190, 160);
                    for (int i = 0; i < 6; i++) g.FillRectangle(new SolidBrush(Color.FromArgb(0x2F + i * 25, 0x80, 0xED)), 220 + i * 100, 520 - i * 45, 64, 60 + i * 45);
                }
                var ov0 = new SnipOverlay(fake, new Rectangle(0, 0, 1280, 760), store, new List<Rectangle> { new Rectangle(160, 90, 760, 520) });
                ov0.Bounds = new Rectangle(0, 0, 1280, 760);
                ov0.DemoHover(new Point(430, 300));
                ov0.Show(); Application.DoEvents(); ov0.Invalidate(); Application.DoEvents();
                Save(ov0, Path.Combine(outDir, tag + "_captura_selecao.png"));
                ov0.Hide();
                var ov = new SnipOverlay(fake, new Rectangle(0, 0, 1280, 760), store);
                ov.Bounds = new Rectangle(0, 0, 1280, 760);
                ov.DemoState(new Rectangle(180, 120, 700, 450));
                ov.Show(); Application.DoEvents(); ov.Invalidate(); Application.DoEvents();
                Save(ov, Path.Combine(outDir, tag + "_captura.png"));
                ov.Hide();
                var sf = new SettingsForm(store);
                sf.Show(); Application.DoEvents();
                Save(sf, Path.Combine(outDir, tag + "_config.png"));
                sf.Hide();
            }
            // acrílico + temas prontos
            var wall = new Bitmap(1600, 1000);
            using (var g = Graphics.FromImage(wall))
            {
                using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 1600, 1000), Color.FromArgb(0xFF, 0x7A, 0x59), Color.FromArgb(0x2B, 0x59, 0xC3), 35f)) g.FillRectangle(br, 0, 0, 1600, 1000);
                g.FillEllipse(new SolidBrush(Color.FromArgb(0x34, 0xD3, 0x99)), 150, 120, 420, 420);
                g.FillEllipse(new SolidBrush(Color.FromArgb(0xFB, 0xBF, 0x24)), 520, 380, 300, 300);
                g.FillRectangle(Brushes.White, 60, 620, 500, 260);
            }
            store.Settings.LastTab = 0;
            foreach (int preset in Theme.PresetNames.Keys)
            {
                Theme.Mode = ThemeMode.Dark; Theme.Preset = preset; Theme.AccentChoice = 0; Theme.Apply();
                var pp = new PopupForm(store);
                pp.ShowAt(new Point(200, 100), false);
                using (var crop = wall.Clone(new Rectangle(100, 100, pp.Width, pp.Height), wall.PixelFormat)) pp.PreviewBackdrop(crop, 1);
                Application.DoEvents();
                Save(pp, Path.Combine(outDir, "tema_" + preset + ".png"));
                pp.Hide();
            }
            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                for (int level = 0; level <= 3; level++)
                {
                    Theme.Preset = store.Settings.ThemePreset = mode == ThemeMode.Dark ? 2 : 3; Theme.AccentChoice = 0; Theme.Apply();
                    var pa = new PopupForm(store);
                    pa.ShowAt(new Point(200, 100), false);
                    using (var crop = wall.Clone(new Rectangle(100, 100, pa.Width, pa.Height), wall.PixelFormat)) pa.PreviewBackdrop(crop, level);
                    Application.DoEvents();
                    Save(pa, Path.Combine(outDir, "acrilico_" + (mode == ThemeMode.Dark ? "escuro" : "claro") + "_" + level + ".png"));
                    pa.Hide();
                }
            Theme.Preset = 0; Theme.Mode = ThemeMode.Dark; Theme.Apply();
            store.Settings.Acrylic = Environment.GetEnvironmentVariable("PREVIEW_ACRYLIC") == "3" ? 3 : 1; Theme.AcrylicLevel = store.Settings.Acrylic;
            // fundo liso atrás do menu: a foto copia a tela e não pode levar junto as janelas do usuário
            using (var backdrop = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = true, StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(0, 0, 1600, 1000), BackColor = Color.FromArgb(0x60, 0x60, 0x68) })
            {
                backdrop.Show(); Application.DoEvents();
                QuickMenuShots(store, outDir);
            }
            // painel de emojis/símbolos do Alt+C: modo Símbolos com a coluna de categorias estreita e larga
            foreach (int cw in new[] { 46, 200 })
            {
                var host = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
                var ep = new EmojiPanel(store, 1f, 2, new Size(1600, 1000));
                host.ClientSize = ep.Size; host.Controls.Add(ep);
                host.Show(); Application.DoEvents();
                var catsField = typeof(EmojiPanel).GetField("_categoryWidth", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                catsField.SetValue(ep, Theme.S(cw));
                typeof(EmojiPanel).GetMethod("LayoutCatalog", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(ep, null);
                for (int i = 0; i < 5; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
                Save(host, Path.Combine(outDir, "painel_simbolos_" + cw + ".png"));
                host.Close();
            }
            if (I18n.Misses != null) { var dump = new List<string>(); lock (I18n.Misses) dump.AddRange(I18n.Misses); File.WriteAllLines(Path.Combine(outDir, "i18n_misses_menu.txt"), dump.ToArray()); }
            if (Environment.GetEnvironmentVariable("ONLY_MENU") == "1") return;
            // configurações dentro da janela + filtros em janela estreita e larga
            foreach (int pw in new[] { 900, 1300 })
            {
                store.Settings.PopupW = pw; store.Settings.PopupH = 680; store.Settings.LastTab = 0;
                var pe = new PopupForm(store);
                pe.ShowAt(new Point(100, 60), false);
                using (var crop = wall.Clone(new Rectangle(0, 0, Math.Min(1600, pe.Width), Math.Min(1000, pe.Height)), wall.PixelFormat)) pe.PreviewBackdrop(crop, 1);
                Application.DoEvents();
                Save(pe, Path.Combine(outDir, "janela_" + pw + ".png"));
                if (pw == 1300)
                {
                    // Configurações pré-montadas em tamanho pequeno, embutidas numa janela larga, trocando o idioma ao vivo
                    var swT = System.Diagnostics.Stopwatch.StartNew();
                    var warm = new SettingsForm(store); long tNew = swT.ElapsedMilliseconds; warm.CreateControl(); long tCreate = swT.ElapsedMilliseconds;
                    pe.ShowEmbedded(warm); long tEmbed = swT.ElapsedMilliseconds; Application.DoEvents(); long tPaint = swT.ElapsedMilliseconds;
                    Console.WriteLine("TEMPO config: construir=" + tNew + "ms criar=" + (tCreate - tNew) + "ms embutir=" + (tEmbed - tCreate) + "ms pintar=" + (tPaint - tEmbed) + "ms");
                    var langBox = (ThemeChoice)typeof(SettingsForm).GetField("_lang", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(warm);
                    langBox.SelectedIndex = 1; Application.DoEvents();
                    Save(pe, Path.Combine(outDir, "larga_config_pt.png"));
                    langBox.SelectedIndex = 3; Application.DoEvents();
                    Save(pe, Path.Combine(outDir, "larga_config_en.png"));
                    warm.Finish(false); Application.DoEvents(); Application.DoEvents();
                    I18n.SetLang("auto");
                }
                if (pw == 1300)
                    for (int tab = 2; tab <= 3; tab++)
                    {
                        var tabsField = (TabStrip)typeof(PopupForm).GetField("_tabs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pe);
                        tabsField.Selected = tab; Application.DoEvents(); Application.DoEvents();
                        Save(pe, Path.Combine(outDir, "janela_1300_aba" + tab + ".png"));
                    }
                if (pw == 900)
                {
                    // Rodapé de status em todos os idiomas, largo e estreito: nada pode sair cortado com reticências
                    string langBefore = I18n.Lang;
                    foreach (var code in I18n.Codes)
                    {
                        if (code == "auto") continue;
                        I18n.SetLang(code);
                        foreach (int sw in new[] { 1180, 640 })
                            using (var strip = new StatusStrip { Width = sw, Hotkey = "Alt+C", CaptureKey = "Print Screen" })
                                Save(strip, Path.Combine(outDir, "rodape_" + code + "_" + sw + ".png"));
                    }
                    I18n.SetLang(langBefore);
                }
                if (pw == 900)
                {
                    var swT = System.Diagnostics.Stopwatch.StartNew();
                    var sfe = new SettingsForm(store);
                    Console.WriteLine("tempo: criar configurações " + swT.ElapsedMilliseconds + " ms"); swT.Restart();
                    bool closedEvt = false;
                    pe.SettingsClosed += x => closedEvt = true;
                    pe.ShowEmbedded(sfe);
                    Application.DoEvents();
                    Console.WriteLine("tempo: embutir e desenhar " + swT.ElapsedMilliseconds + " ms");
                    Save(pe, Path.Combine(outDir, "opcoes_embutidas.png"));
                    // valida: trocar de página, salvar e voltar ao histórico
                    var navE = (SideNav)typeof(SettingsForm).GetField("_nav", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(sfe);
                    for (int pg = 0; pg < 7; pg++) { navE.Selected = pg; Application.DoEvents(); Save(pe, Path.Combine(outDir, "opcoes_pagina" + pg + ".png")); }
                    if (I18n.Misses != null)
                    {
                        // textos visíveis que parecem português com o idioma em inglês (não passaram pela tradução)
                        var pt = new List<string>();
                        Action<Control> walk = null;
                        walk = c =>
                        {
                            foreach (var t in new[] { c.Text, c.AccessibleName })
                                if (!string.IsNullOrEmpty(t) && System.Text.RegularExpressions.Regex.IsMatch(t, @"[ãõçáéíóúâêô]|\b(de|do|da|para|com|sem|ou|no|na|em|um|uma)\b")) pt.Add(c.GetType().Name + ": " + t.Replace("\n", " "));
                            foreach (Control ch in c.Controls) walk(ch);
                        };
                        walk(pe);
                        File.WriteAllLines(Path.Combine(outDir, "i18n_pt_visivel.txt"), pt.Distinct().ToArray());
                    }
                    sfe.Finish(true);
                    Application.DoEvents(); Application.DoEvents();
                    Console.WriteLine("configurações fecharam: " + closedEvt + " · embutido ainda? " + pe.HasEmbedded);
                    Save(pe, Path.Combine(outDir, "apos_salvar.png"));
                    // reabrir e cancelar com Esc
                    var sfe2 = new SettingsForm(store);
                    pe.ShowEmbedded(sfe2); Application.DoEvents();
                    sfe2.Finish(false); Application.DoEvents();
                    Console.WriteLine("reabriu e cancelou · embutido ainda? " + pe.HasEmbedded);
                }
                pe.Hide();
            }
            store.Settings.PopupW = 0; store.Settings.PopupH = 0;
            var cfg = new SettingsForm(store);
            cfg.Show(); Application.DoEvents();
            var nav = (SideNav)typeof(SettingsForm).GetField("_nav", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(cfg);
            nav.Selected = 1; Application.DoEvents();
            Save(cfg, Path.Combine(outDir, "config_aparencia.png"));
            cfg.Hide();
            Theme.Mode = ThemeMode.Dark; Theme.Apply();
            using (var b = Theme.AppBitmap(256)) b.Save(Path.Combine(outDir, "icon.png"), ImageFormat.Png);
            foreach (int sz in new[] { 16, 20, 24, 32, 48 }) using (var b = Theme.AppBitmap(sz)) b.Save(Path.Combine(outDir, "icon" + sz + ".png"), ImageFormat.Png);
            if (I18n.Misses != null) { var dump = new List<string>(); lock (I18n.Misses) dump.AddRange(I18n.Misses); File.WriteAllLines(Path.Combine(outDir, "i18n_misses.txt"), dump.ToArray()); }
        }

        static void Save(Control c, string path)
        {
            var b = Render(c);
            b.Save(path, ImageFormat.Png);
        }

        // Mono não desenha os filhos no DrawToBitmap: compõe manualmente
        static Bitmap Render(Control c)
        {
            var b = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height));
            c.DrawToBitmap(b, new Rectangle(0, 0, c.Width, c.Height));
            using (var g = Graphics.FromImage(b))
            {
                var off = c is Form && ((Form)c).TopLevel ? c.PointToScreen(Point.Empty) - (Size)c.Location : Point.Empty;
                for (int i = c.Controls.Count - 1; i >= 0; i--)
                {
                    var ch = c.Controls[i];
                    if (!ch.Visible || ch.Width <= 0 || ch.Height <= 0) continue;
                    using (var cb = Render(ch)) g.DrawImage(cb, ch.Left + off.X, ch.Top + off.Y);
                }
            }
            return b;
        }
    }
}
