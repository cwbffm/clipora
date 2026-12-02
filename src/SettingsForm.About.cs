using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        void BuildAboutPage()
        {
            var pg = _pages[6];
            int y = PageTitle(pg, "Sobre");
            var aboutPage = pg;
            EmojiData.Load();
            int aw = pg.Width - Theme.S(56) - Theme.S(20);
            HeroBanner heroAbout;
            y = Hero(pg, y, I18n.F("Clipora {0} · Fork moderno do CLCL + Lightshot", Updater.CurrentVersionText),
                "Histórico da área de transferência e captura de tela com anotações.", "", out heroAbout);
            _rebindLang.Add(() => heroAbout.Set(I18n.F("Clipora {0} · Fork moderno do CLCL + Lightshot", Updater.CurrentVersionText), heroAbout.DescText, heroAbout.BadgeText));

            NotesCard versionNotes = null;
            var currentNotes = ChangelogDialog.Entries().FirstOrDefault(entry => entry.Version == Updater.CurrentVersionText);
            if (currentNotes != null)
            {
                // novidades da versão instalada: cartão do tamanho do texto, cada novidade numa linha
                var notesCard = versionNotes = new NotesCard();
                Action setNotes = () =>
                {
                    var entry = ChangelogDialog.Entries().FirstOrDefault(note => note.Version == currentNotes.Version) ?? currentNotes;
                    notesCard.Set(I18n.F("Novidades da versão {0}", entry.Version), entry.Body);
                };
                setNotes();
                _rebindLang.Add(setNotes);
                notesCard.SetBounds(Theme.S(28), y, aw, notesCard.HeightFor(aw));
                notesCard.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                pg.Controls.Add(notesCard);

                var history = new DarkButton { Text = I18n.T("Ver histórico de versões"), Glyph = Theme.GClock };
                history.SetBounds(Theme.S(28), notesCard.Bottom + Theme.S(10), Theme.S(230), Theme.S(36));
                history.Click += (sender, e) => { using (var dialog = new ChangelogDialog()) dialog.ShowDialog(DlgOwner ?? this); };
                _rebindLang.Add(() => history.Text = I18n.T("Ver histórico de versões"));
                pg.Controls.Add(history);
                y = history.Bottom + Theme.S(18);
            }

            y = SectionTitle(pg, y, "O que está incluído");
            Func<string, string, Func<string>, AboutCard> addAboutCard = (glyph, titleKey, descFn) =>
            {
                var card = new AboutCard(glyph, I18n.T(titleKey), descFn());
                card.SetBounds(Theme.S(28), y, aw, card.HeightFor(aw));
                card.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                _rebindLang.Add(() => card.Set(I18n.T(titleKey), descFn()));
                pg.Controls.Add(card);

                y = card.Bottom + Theme.S(10);
                return card;
            };
            var abClipCard = addAboutCard(Theme.GClock, "Área de transferência (CLCL)",
                () => I18n.F("Menu rápido ({0}), janela completa com cards ricos, busca instantânea, modelos em pastas, variáveis e abreviações.", _activeHk));
            _syncAboutClip = () => abClipCard.Set(I18n.T("Área de transferência (CLCL)"),
                I18n.F("Menu rápido ({0}), janela completa com cards ricos, busca instantânea, modelos em pastas, variáveis e abreviações.", _activeHk));
            addAboutCard("\uE722", "Captura de tela e OCR offline", () => I18n.T("Seleção livre ou de janela, 10 ferramentas de anotação, conta-gotas, fixar na tela e extração de texto (OCR) 100% offline."));
            addAboutCard("\uE899", "Emojis e símbolos", () => I18n.F("{0} itens, com nomes de emojis no idioma da interface, tons de pele, favoritos ★ e 30 categorias de símbolos.", EmojiData.TotalCount.ToString("N0")));
            addAboutCard("\uE72E", "Privacidade, backup e visual", () => I18n.T("Histórico criptografado, proteção de senhas e tokens, backup completo (.clipora), 3 temas + RGB e 10 idiomas."));
            y = SectionTitle(pg, y, "Atualizações");
            _autoUpdate.Checked = _store.Settings.AutoUpdate;
            var actions = SettingsCard(pg, y, Theme.S(60));
            var data = new DarkButton { Text = I18n.T("Abrir pasta de dados"), Glyph = Theme.GFolder };
            data.Click += (o, e) => { try { Process.Start(_store.Dir); } catch { } };
            _rebindLang.Add(() => data.Text = I18n.T("Abrir pasta de dados"));
            var checkUpd = new DarkButton { Text = I18n.T("Verificar atualizações"), Glyph = "\uE72C", Primary = true };
            var installedLabel = MakeLabel(I18n.F("Versão instalada: {0}", "v" + Updater.CurrentVersionText), Theme.UiBold, "desktopCard");
            var updateStatus = MakeLabel("", Theme.Small, "desktopCardSub");
            var installUpd = new DarkButton { Text = I18n.T("Atualizar agora"), Glyph = "", Primary = true, Visible = false };
            var githubUpd = new DarkButton { Text = I18n.T("Baixar pelo GitHub"), Visible = false };
            var autoLabel = CardLabel(actions, "Atualizar automaticamente", 12);
            var autoTip = new ToolTip();
            var separator = new Panel { Height = Theme.S(1) };
            separator.Paint += (sender, e) => e.Graphics.DrawLine(Theme.PenOf(Theme.Border), 0, 0, separator.Width, 0);
            Action updateAutoHelp = () =>
            {
                string description = I18n.T("Baixa a atualização em segundo plano e reinicia o Clipora quando o computador está ocioso.");
                autoTip.SetToolTip(autoLabel, description);
                autoTip.SetToolTip(_autoUpdate, description);
                _autoUpdate.AccessibleName = autoLabel.Text;
                _autoUpdate.AccessibleDescription = description;
            };
            _rebindLang.Add(updateAutoHelp);
            updateAutoHelp();
            Disposed += (o, e) => autoTip.Dispose();
            actions.Controls.AddRange(new Control[] { installedLabel, updateStatus, checkUpd, installUpd, githubUpd, separator, _autoUpdate, data });

            bool arrangingUpdates = false;
            Action layoutActions = () =>
            {
                if (arrangingUpdates) return;
                arrangingUpdates = true;
                try
                {
                    int pad = Theme.S(16), gap = Theme.S(8), height = Theme.S(36);
                    int width = Math.Max(1, actions.ClientSize.Width - 2 * pad);
                    var buttons = new List<DarkButton> { checkUpd };
                    if (installUpd.Visible) buttons.Add(installUpd);
                    if (githubUpd.Visible) buttons.Add(githubUpd);
                    var widths = buttons.Select(button => Math.Min(width, Math.Max(Theme.S(126),
                        TextRenderer.MeasureText(button.Text, Theme.Ui).Width + Theme.S(!string.IsNullOrEmpty(button.Glyph) ? 42 : 24)))).ToArray();
                    int buttonStrip = widths.Sum() + gap * (widths.Length - 1);
                    bool beside = width >= Theme.S(230) + gap * 2 + buttonStrip;
                    int infoWidth = beside ? width - buttonStrip - gap * 2 : width;

                    installedLabel.SetBounds(pad, pad, infoWidth, Theme.S(22));
                    installedLabel.AutoEllipsis = true;
                    bool hasStatus = !string.IsNullOrWhiteSpace(updateStatus.Text);
                    updateStatus.Visible = hasStatus;
                    int infoBottom = installedLabel.Bottom;
                    if (hasStatus)
                    {
                        int statusHeight = TextRenderer.MeasureText(updateStatus.Text, Theme.Small, new Size(infoWidth, int.MaxValue),
                            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + Theme.S(5);
                        updateStatus.SetBounds(pad, infoBottom + Theme.S(2), infoWidth, statusHeight);
                        infoBottom = updateStatus.Bottom;
                    }

                    int top = beside ? pad + Math.Max(0, (infoBottom - pad - height) / 2) : infoBottom + gap;
                    int x = beside ? pad + width - buttonStrip : pad;
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        if (x > pad && x + widths[i] > pad + width) { x = pad; top += height + gap; }
                        buttons[i].SetBounds(x, top, widths[i], height);
                        x += widths[i] + gap;
                    }

                    int dividerY = Math.Max(top + height, infoBottom) + Theme.S(12);
                    separator.SetBounds(pad, dividerY, width, Theme.S(1));
                    int footerY = separator.Bottom + gap;
                    int switchW = Math.Min(width, Theme.S(42));
                    int autoW = Math.Min(width, TextRenderer.MeasureText(autoLabel.Text, Theme.UiBold).Width + gap + switchW);
                    autoLabel.AutoSize = false;
                    autoLabel.AutoEllipsis = true;
                    autoLabel.TextAlign = ContentAlignment.MiddleLeft;
                    autoLabel.SetBounds(pad, footerY, Math.Max(1, autoW - switchW - gap), height);
                    _autoUpdate.SetBounds(pad + autoW - switchW, footerY + Theme.S(7), switchW, Theme.S(22));
                    int dataWidth = Math.Min(width, Math.Max(Theme.S(145), TextRenderer.MeasureText(data.Text, Theme.Ui).Width + Theme.S(42)));
                    bool footerBeside = autoW + gap + dataWidth <= width;
                    data.SetBounds(footerBeside ? pad + width - dataWidth : pad,
                        footerBeside ? footerY : footerY + height + gap, dataWidth, height);
                    actions.Height = data.Bottom + pad;
                    _pageHosts[6].SyncContent();
                }
                finally { arrangingUpdates = false; }
            };
            actions.ClientSizeChanged += (sender, e) => layoutActions();
            actions.VisibleChanged += (sender, e) => layoutActions();
            updateStatus.TextChanged += (sender, e) => layoutActions();
            installUpd.VisibleChanged += (sender, e) => layoutActions();
            githubUpd.VisibleChanged += (sender, e) => layoutActions();
            installUpd.TextChanged += (sender, e) => layoutActions();
            layoutActions();

            AutomaticUpdate.Package ready = null;
            bool supported = AutomaticUpdate.Supports(Application.ExecutablePath);
            string releaseUrl = Updater.ReleasesUrl;
            Disposed += (o, e) => { if (ready != null) ready.Dispose(); };
            githubUpd.Click += (o, e) =>
            {
                try { Process.Start(releaseUrl); }
                catch { updateStatus.Text = I18n.T("Não foi possível abrir o GitHub."); }
            };
            checkUpd.Click += async (o, e) =>
            {
                checkUpd.Enabled = installUpd.Enabled = false;
                checkUpd.Primary = true;
                installUpd.Visible = githubUpd.Visible = false;
                if (ready != null) { ready.Dispose(); ready = null; }
                installUpd.Text = I18n.T("Atualizar agora");
                updateStatus.Text = I18n.T("Verificando…");
                var result = await System.Threading.Tasks.Task.Run(() => Updater.CheckLatest());
                if (IsDisposed || Disposing) return;
                checkUpd.Enabled = installUpd.Enabled = true;
                if (!result.Ok)
                    updateStatus.Text = I18n.T("Falha ao consultar o GitHub. Tente novamente.");
                else if (!result.HasUpdate)
                    updateStatus.Text = I18n.F("Você já está usando a versão mais recente ({0}).", Updater.CurrentVersionText);
                else
                {
                    releaseUrl = result.DownloadUrl;
                    updateStatus.Text = I18n.F("Versão disponível: {0}.", result.LatestTag);
                    installUpd.Visible = supported && InstallUpdate != null;
                    checkUpd.Primary = !installUpd.Visible;
                    checkUpd.Invalidate();
                    githubUpd.Visible = true;
                }
            };
            installUpd.Click += async (o, e) =>
            {
                if (ready != null)
                {
                    string error = InstallUpdate(ready, _autoUpdate.Checked);
                    if (error != null) updateStatus.Text = error;
                    return;
                }
                checkUpd.Enabled = installUpd.Enabled = false;
                updateStatus.Text = I18n.T("Preparando download…");
                string failure = null;
                var progress = new Progress<int>(percent =>
                {
                    if (!IsDisposed && !Disposing && !installUpd.Enabled)
                        updateStatus.Text = percent == 100 ? I18n.T("Verificando o instalador…") : I18n.F("Baixando atualização… {0}%", percent);
                });
                var package = await System.Threading.Tasks.Task.Run(() => AutomaticUpdate.Download(((IProgress<int>)progress).Report, out failure));
                if (IsDisposed || Disposing)
                {
                    if (package != null) package.Dispose();
                    return;
                }
                checkUpd.Enabled = installUpd.Enabled = true;
                ready = package;
                installUpd.Text = I18n.T(ready == null ? "Tentar novamente" : "Reiniciar e instalar");
                if (ready == null && failure == AutomaticUpdate.BlockedByNetwork) githubUpd.Visible = true;
                updateStatus.Text = ready == null
                    ? (failure == AutomaticUpdate.BlockedByNetwork
                        ? I18n.T("A rede bloqueou o download (antivírus do proxy ou firewall da empresa). Baixe pelo GitHub em outra rede ou peça ao TI para liberar o Clipora.")
                        : I18n.F("Falha na etapa de {0}. Tente novamente ou baixe pelo GitHub.", I18n.T(failure ?? "")))
                    : I18n.T("Instalador verificado. Salve outras alterações em Configurações antes de reiniciar.");
            };
            _rebindLang.Add(() => { checkUpd.Text = I18n.T("Verificar atualizações"); installedLabel.Text = I18n.F("Versão instalada: {0}", "v" + Updater.CurrentVersionText); githubUpd.Text = I18n.T("Baixar pelo GitHub"); layoutActions(); });
            // Ordem da página: título, resumo, Atualizações (o que mais se usa aqui), o que está incluído
            // em grade de 2 colunas e, por último, as novidades. Assim, em Full HD, as atualizações
            // aparecem sem precisar rolar.
            var created = aboutPage.Controls.Cast<Control>().OrderBy(control => control.Top).ToList();
            int firstNotes = created.FindIndex(c => c is NotesCard);
            int lastFeature = created.FindLastIndex(c => c is AboutCard);
            int featuresLabel = created.FindLastIndex(lastFeature, c => !(c is AboutCard));
            var head = created.Take(firstNotes >= 0 ? firstNotes : featuresLabel).ToList();
            var notesBlock = firstNotes >= 0 ? created.Skip(firstNotes).Take(featuresLabel - firstNotes).ToList() : new List<Control>();
            var featureBlock = created.Skip(featuresLabel).Take(lastFeature - featuresLabel + 1).ToList();
            var updatesBlock = created.Skip(lastFeature + 1).ToList();
            var aboutItems = head.Concat(notesBlock).Concat(updatesBlock).Concat(featureBlock).ToArray();
            foreach (var feature in featureBlock.OfType<AboutCard>()) feature.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            bool layingOutAbout = false;
            Action layoutAbout = () =>
            {
                if (layingOutAbout) return;
                layingOutAbout = true;
                try
                {
                    int top = Theme.S(20), gap = Theme.S(10);
                    int left = Theme.S(28), full = Math.Max(1, aboutPage.ClientSize.Width - Theme.S(76));
                    bool twoColumns = full >= Theme.S(780);
                    int column = twoColumns ? (full - gap) / 2 : full;
                    for (int i = 0; i < aboutItems.Length; i++)
                    {
                        var item = aboutItems[i];
                        var notes = item as NotesCard;
                        var feature = item as AboutCard;
                        if (notes != null && twoColumns)
                        {
                            notes.SetBounds(left, top, column, notes.HeightFor(column));
                            int updateLeft = left + column + gap;
                            var updateHeading = updatesBlock[0];
                            updateHeading.SetBounds(updateLeft, top, full - column - gap, updateHeading.Height);
                            actions.SetBounds(updateLeft, updateHeading.Bottom + gap, full - column - gap, actions.Height);
                            top = Math.Max(notes.Bottom, actions.Bottom) + gap;
                            continue;
                        }
                        if (twoColumns && versionNotes != null && updatesBlock.Contains(item)) continue;
                        if (notes != null) item.SetBounds(left, top, full, notes.HeightFor(full));
                        if (updatesBlock.Contains(item)) item.SetBounds(left, top, full, item.Height);
                        if (feature != null)
                        {
                            var pair = twoColumns && i + 1 < aboutItems.Length ? aboutItems[i + 1] as AboutCard : null;
                            int h = feature.HeightFor(column);
                            if (pair != null) h = Math.Max(h, pair.HeightFor(column));
                            feature.SetBounds(left, top, column, h);
                            if (pair != null) { pair.SetBounds(left + column + gap, top, full - column - gap, h); i++; }
                            top += h + gap;
                            continue;
                        }
                        item.Top = top;
                        top = item.Bottom + gap;
                    }
                }
                finally { layingOutAbout = false; }
                _pageHosts[6].SyncContent();
            };
            aboutPage.SizeChanged += (sender, e) => layoutAbout();
            aboutPage.VisibleChanged += (sender, e) => layoutAbout();
            actions.SizeChanged += (sender, e) => layoutAbout();
            layoutAbout();
        }
    }
}
