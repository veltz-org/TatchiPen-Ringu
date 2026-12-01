param(
    [string]$OutMasterPng = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutMasterPng)) {
    $OutMasterPng = Join-Path $repoRoot 'assets\TatchiPenRingu-1024.png'
}
New-Item -ItemType Directory -Path (Split-Path -Parent $OutMasterPng) -Force | Out-Null

Add-Type -AssemblyName System.Drawing

$code = @"
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

public static class FlatVectorIconRenderer
{
    public static void Render(string outPath)
    {
        const int S = 1024;
        using (var bmp = new Bitmap(S, S, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;

            // 1. Solid dark slate-navy rounded square (squircle) background with clean transparent corners
            float pad = 44f;
            float size = S - pad * 2f;
            float cornerR = size * 0.225f;
            using (var tilePath = CreateRoundedRect(pad, pad, size, size, cornerR))
            using (var bgBrush = new SolidBrush(Color.FromArgb(255, 24, 34, 50))) // #182232 solid dark slate-navy
            using (var rimPen = new Pen(Color.FromArgb(255, 42, 57, 82), 10f))
            {
                g.FillPath(bgBrush, tilePath);
                g.DrawPath(rimPen, tilePath);
            }

            float cx = S * 0.5f;
            float cy = S * 0.5f;

            // 2. Clean geometric segmented radial ring in matte light gray (#CBD5E1) and cobalt blue (#2574F5)
            float outerR = 336f;
            float innerR = 204f;
            int segCount = 8;
            float sliceDeg = 360f / segCount;
            float gapDeg = 9.5f;

            Color matteGray = Color.FromArgb(255, 203, 213, 225);   // #CBD5E1 matte light gray
            Color cobaltBlue = Color.FromArgb(255, 37, 116, 245);   // #2574F5 vibrant cobalt blue

            for (int i = 0; i < segCount; i++)
            {
                float startDeg = -90f - sliceDeg * 0.5f + i * sliceDeg + gapDeg * 0.5f;
                float sweepDeg = sliceDeg - gapDeg;
                // Alternating geometric blocks: cobalt blue on cardinal/highlight segments, matte light gray on alternating segments
                bool isBlue = (i % 2 == 0);
                using (var arcPath = CreateAnnularSegment(cx, cy, innerR, outerR, startDeg, sweepDeg))
                using (var brush = new SolidBrush(isBlue ? cobaltBlue : matteGray))
                {
                    g.FillPath(brush, arcPath);
                }
            }

            // Clean flat dark center hub circle with subtle slate border
            float hubR = 132f;
            using (var hubBrush = new SolidBrush(Color.FromArgb(255, 19, 27, 40)))
            using (var hubPen = new Pen(Color.FromArgb(255, 51, 68, 94), 8f))
            {
                g.FillEllipse(hubBrush, cx - hubR, cy - hubR, hubR * 2f, hubR * 2f);
                g.DrawEllipse(hubPen, cx - hubR, cy - hubR, hubR * 2f, hubR * 2f);
            }

            // 3. Minimal two-tone white-and-slate digital stylus diagonally across center (upper-right -> lower-left)
            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(-45f); // Local +X = upper-right (eraser cap), -X = lower-left (precision nib)

            // Crisp knockout halo in tile slate-navy so the flat 2D stylus separates cleanly from the ring
            float bodyHalfW = 46f;
            float bodyLeft = -238f;
            float bodyRight = 278f;
            float nibTipX = -376f;
            float capRight = 354f;

            using (var outlinePen = new Pen(Color.FromArgb(255, 24, 34, 50), 34f))
            {
                outlinePen.LineJoin = LineJoin.Round;
                outlinePen.StartCap = LineCap.Round;
                outlinePen.EndCap = LineCap.Round;
                using (var silhouette = BuildStylusSilhouette(nibTipX, bodyLeft, bodyRight, capRight, bodyHalfW))
                {
                    g.DrawPath(outlinePen, silhouette);
                }
            }

            // Two-tone flat stylus shaft: crisp pure white upper half (#F8FAFC) + matte cool slate lower half (#94A3B8)
            using (var topBrush = new SolidBrush(Color.FromArgb(255, 248, 250, 252)))
            using (var botBrush = new SolidBrush(Color.FromArgb(255, 148, 163, 184)))
            {
                g.FillRectangle(topBrush, bodyLeft, -bodyHalfW, bodyRight - bodyLeft, bodyHalfW);
                g.FillRectangle(botBrush, bodyLeft, 0f, bodyRight - bodyLeft, bodyHalfW);
            }

            // Eraser cap (upper-right): rounded two-tone dark slate cap with clean cobalt accent collar
            using (var collarBrush = new SolidBrush(cobaltBlue))
            {
                g.FillRectangle(collarBrush, bodyRight, -bodyHalfW, 20f, bodyHalfW * 2f);
            }
            using (var capPath = CreateRightRoundedRect(bodyRight + 20f, -bodyHalfW, capRight - (bodyRight + 20f), bodyHalfW * 2f, 26f))
            using (var capBrush = new SolidBrush(Color.FromArgb(255, 71, 85, 105))) // #475569 slate eraser cap
            {
                g.FillPath(capBrush, capPath);
            }
            // Subtle lighter highlight on top half of eraser cap
            using (var capTopPath = CreateRightRoundedRect(bodyRight + 20f, -bodyHalfW, capRight - (bodyRight + 20f), bodyHalfW, 22f))
            using (var capTopBrush = new SolidBrush(Color.FromArgb(255, 100, 116, 139)))
            {
                g.FillPath(capTopBrush, capTopPath);
            }

            // Tapered cone + precision nib (lower-left)
            PointF[] coneTop = { new PointF(bodyLeft, -bodyHalfW), new PointF(bodyLeft, 0f), new PointF(nibTipX + 40f, 0f), new PointF(nibTipX + 40f, -12f) };
            PointF[] coneBot = { new PointF(bodyLeft, 0f), new PointF(bodyLeft, bodyHalfW), new PointF(nibTipX + 40f, 12f), new PointF(nibTipX + 40f, 0f) };
            using (var ctBrush = new SolidBrush(Color.FromArgb(255, 226, 232, 240)))
            using (var cbBrush = new SolidBrush(Color.FromArgb(255, 100, 116, 139)))
            {
                g.FillPolygon(ctBrush, coneTop);
                g.FillPolygon(cbBrush, coneBot);
            }

            // Precision fine nib tip in dark charcoal-navy
            PointF[] nibPoly = { new PointF(nibTipX + 42f, -12f), new PointF(nibTipX + 42f, 12f), new PointF(nibTipX, 0f) };
            using (var nibBrush = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
            {
                g.FillPolygon(nibBrush, nibPoly);
            }

            // Raised side barrel button along the lower-middle shaft (distinct cobalt-accented dark pill)
            using (var btnRecess = CreateRoundedRect(-145f, -bodyHalfW - 14f, 156f, 30f, 14f))
            using (var btnFill = new SolidBrush(Color.FromArgb(255, 30, 41, 59)))
            using (var btnBorder = new Pen(cobaltBlue, 6f))
            {
                g.FillPath(btnFill, btnRecess);
                g.DrawPath(btnBorder, btnRecess);
            }

            g.Restore(state);
            bmp.Save(outPath, ImageFormat.Png);
        }
    }

    private static GraphicsPath BuildStylusSilhouette(float nibTipX, float bodyLeft, float bodyRight, float capRight, float halfW)
    {
        var p = new GraphicsPath();
        p.AddPolygon(new[]
        {
            new PointF(nibTipX, 0f),
            new PointF(bodyLeft, -halfW),
            new PointF(capRight - 14f, -halfW),
            new PointF(capRight, -halfW + 16f),
            new PointF(capRight, halfW - 16f),
            new PointF(capRight - 14f, halfW),
            new PointF(bodyLeft, halfW)
        });
        return p;
    }

    private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2f;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static GraphicsPath CreateRightRoundedRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = Math.Min(r * 2f, Math.Min(w * 2f, h));
        p.AddLine(x, y, x + w - d * 0.5f, y);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddLine(x + w, y + d * 0.5f, x + w, y + h - d * 0.5f);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddLine(x + w - d * 0.5f, y + h, x, y + h);
        p.CloseFigure();
        return p;
    }

    private static GraphicsPath CreateAnnularSegment(float cx, float cy, float innerR, float outerR, float startDeg, float sweepDeg)
    {
        var p = new GraphicsPath();
        p.AddArc(cx - outerR, cy - outerR, outerR * 2f, outerR * 2f, startDeg, sweepDeg);
        p.AddArc(cx - innerR, cy - innerR, innerR * 2f, innerR * 2f, startDeg + sweepDeg, -sweepDeg);
        p.CloseFigure();
        return p;
    }
}
"@

Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing
[FlatVectorIconRenderer]::Render($OutMasterPng)
Write-Host "Rendered crisp 1024x1024 flat 2D vector icon: $OutMasterPng" -ForegroundColor Green
