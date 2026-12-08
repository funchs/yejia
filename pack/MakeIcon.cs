using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class MakeIcon
{
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("MakeIcon <src> <dst.ico>");
            return 1;
        }
        string src = args[0];
        string dst = args[1];
        using (Bitmap original = new Bitmap(src))
        using (Bitmap keyed = ChromaKey(original))
        using (Bitmap cropped = CropToContent(keyed))
        {
            int[] sizes = new int[] { 16, 32, 48, 256 };
            Bitmap[] images = new Bitmap[sizes.Length];
            try
            {
                for (int i = 0; i < sizes.Length; i++)
                {
                    images[i] = Resize(cropped, sizes[i]);
                }
                WriteIco(dst, images);
            }
            finally
            {
                for (int i = 0; i < images.Length; i++)
                {
                    if (images[i] != null)
                    {
                        images[i].Dispose();
                    }
                }
            }
        }
        Console.WriteLine("Wrote " + dst);
        return 0;
    }

    private static Bitmap ChromaKey(Bitmap src)
    {
        Bitmap dst = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        for (int y = 0; y < src.Height; y++)
        {
            for (int x = 0; x < src.Width; x++)
            {
                Color c = src.GetPixel(x, y);
                int min = Math.Min(c.R, Math.Min(c.G, c.B));
                int max = Math.Max(c.R, Math.Max(c.G, c.B));
                bool gray = (max - min) < 14;
                bool light = c.R > 214 && c.G > 214 && c.B > 214;
                if (gray && light)
                {
                    dst.SetPixel(x, y, Color.Transparent);
                }
                else
                {
                    dst.SetPixel(x, y, Color.FromArgb(255, c.R, c.G, c.B));
                }
            }
        }
        return dst;
    }

    private static Bitmap CropToContent(Bitmap src)
    {
        int minX = src.Width;
        int minY = src.Height;
        int maxX = 0;
        int maxY = 0;
        for (int y = 0; y < src.Height; y++)
        {
            for (int x = 0; x < src.Width; x++)
            {
                if (src.GetPixel(x, y).A > 20)
                {
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX)
        {
            return new Bitmap(src);
        }
        int w = maxX - minX + 1;
        int h = maxY - minY + 1;
        int side = Math.Max(w, h);
        int pad = Math.Max(2, side / 28);
        side = side + pad * 2;
        Bitmap dst = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.Clear(Color.Transparent);
            int dx = (side - w) / 2;
            int dy = (side - h) / 2;
            g.DrawImage(src, new Rectangle(dx, dy, w, h), new Rectangle(minX, minY, w, h), GraphicsUnit.Pixel);
        }
        return dst;
    }

    private static Bitmap Resize(Bitmap src, int size)
    {
        Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, 0, 0, size, size);
        }
        return dst;
    }

    private static void WriteIco(string path, Bitmap[] images)
    {
        MemoryStream[] pngs = new MemoryStream[images.Length];
        try
        {
            for (int i = 0; i < images.Length; i++)
            {
                pngs[i] = new MemoryStream();
                images[i].Save(pngs[i], ImageFormat.Png);
            }
            using (FileStream fs = File.Create(path))
            using (BinaryWriter w = new BinaryWriter(fs))
            {
                w.Write((short)0);
                w.Write((short)1);
                w.Write((short)images.Length);
                int offset = 6 + 16 * images.Length;
                for (int i = 0; i < images.Length; i++)
                {
                    int dim = images[i].Width;
                    w.Write((byte)(dim >= 256 ? 0 : dim));
                    w.Write((byte)(dim >= 256 ? 0 : dim));
                    w.Write((byte)0);
                    w.Write((byte)0);
                    w.Write((short)1);
                    w.Write((short)32);
                    w.Write((int)pngs[i].Length);
                    w.Write(offset);
                    offset += (int)pngs[i].Length;
                }
                for (int i = 0; i < images.Length; i++)
                {
                    w.Write(pngs[i].ToArray());
                }
            }
        }
        finally
        {
            for (int i = 0; i < pngs.Length; i++)
            {
                if (pngs[i] != null)
                {
                    pngs[i].Dispose();
                }
            }
        }
    }
}
