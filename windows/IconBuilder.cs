using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace PatiDesk;

/// <summary>
/// Generates a cute multi-size PNG-in-ICO desktop & tray icon for PatiDesk (orange tabby face).
/// </summary>
public static class IconBuilder
{
    public static Icon CreateTrayIcon(int size = 32)
    {
        using var bmp = RenderIconBitmap(size);
        IntPtr hIcon = bmp.GetHicon();
        using var temp = Icon.FromHandle(hIcon);
        var cloned = (Icon)temp.Clone();
        DestroyIcon(hIcon);
        return cloned;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public static Bitmap RenderIconBitmap(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        float s = size / 64f;
        using var bg = new SolidBrush(Color.FromArgb(32, 34, 48));
        g.FillEllipse(bg, 2 * s, 2 * s, 60 * s, 60 * s);

        using var border = new Pen(Color.FromArgb(244, 162, 82), 2.5f * s);
        g.DrawEllipse(border, 2.5f * s, 2.5f * s, 59 * s, 59 * s);

        CatRenderer.DrawCat(g, 31 * s, 58 * s, new CatRenderInput
        {
            Breed = CatBreed.OrangeTabby,
            Accessory = CatAccessory.None,
            State = CatAnimState.Sit,
            Facing = 1,
            Scale = 0.85f * s,
            ShowShadow = false
        });
        return bmp;
    }

    public static void SaveMultiSizeIco(string outPath)
    {
        int[] sizes = { 32, 64, 128, 256 };
        var pngs = new List<byte[]>();
        foreach (int sz in sizes)
        {
            using var bmp = RenderIconBitmap(sz);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            pngs.Add(ms.ToArray());
        }

        using var fs = File.Create(outPath);
        using var bw = new BinaryWriter(fs);
        bw.Write((short)0);
        bw.Write((short)1);
        bw.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            int sz = sizes[i];
            bw.Write((byte)(sz >= 256 ? 0 : sz));
            bw.Write((byte)(sz >= 256 ? 0 : sz));
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((short)1);
            bw.Write((short)32);
            bw.Write(pngs[i].Length);
            bw.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (var data in pngs) bw.Write(data);
    }
}
