using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;

namespace ClclModerno
{
    internal static class ImagePreview
    {
        const long MaxSourceBytes = 64L * 1024 * 1024;
        const long MaxSourcePixels = 64L * 1024 * 1024;
        internal static string FilePath(ClipItem item)
        {
            if (item == null || item.Kind != ClipKind.Files || string.IsNullOrEmpty(item.Text) ||
                item.Text.IndexOfAny(new[] { '\r', '\n' }) >= 0) return null;
            try
            {
                string path = item.Text;
                string root = Path.GetPathRoot(path);
                return root != null && root.Length == 3 && root[1] == ':' &&
                    (root[2] == '\\' || root[2] == '/') && ClipTypes.IsImageExtension(path) ? path : null;
            }
            catch (ArgumentException) { return null; }
        }

        internal static bool CanShow(ClipItem item)
        {
            return item != null && ((item.Kind == ClipKind.Image && item.ImagePng != null) || FilePath(item) != null);
        }

        internal static Bitmap Create(ClipItem item, int maxWidth, int maxHeight)
        {
            if (item.Kind == ClipKind.Image && item.ImagePng != null)
            {
                if (item.ImagePng.LongLength > MaxSourceBytes) return null;
                using (var stream = new MemoryStream(item.ImagePng, false))
                    { bool exceedsDimensions; return Decode(stream, maxWidth, maxHeight, out exceedsDimensions); }
            }

            string path = FilePath(item);
            if (path == null) return null;
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(path));
                if (drive.DriveType == DriveType.Network) return null;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length > MaxSourceBytes) return null;
                    string extension = Path.GetExtension(path).ToLowerInvariant();
                    bool exceedsDimensions = false;
                    var thumbnail = extension == ".ico" || extension == ".cur"
                        ? DecodeIcon(stream, extension, maxWidth, maxHeight)
                        : Decode(stream, maxWidth, maxHeight, out exceedsDimensions);
                    if (exceedsDimensions) return null;
                    if (thumbnail != null) return thumbnail;
                }
                return FromShell(path, maxWidth, maxHeight);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (SecurityException) { return null; }
            catch (ArgumentException) { return null; }
            catch (ExternalException) { return null; }
        }

        static Bitmap DecodeIcon(Stream stream, string extension, int width, int height)
        {
            try
            {
                if (extension == ".ico")
                {
                    using (var icon = new Icon(stream, width, height))
                    using (var source = icon.ToBitmap())
                        return Resize(source, width, height);
                }
                using (var cursor = new Cursor(stream))
                using (var source = new Bitmap(cursor.Size.Width, cursor.Size.Height))
                {
                    using (var graphics = Graphics.FromImage(source)) cursor.Draw(graphics, new Rectangle(Point.Empty, cursor.Size));
                    return Resize(source, width, height);
                }
            }
            catch (ArgumentException) { return null; }
            catch (ExternalException) { return null; }
        }

        internal static Bitmap DecodeFull(byte[] bytes)
        {
            if (bytes == null || bytes.LongLength > MaxSourceBytes) return null;
            using (var stream = new MemoryStream(bytes, false))
            {
                bool exceedsDimensions;
                return Decode(stream, int.MaxValue, int.MaxValue, out exceedsDimensions, true);
            }
        }

        static Bitmap Decode(Stream stream, int maxWidth, int maxHeight, out bool exceedsDimensions, bool fullSize = false)
        {
            exceedsDimensions = false;
            try
            {
                using (var source = Image.FromStream(stream))
                {
                    exceedsDimensions = (long)source.Width * source.Height > MaxSourcePixels;
                    if (exceedsDimensions) return null;
                    return fullSize ? new Bitmap(source) : Resize(source, maxWidth, maxHeight);
                }
            }
            catch (ArgumentException) { return null; }
            catch (ExternalException) { return null; }
            catch (OutOfMemoryException) { return null; } // GDI+ também usa este erro para formatos inválidos.
        }

        static Bitmap Resize(Image source, int maxWidth, int maxHeight)
        {
            float ratio = Math.Min(1f, Math.Min((float)maxWidth / source.Width, (float)maxHeight / source.Height));
            int width = Math.Max(1, (int)(source.Width * ratio));
            int height = Math.Max(1, (int)(source.Height * ratio));
            var thumbnail = new Bitmap(width, height);
            try
            {
                using (var graphics = Graphics.FromImage(thumbnail))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, new Rectangle(0, 0, width, height));
                }
                return thumbnail;
            }
            catch { thumbnail.Dispose(); throw; }
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(Size size, uint flags, out IntPtr bitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr bitmap);

        static Bitmap FromShell(string path, int width, int height)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory factory;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory) < 0 || factory == null) return null;
            IntPtr handle = IntPtr.Zero;
            try
            {
                const uint thumbnailOnly = 0x8;
                if (factory.GetImage(new Size(width, height), thumbnailOnly, out handle) < 0 || handle == IntPtr.Zero) return null;
                return Image.FromHbitmap(handle);
            }
            finally
            {
                if (handle != IntPtr.Zero) DeleteObject(handle);
                Marshal.ReleaseComObject(factory);
            }
        }
    }
}