# Builds Assets/logo.ico from Assets/logo.png using BMP icon frames.
# PNG-only .ico files are often ignored by Explorer / Inno Setup, which then
# keeps showing a previous Windows-cached icon.
Add-Type -AssemblyName System.Drawing

$Root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $Root "Assets\logo.png"))) {
    $Root = (Get-Location).Path
}

$pngPath = Join-Path $Root "Assets\logo.png"
$icoPath = Join-Path $Root "Assets\logo.ico"
if (-not (Test-Path $pngPath)) {
    throw "Logo PNG not found: $pngPath"
}

Add-Type -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class IcoWriter
{
    public static void Write(string pngPath, string icoPath, int[] sizes)
    {
        using (var src = Image.FromFile(pngPath))
        using (var fs = File.Create(icoPath))
        using (var bw = new BinaryWriter(fs))
        {
            var frames = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
                frames[i] = BuildBmpFrame(src, sizes[i]);

            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)frames.Length);

            int offset = 6 + (16 * frames.Length);
            for (int i = 0; i < frames.Length; i++)
            {
                int size = sizes[i];
                byte dim = (byte)(size >= 256 ? 0 : size);
                bw.Write(dim);
                bw.Write(dim);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write(frames[i].Length);
                bw.Write(offset);
                offset += frames[i].Length;
            }

            for (int i = 0; i < frames.Length; i++)
                bw.Write(frames[i]);
        }
    }

    static byte[] BuildBmpFrame(Image src, int size)
    {
        using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, 0, 0, size, size);

            var rect = new Rectangle(0, 0, size, size);
            var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            var pixels = new byte[Math.Abs(stride) * size];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            bmp.UnlockBits(data);

            int xorSize = size * size * 4;
            int andRow = ((size + 31) / 32) * 4;
            int andSize = andRow * size;
            var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(40);
                bw.Write(size);
                bw.Write(size * 2);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write(0);
                bw.Write(xorSize + andSize);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);

                for (int y = size - 1; y >= 0; y--)
                    bw.Write(pixels, y * stride, size * 4);

                bw.Write(new byte[andSize]);
                return ms.ToArray();
            }
        }
    }
}
"@ -ReferencedAssemblies System.Drawing.dll

[IcoWriter]::Write($pngPath, $icoPath, [int[]](16, 24, 32, 48, 64, 128, 256))
Write-Host "Wrote $icoPath ($((Get-Item $icoPath).Length) bytes) from $pngPath"
