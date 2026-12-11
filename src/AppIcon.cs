using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace EverNupdate
{
    /// <summary>The app's icon, a white pause symbol on a blue tile, drawn in code at any size.</summary>
    static class AppIcon
    {
        static Icon large;
        public static Icon Large => large ?? (large = Create(32));

        public static Bitmap Draw(int size)
        {
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float radius = size * 0.22f, d = radius * 2, edge = size - 0.5f;
                using (var tile = new GraphicsPath())
                {
                    tile.AddArc(0, 0, d, d, 180, 90);
                    tile.AddArc(edge - d, 0, d, d, 270, 90);
                    tile.AddArc(edge - d, edge - d, d, d, 0, 90);
                    tile.AddArc(0, edge - d, d, d, 90, 90);
                    tile.CloseFigure();
                    using (var blue = new SolidBrush(Color.FromArgb(0, 103, 192))) g.FillPath(blue, tile);
                }

                float barWidth = size * 0.16f, barHeight = size * 0.50f, top = size * 0.25f;
                g.FillRectangle(Brushes.White, size * 0.28f, top, barWidth, barHeight);
                g.FillRectangle(Brushes.White, size * 0.56f, top, barWidth, barHeight);
            }
            return bitmap;
        }

        public static Icon Create(int size)
        {
            using (Bitmap bitmap = Draw(size))
            {
                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (Icon temporary = Icon.FromHandle(handle)) return (Icon)temporary.Clone();
                }
                finally
                {
                    Native.DestroyIcon(handle);
                }
            }
        }

        /// <summary>Writes a multi-size .ico file. Used once to produce the exe's icon (assets\app.ico).</summary>
        public static void WriteIco(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 256 };
            var images = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap bitmap = Draw(sizes[i]))
                using (var stream = new MemoryStream())
                {
                    bitmap.Save(stream, ImageFormat.Png);
                    images[i] = stream.ToArray();
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write((short)0);
                writer.Write((short)1);                 // type: icon
                writer.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));   // width; 0 means 256
                    writer.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));   // height
                    writer.Write((byte)0);
                    writer.Write((byte)0);
                    writer.Write((short)1);             // planes
                    writer.Write((short)32);            // bits per pixel
                    writer.Write(images[i].Length);
                    writer.Write(offset);
                    offset += images[i].Length;
                }
                foreach (byte[] image in images) writer.Write(image);
            }
        }
    }
}
