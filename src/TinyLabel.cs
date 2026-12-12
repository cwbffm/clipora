using System;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ClclModerno
{
    // Fallback for small Windows UI labels. Only an exact full-line match is accepted.
    internal static class TinyLabel
    {
        const string Alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,:-/()@%+_ÁÉÍÓÚÂÊÔÃÕÇáéíóúâêôãõçü";
        public static string Read(Bitmap source)
        {
            if (source.Height > 32 || source.Width > 900 || source.Height < 6) return null;
            Color bg = source.GetPixel(source.Width-1, source.Height-1);
            if (bg.A != 255 || bg.R != bg.G || bg.G != bg.B) return null;
            int left = source.Width, top = source.Height, bottom = -1, right = -1;
            for (int x = 0; x < source.Width; x++)
                for (int y = 0; y < source.Height; y++)
                    if (source.GetPixel(x,y).ToArgb() != bg.ToArgb())
                    {
                        top = Math.Min(top,y); bottom = Math.Max(bottom,y);
                        left = Math.Min(left,x); right = x;
                        if (bottom-top > 16 || right-left > 240) return null;
                    }
            if (bottom-top < 4 || right >= source.Width-1) return null;
            int width = right-left+1;
            int[] target = new int[width * 28];
            int paper = bg.ToArgb();
            for (int i=0; i<target.Length; i++) target[i] = paper;
            for (int x=0; x<width; x++)
                for (int y=top; y<=bottom; y++) target[x*28+y-top+5] = source.GetPixel(x+left,y).ToArgb();
            using (var canvas = new Bitmap(width+32,28,PixelFormat.Format32bppArgb))
            using (var ink = new SolidBrush(bg.R < 128 ? Color.White : Color.Black))
            {
                int stride = canvas.Width;
                int[] pixels = new int[stride*28];
                int budget = 11000;
                var timer = System.Diagnostics.Stopwatch.StartNew();
                foreach (int size in new[]{8,9,10,11,12,16})
                foreach (string family in new[]{"Segoe UI","Arial","Consolas",""})
                using (var font = new Font(family.Length == 0 ? "Segoe UI" : family,size,GraphicsUnit.Pixel))
                {
                    if (bottom - top + 1 > size + 1) continue;
                    var pending = new System.Collections.Generic.Stack<string>();
                    pending.Push("");
                    while (pending.Count > 0)
                    {
                        string prefix = pending.Pop();
                        if (prefix.Length >= 48) continue;
                        for (int k = Alphabet.Length - 1; k >= 0; k--)
                        {
                            char ch = Alphabet[k];
                            if (--budget < 0 || timer.ElapsedMilliseconds > 300) return null;
                            string candidate = prefix + ch;
                            using (var g = Graphics.FromImage(canvas))
                            {
                                g.Clear(bg);
                                if (family.Length == 0) g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                                if (family.Length == 0) g.DrawString(candidate,font,ink,0,0);
                                else TextRenderer.DrawText(g, candidate, font, new Point(3, 0), ink.Color, bg,
                                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                            }
                            var data = canvas.LockBits(new Rectangle(0,0,stride,28),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                            try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
                            finally { canvas.UnlockBits(data); }
                            int start=0,end=stride-1;
                            while(start<stride && Blank(pixels,stride,start,paper)) start++;
                            if(start==stride) continue;
                            while(end>start && Blank(pixels,stride,end,paper)) end--;
                            int n=end-start+1;
                            if(n>width) continue;
                            int dy=5;
                            while(pixels[(5-dy)*stride+start]==paper) dy--;
                            int first=5;
                            while(target[first]==paper) first++;
                            dy+=first-5;
                            int matched=0;
                            for(;matched<n;matched++)
                            {
                                int y=0;
                                for(;y<28;y++)
                                {
                                    int row=y+dy;
                                    if(pixels[y*stride+start+matched] != (row<0 || row>=28 ? paper : target[matched*28+row])) break;
                                }
                                if(y<28) break;
                            }

                            if(matched==width && dy >= -6 && dy <= 5) return candidate;
                            // Adjacent glyphs can overlap by two columns. The final comparison still requires every pixel.
                            if(matched==0 || matched<n-2 || n>=width) continue;
                            pending.Push(candidate);
                            if(BlankTarget(target,n,paper)) pending.Push(candidate+" ");
                        }
                    }
                }
            }
            return null;
        }

        static bool Blank(int[] pixels,int stride,int x,int paper)
        {
            for(int y=0;y<28;y++) if(pixels[y*stride+x]!=paper) return false;
            return true;
        }

        static bool BlankTarget(int[] target,int x,int paper)
        {
            for(int y=0;y<28;y++) if(target[x*28+y]!=paper) return false;
            return true;
        }
    }
}
