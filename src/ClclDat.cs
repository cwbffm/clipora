using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ClclModerno
{
    // Formato de itens do CLCL (File.c): marcadores 1/4/5, cabeçalhos 2/3 e cargas com tamanho explícito.
    internal sealed class ClclDat
    {
        const int MaxFileSize = 64 * 1024 * 1024;
        const int MaxTextSize = 4 * 1024 * 1024;
        const int MaxEntries = 20000;
        static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        readonly byte[] _data;
        int _offset, _count;
        public readonly List<Template> Templates = new List<Template>();
        public readonly List<string> Folders = new List<string>();
        public int Unsupported { get; private set; }

        ClclDat(byte[] data) { _data = data; }

        public static ClclDat Read(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length > MaxFileSize) throw Invalid();
                var result = new ClclDat(reader.ReadBytes((int)stream.Length));
                result.ReadFolder("", 0);
                return result;
            }
        }

        static InvalidDataException Invalid() { return new InvalidDataException(I18n.T("Arquivo DAT do CLCL inválido, incompleto ou acima do limite de importação.")); }
        int Peek { get { return _offset < _data.Length ? _data[_offset] : -1; } }

        string Field()
        {
            int start = _offset;
            while (Peek > 5 && _offset - start < 32768) _offset++;
            if (Peek != 0) throw Invalid();
            int length = _offset++ - start;
            try { return Utf8.GetString(_data, start, length); }
            catch (DecoderFallbackException) { return Encoding.Default.GetString(_data, start, length); }
        }

        void ReadFolder(string folder, int depth)
        {
            if (depth > 32) throw Invalid();
            while (Peek != -1)
            {
                if (++_count > MaxEntries) throw Invalid();
                int type = _data[_offset++];
                if (type == 5 && depth > 0) return;
                if (type == 1) { ReadItem(folder); continue; }
                if (type != 4) throw Invalid();
                string name = Field().Trim().Replace('/', '∕').Replace('\\', '∕');
                if (name.Length == 0) name = "Pasta CLCL";
                string child = Store.CleanPath(folder.Length == 0 ? name : folder + "/" + name);
                Folders.Add(child);
                ReadFolder(child, depth + 1);
            }
            if (depth != 0) throw Invalid();
        }

        void ReadItem(string folder)
        {
            string name = Peek == 2 ? "" : Field();
            for (int field = 0; field < 5 && Peek != 2; field++) Field();
            if (Peek != 2) throw Invalid();
            string unicode = null, ansi = null, oem = null;
            while (Peek == 2 || (Peek >= '0' && Peek <= '9'))
            {
                if (Peek == 2) _offset++;
                int size;
                if (!int.TryParse(Field(), NumberStyles.None, CultureInfo.InvariantCulture, out size)) throw Invalid();
                string format = Field();
                for (int field = 0; field < 3 && Peek != 3; field++) Field();
                if (Peek != 3 || size > _data.Length - _offset - 1) throw Invalid();
                _offset++;
                if (size <= MaxTextSize)
                {
                    if (string.Equals(format, "UNICODE TEXT", StringComparison.OrdinalIgnoreCase) && size % 2 == 0)
                        unicode = ReadText(Encoding.Unicode, size);
                    else if (string.Equals(format, "TEXT", StringComparison.OrdinalIgnoreCase))
                        ansi = ReadText(Encoding.Default, size);
                    else if (string.Equals(format, "OEM TEXT", StringComparison.OrdinalIgnoreCase))
                        oem = ReadText(Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage), size);
                }
                _offset += size;
            }
            string text = !string.IsNullOrWhiteSpace(unicode) ? unicode : !string.IsNullOrWhiteSpace(ansi) ? ansi : oem;
            if (string.IsNullOrWhiteSpace(text)) { Unsupported++; return; }
            if (string.IsNullOrWhiteSpace(name))
            {
                name = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
                if (name.Length > 72) name = name.Substring(0, char.IsHighSurrogate(name[71]) ? 71 : 72) + "…";
            }
            Templates.Add(new Template { Name = name, Text = text, Folder = folder });
        }

        string ReadText(Encoding encoding, int size)
        {
            string text = encoding.GetString(_data, _offset, size);
            int end = text.IndexOf('\0');
            return end < 0 ? text : text.Substring(0, end);
        }
    }
}