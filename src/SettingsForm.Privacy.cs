using System;

namespace ClclModerno
{
    internal partial class SettingsForm
    {
        void BuildPrivacyPage(Settings s)
        {
            var pg = _pages[3];
            int y = PageTitle(pg, "Histórico e privacidade");
            HeroBanner heroPriv;
            y = Hero(pg, y, s.ProtectSecrets ? "Proteção de segredos ativa" : "Histórico criptografado",
                "Salvo só neste computador, criptografado com a sua conta do Windows.", "", out heroPriv);
            _age.Minimum = 0; _age.Maximum = 3650; _age.Value = Math.Max(0, Math.Min(3650, s.MaxAgeDays));
            StyleNum(_age);
            int columnsStart = y;
            y = SectionTitle(pg, y, "Retenção do histórico");
            y = Row(pg, y, "Apagar itens depois de (dias)", "0 = nunca. Itens fixados nunca são apagados.", _age, Theme.S(90));
            y = Row(pg, y, "Guardar imagens", "Inclui imagens e prints no histórico.", _images, 0);
            int protectionStart = y;
            y = SectionTitle(pg, y, "Privacidade");
            _cleanLinks.Checked = s.CleanLinks;
            y = Row(pg, y, "Limpar links de rastreamento", "Ao copiar um link, remove utm_, fbclid, gclid e similares (também do que você cola).", _cleanLinks, 0);
            _secrets.Checked = s.ProtectSecrets;
            _secrets.CheckedChanged += (o, e) => heroPriv.Set(I18n.T(_secrets.Checked ? "Proteção de segredos ativa" : "Histórico criptografado"), heroPriv.DescText, heroPriv.BadgeText);
            y = Row(pg, y, "Proteger senhas, tokens e códigos", "Ficam ocultos no histórico, não são gravados em disco e somem sozinhos.", _secrets, 0);
            _secretMin.Minimum = 1; _secretMin.Maximum = 120; _secretMin.Value = Math.Max(1, Math.Min(120, s.SecretMinutes));
            StyleNum(_secretMin);
            y = Row(pg, y, "Apagar itens sensíveis depois de (min)", "Também limpa a área de transferência se ainda estiverem copiados.", _secretMin, Theme.S(90));
            _images.Checked = s.SaveImages;
            _ignore.Text = string.Join("\r\n", (s.IgnoreApps ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
            _ignore.Height = Theme.S(122);
            // barra de rolagem do campo multilinha segue o tema (o controle nativo nasce clara no escuro)
            Action darkScroll = () =>
            {
                try { if (Native.IsWindows && _ignore.IsHandleCreated) Native.SetWindowTheme(_ignore.Handle, Theme.IsDark ? "DarkMode_Explorer" : "Explorer", null); }
                catch { }
            };
            _ignore.HandleCreated += (o, e) => darkScroll();
            Theme.Changed += darkScroll;
            Disposed += (o, e) => Theme.Changed -= darkScroll;
            int ignoreStart = y;
            y = Block(pg, y, "Programas ignorados", "Um por linha, nome do executável sem .exe (ex.: KeePass). Nada copiado neles entra no histórico.", _ignore);
            var lock1 = MakeLabel(I18n.T("🔒  O histórico é salvo criptografado com a sua conta do Windows. Conteúdo marcado como privado por gerenciadores de senha é sempre ignorado."), Theme.Small, "sub");
            var privacyNotice = SettingsNotice(pg, y + Theme.S(8), lock1);
            y = privacyNotice.Bottom + Theme.S(16);
            var clear = new DarkButton { Text = I18n.T("Limpar histórico"), Danger = true };
            clear.SetBounds(Theme.S(28), y, Theme.S(160), Theme.S(34));
            clear.Click += (o, e) => { if (DarkDialog.Confirm(DlgOwner, I18n.T("Apagar todo o histórico, exceto os itens fixados?"))) { ClearRequested = true; clear.Text = I18n.T("Será limpo ✓"); } };
            ActionRow(pg, y, clear);
            SettingsColumns(pg, columnsStart, protectionStart, ignoreStart);
            privacyNotice.SizeChanged += (sender, e) => clear.Parent.Top = privacyNotice.Bottom + Theme.S(16);
        }
    }
}
