param(
    [string]$SourcePath = '',
    [string]$AccentHex = '#4C9AFF',
    [string]$OutIco = '',
    [string]$OutPng = '',
    [string]$PreviewSheet = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutIco)) { $OutIco = Join-Path $repoRoot 'assets\TatchiPenRingu.ico' }
if ([string]::IsNullOrWhiteSpace($OutPng)) { $OutPng = Join-Path $repoRoot 'assets\TatchiPenRingu.png' }

New-Item -ItemType Directory -Path (Split-Path -Parent $OutIco) -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path -Parent $OutPng) -Force | Out-Null

Add-Type -AssemblyName System.Drawing

$csharp = @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

public static class ConceptBIconBuilder
{
    public static void BuildFromConceptB(string accentHex, string outIco, string outPng, string previewPath)
    {
        Color accent = ParseHex(accentHex, Color.FromArgb(0x4C, 0x9A, 0xFF));
        // Supersample at 1024x1024 for razor-sharp anti-aliasing down to 16px
        using (var master = RenderConceptB(1024, accent))
        {
            ExportOutputs(master, outIco, outPng, previewPath);
        }
    }

    public static void BuildFromImage(string srcPath, string outIco, string outPng, string previewPath)
    {
        using (var orig = new Bitmap(srcPath))
        using (var master = new Bitmap(orig.Width, orig.Height, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(master))
            {
                g.Clear(Color.Transparent);
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(orig, 0, 0, orig.Width, orig.Height);
            }
            ExportOutputs(master, outIco, outPng, previewPath);
        }
    }

    private static Bitmap RenderConceptB(int size, Color accent)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        float s = size / 512f;

        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // Layer 1 (Base): Charcoal rounded squircle (x=32 y=32 w=448 h=448 rx=96)
            using (var squirclePath = CreateRoundedRect(32f * s, 32f * s, 448f * s, 448f * s, 96f * s))
            using (var bgBrush = new SolidBrush(Color.FromArgb(0x1E, 0x20, 0x26)))
            {
                g.FillPath(bgBrush, squirclePath);
            }

            // Ring segments: r=140 centered at (256, 256), stroke-width=34, butt caps
            // 8 segments of 35 deg sweep with 10 deg gaps starting at -85 deg (top-right = accent)
            RectangleF ringRect = new RectangleF((256f - 140f) * s, (256f - 140f) * s, 280f * s, 280f * s);
            float strokeW = 34f * s;

            using (var neutralPen = new Pen(Color.FromArgb(0x3A, 0x3F, 0x4B), strokeW) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
            using (var accentPen = new Pen(accent, strokeW) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
            {
                for (int i = 0; i < 8; i++)
                {
                    float startAngle = -85f + i * 45f;
                    g.DrawArc(i == 0 ? accentPen : neutralPen, ringRect, startAngle, 35f);
                }
            }

            // Stylus centered inside ring, rotated 45 deg around (256, 256)
            var state = g.Save();
            g.TranslateTransform(256f * s, 256f * s);
            g.RotateTransform(45f);
            g.TranslateTransform(-256f * s, -256f * s);

            using (var lightBrush = new SolidBrush(Color.FromArgb(0xE6, 0xE8, 0xEC)))
            using (var slateBrush = new SolidBrush(Color.FromArgb(0x8A, 0x90, 0x9C)))
            {
                // Barrel body: rect x=236 y=140 w=40 h=150 rx=14
                using (var body = CreateRoundedRect(236f * s, 140f * s, 40f * s, 150f * s, 14f * s))
                    g.FillPath(lightBrush, body);

                // Collar band: rect x=236 y=280 w=40 h=8
                g.FillRectangle(slateBrush, 236f * s, 280f * s, 40f * s, 8f * s);

                // Side clip/button: rect x=276 y=150 w=5 h=56 rx=2.5
                using (var clip = CreateRoundedRect(276f * s, 150f * s, 5f * s, 56f * s, 2.5f * s))
                    g.FillPath(slateBrush, clip);

                // Nib cone: M236 288 L276 288 L264 350 L248 350 Z
                PointF[] cone = new PointF[]
                {
                    new PointF(236f * s, 288f * s),
                    new PointF(276f * s, 288f * s),
                    new PointF(264f * s, 350f * s),
                    new PointF(248f * s, 350f * s)
                };
                g.FillPolygon(lightBrush, cone);

                // Stylus tip: rect x=248 y=350 w=16 h=8 rx=4
                using (var tip = CreateRoundedRect(248f * s, 350f * s, 16f * s, 8f * s, 4f * s))
                    g.FillPath(slateBrush, tip);
            }

            g.Restore(state);
        }

        return bmp;
    }

    private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
    {
        r = Math.Min(r, Math.Min(w, h) / 2f);
        float d = r * 2f;
        var path = new GraphicsPath();
        if (d <= 0.01f)
        {
            path.AddRectangle(new RectangleF(x, y, w, h));
            return path;
        }
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color ParseHex(string hex, Color fallback)
    {
        try
        {
            string s = (hex ?? "").Trim().TrimStart('#');
            int rgb;
            if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
        catch { }
        return fallback;
    }

    private static void ExportOutputs(Bitmap master, string outIco, string outPng, string previewPath)
    {
        using (var png256 = ResizeCrisp(master, 256))
            png256.Save(outPng, ImageFormat.Png);

        int[] sizes = new[] { 16, 24, 32, 48, 64, 128, 256 };
        var frames = new List<byte[]>();
        var bitmaps = new List<Bitmap>();

        foreach (int sz in sizes)
        {
            var bmp = ResizeCrisp(master, sz);
            bitmaps.Add(bmp);
            if (sz >= 256)
            {
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    frames.Add(ms.ToArray());
                }
            }
            else
            {
                frames.Add(Encode32BitDibFrame(bmp));
            }
        }

        WriteIcoFile(outIco, sizes, frames);

        if (!string.IsNullOrWhiteSpace(previewPath))
            WritePreviewSheet(bitmaps, sizes, previewPath);

        foreach (var b in bitmaps) b.Dispose();
    }

    private static Bitmap ResizeCrisp(Bitmap src, int targetSize)
    {
        Bitmap cur = src;
        bool ownsCur = false;
        try
        {
            while (cur.Width / 2 >= targetSize * 2)
            {
                int nextSz = cur.Width / 2;
                var next = new Bitmap(nextSz, nextSz, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(next))
                {
                    g.Clear(Color.Transparent);
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(cur, new Rectangle(0, 0, nextSz, nextSz), 0, 0, cur.Width, cur.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                if (ownsCur) cur.Dispose();
                cur = next;
                ownsCur = true;
            }

            var dst = new Bitmap(targetSize, targetSize, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(cur, new Rectangle(0, 0, targetSize, targetSize), 0, 0, cur.Width, cur.Height, GraphicsUnit.Pixel, ia);
                }
            }
            return dst;
        }
        finally
        {
            if (ownsCur) cur.Dispose();
        }
    }

    private static byte[] Encode32BitDibFrame(Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        int xorSize = w * h * 4;
        int andRowBytes = ((w + 31) / 32) * 4;
        int andSize = andRowBytes * h;

        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] src = new byte[data.Stride * h];
        Marshal.Copy(data.Scan0, src, 0, src.Length);
        int srcStride = data.Stride;
        bmp.UnlockBits(data);

        using (var ms = new MemoryStream(40 + xorSize + andSize))
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write((uint)40);
            bw.Write((int)w);
            bw.Write((int)(h * 2));
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)0);
            bw.Write((uint)(xorSize + andSize));
            bw.Write((int)0);
            bw.Write((int)0);
            bw.Write((uint)0);
            bw.Write((uint)0);

            byte[] andMask = new byte[andSize];
            for (int y = h - 1; y >= 0; y--)
            {
                int dstRow = h - 1 - y;
                for (int x = 0; x < w; x++)
                {
                    int o = y * srcStride + x * 4;
                    byte b = src[o], g = src[o + 1], r = src[o + 2], a = src[o + 3];
                    bw.Write(b); bw.Write(g); bw.Write(r); bw.Write(a);
                    if (a < 16)
                        andMask[dstRow * andRowBytes + (x / 8)] |= (byte)(0x80 >> (x % 8));
                }
            }

            bw.Write(andMask);
            return ms.ToArray();
        }
    }

    private static void WriteIcoFile(string path, int[] sizes, List<byte[]> frames)
    {
        using (var fs = File.Create(path))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write((ushort)0);
            bw.Write((ushort)1);
            bw.Write((ushort)sizes.Length);

            int offset = 6 + sizes.Length * 16;
            for (int i = 0; i < sizes.Length; i++)
            {
                int sz = sizes[i];
                bw.Write((byte)(sz >= 256 ? 0 : sz));
                bw.Write((byte)(sz >= 256 ? 0 : sz));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)frames[i].Length);
                bw.Write((uint)offset);
                offset += frames[i].Length;
            }

            for (int i = 0; i < frames.Count; i++)
                bw.Write(frames[i]);
        }
    }

    private static void WritePreviewSheet(List<Bitmap> bitmaps, int[] sizes, string path)
    {
        int w = 780, h = 620;
        using (var sheet = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(sheet))
        {
            g.FillRectangle(new SolidBrush(Color.FromArgb(18, 22, 30)), 0, 0, w, h / 2);
            g.FillRectangle(new SolidBrush(Color.FromArgb(243, 246, 250)), 0, h / 2, w, h / 2);

            using (var font = new Font("Segoe UI", 9.5f))
            {
                int x = 24;
                for (int i = sizes.Length - 1; i >= 0; i--)
                {
                    int sz = sizes[i];
                    int yDark = (h / 4) - (sz / 2);
                    int yLight = (3 * h / 4) - (sz / 2);
                    g.DrawImage(bitmaps[i], x, yDark, sz, sz);
                    g.DrawImage(bitmaps[i], x, yLight, sz, sz);
                    g.DrawString(sz.ToString(), font, Brushes.LightGray, x, h / 2 - 22);
                    g.DrawString(sz.ToString(), font, Brushes.DimGray, x, h - 22);
                    x += sz + 22;
                }
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }
}
"@

Add-Type -TypeDefinition $csharp -ReferencedAssemblies System.Drawing
if ([string]::IsNullOrWhiteSpace($SourcePath)) {
    [ConceptBIconBuilder]::BuildFromConceptB($AccentHex, $OutIco, $OutPng, $PreviewSheet)
} else {
    [ConceptBIconBuilder]::BuildFromImage($SourcePath, $OutIco, $OutPng, $PreviewSheet)
}

Write-Host "Built crisp Concept B multi-size ICO: $OutIco ($((Get-Item $OutIco).Length) bytes)" -ForegroundColor Green
Write-Host "Built crisp Concept B 256px PNG: $OutPng ($((Get-Item $OutPng).Length) bytes)" -ForegroundColor Green
