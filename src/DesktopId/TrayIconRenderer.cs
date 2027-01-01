using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace DesktopId;

internal static partial class TrayIconRenderer
{
    private static readonly Color LightTaskbarTextColor = Color.FromArgb(255, 24, 24, 24);
    private static readonly Color DarkTaskbarTextColor = Color.White;
    private const int SecondaryLayerAlpha = 190;
    private const int MaxAfterglowAlpha = 72;

    public static Icon RenderTextIcon(
        string text,
        bool isLightTaskbar,
        Size iconSize,
        TrayIconStyle style = AppSettings.DefaultIconStyle,
        float highlightLevel = 0f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        if (iconSize.Width <= 0 || iconSize.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(iconSize), "Icon dimensions must be positive.");
        }

        if (!Enum.IsDefined(style))
        {
            throw new ArgumentOutOfRangeException(nameof(style), style, "Unsupported tray icon style.");
        }

        if (float.IsNaN(highlightLevel) || highlightLevel < 0f || highlightLevel > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(highlightLevel), highlightLevel, "Highlight level must be between 0.0 and 1.0.");
        }

        using var bitmap = RenderBitmap(text, isLightTaskbar, iconSize, style, highlightLevel);
        return CreateIconFromBitmap(bitmap);
    }

    internal static Bitmap RenderBitmap(
        string text,
        bool isLightTaskbar,
        Size iconSize,
        TrayIconStyle style = AppSettings.DefaultIconStyle,
        float highlightLevel = 0f)
    {
        if (float.IsNaN(highlightLevel) || highlightLevel < 0f || highlightLevel > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(highlightLevel), highlightLevel, "Highlight level must be between 0.0 and 1.0.");
        }

        var bitmap = new Bitmap(iconSize.Width, iconSize.Height, PixelFormat.Format32bppArgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        Color foreground = isLightTaskbar ? LightTaskbarTextColor : DarkTaskbarTextColor;
        Color secondaryForeground = Color.FromArgb(SecondaryLayerAlpha, foreground.R, foreground.G, foreground.B);

        RectangleF innerArea = DrawFrame(graphics, iconSize, style, foreground, secondaryForeground);
        bool isFramed = style != TrayIconStyle.PlainNumber;

        if (highlightLevel >= 1f)
        {
            DrawInvertedScreenBadge(bitmap, text, foreground, innerArea, iconSize, style, isFramed);
            return bitmap;
        }

        if (highlightLevel > 0f)
        {
            int afterglowAlpha = Math.Clamp((int)MathF.Round(MaxAfterglowAlpha * highlightLevel), 0, 255);
            if (afterglowAlpha > 0)
            {
                using GraphicsPath fillPath = CreateScreenFillPath(iconSize, style, innerArea);
                using var glowBrush = new SolidBrush(Color.FromArgb(afterglowAlpha, foreground.R, foreground.G, foreground.B));
                graphics.FillPath(glowBrush, fillPath);
            }
        }

        DrawCenteredDigit(graphics, text, foreground, innerArea, iconSize, isFramed);

        return bitmap;
    }

    private static unsafe void DrawInvertedScreenBadge(
        Bitmap targetBitmap,
        string text,
        Color foreground,
        RectangleF innerArea,
        Size iconSize,
        TrayIconStyle style,
        bool isFramed)
    {
        int w = iconSize.Width;
        int h = iconSize.Height;

        using var fillBitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics fillGraphics = Graphics.FromImage(fillBitmap))
        using (GraphicsPath fillPath = CreateScreenFillPath(iconSize, style, innerArea))
        using (var fillBrush = new SolidBrush(foreground))
        {
            fillGraphics.Clear(Color.Transparent);
            fillGraphics.SmoothingMode = SmoothingMode.AntiAlias;
            fillGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            fillGraphics.FillPath(fillBrush, fillPath);
        }

        using var glyphMask = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics maskGraphics = Graphics.FromImage(glyphMask))
        {
            maskGraphics.Clear(Color.Transparent);
            maskGraphics.SmoothingMode = SmoothingMode.AntiAlias;
            maskGraphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            maskGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            maskGraphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            DrawCenteredDigit(maskGraphics, text, Color.White, innerArea, iconSize, isFramed);
        }

        var rect = new Rectangle(0, 0, w, h);
        BitmapData dstData = targetBitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        BitmapData fillData = fillBitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData maskData = glyphMask.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            uint rgb = ((uint)foreground.R << 16) | ((uint)foreground.G << 8) | foreground.B;
            for (int y = 0; y < h; y++)
            {
                uint* dstRow = (uint*)((byte*)dstData.Scan0 + y * dstData.Stride);
                uint* fillRow = (uint*)((byte*)fillData.Scan0 + y * fillData.Stride);
                uint* maskRow = (uint*)((byte*)maskData.Scan0 + y * maskData.Stride);
                for (int x = 0; x < w; x++)
                {
                    int fA = (int)(fillRow[x] >> 24);
                    if (fA <= 0)
                    {
                        continue;
                    }

                    int dA = (int)(dstRow[x] >> 24);
                    int mA = (int)(maskRow[x] >> 24);
                    int combinedA = Math.Min(255, dA + fA);
                    int finalA = (combinedA * (255 - mA) + 127) / 255;

                    dstRow[x] = finalA <= 0 ? 0u : ((uint)finalA << 24) | rgb;
                }
            }
        }
        finally
        {
            glyphMask.UnlockBits(maskData);
            fillBitmap.UnlockBits(fillData);
            targetBitmap.UnlockBits(dstData);
        }
    }

    private static GraphicsPath CreateScreenFillPath(Size iconSize, TrayIconStyle style, RectangleF innerArea)
    {
        float s = Math.Min(iconSize.Width, iconSize.Height);
        if (style == TrayIconStyle.PlainNumber)
        {
            var badgeRect = new RectangleF(0.5f, 0.5f, Math.Max(1f, iconSize.Width - 1f), Math.Max(1f, iconSize.Height - 1f));
            return CreateRoundedRectPath(badgeRect, MathF.Max(3f, s * 0.22f));
        }

        if (style == TrayIconStyle.RoundedBadge)
        {
            int bezel = Math.Max(1, (int)MathF.Round(s * 0.09f));
            float radius = MathF.Max(3f, s * 0.22f);
            float innerRadius = MathF.Max(1f, radius - bezel);
            return CreateRoundedRectPath(innerArea, innerRadius);
        }

        var path = new GraphicsPath();
        path.AddRectangle(innerArea);
        return path;
    }

    private static RectangleF DrawFrame(
        Graphics graphics,
        Size iconSize,
        TrayIconStyle style,
        Color foreground,
        Color secondaryForeground) => style switch
        {
            TrayIconStyle.DesktopTaskbar => DrawDesktopTaskbarFrame(graphics, iconSize, foreground),
            TrayIconStyle.StackedDesktops => DrawStackedDesktopsFrame(graphics, iconSize, foreground, secondaryForeground),
            TrayIconStyle.Monitor => DrawMonitorFrame(graphics, iconSize, foreground),
            TrayIconStyle.RoundedBadge => DrawRoundedBadgeFrame(graphics, iconSize, foreground),
            TrayIconStyle.Carousel => DrawCarouselFrame(graphics, iconSize, foreground, secondaryForeground),
            TrayIconStyle.Laptop => DrawLaptopFrame(graphics, iconSize, foreground),
            TrayIconStyle.PlainNumber => new RectangleF(0, 0, iconSize.Width, iconSize.Height),
            _ => new RectangleF(0, 0, iconSize.Width, iconSize.Height),
        };

    private static RectangleF DrawDesktopTaskbarFrame(Graphics graphics, Size iconSize, Color foreground)
    {
        int w = iconSize.Width;
        int h = iconSize.Height;
        int s = Math.Min(w, h);

        int bezel = Math.Max(1, (int)MathF.Round(s * 0.08f));
        int vPad = Math.Max(1, (int)MathF.Round(h * 0.06f));
        int taskbarH = s == 16 ? 3 : Math.Max(2, (int)MathF.Round(h * 0.16f));
        float outerHeight = Math.Max(bezel + taskbarH + 1, h - vPad * 2);
        float radius = bezel == 1 ? 1.75f : MathF.Max(2f, s * 0.12f);

        var outerRect = new RectangleF(0, vPad, w, outerHeight);
        var innerScreen = new RectangleF(
            bezel,
            vPad + bezel,
            Math.Max(1f, w - 2 * bezel),
            Math.Max(1f, outerRect.Height - bezel - taskbarH));

        using var brush = new SolidBrush(foreground);
        using (var framePath = new GraphicsPath(FillMode.Alternate))
        using (var outerPath = CreateRoundedRectPath(outerRect, radius))
        {
            framePath.AddPath(outerPath, connect: false);
            framePath.AddRectangle(innerScreen);
            graphics.FillPath(brush, framePath);
        }

        // Subtle centered Windows 11 taskbar app pips punched out of the bottom bar.
        int pipSize = s >= 24 ? 2 : 1;
        int pipGap = s >= 24 ? 2 : 1;
        const int pipCount = 3;
        int totalPipW = pipCount * pipSize + (pipCount - 1) * pipGap;
        int pipStartX = (w - totalPipW) / 2;
        int pipY = (int)outerRect.Bottom - taskbarH + (taskbarH - pipSize) / 2;

        if (pipStartX > bezel && pipY >= 0 && pipY + pipSize <= h)
        {
            CompositingMode prevCompositing = graphics.CompositingMode;
            SmoothingMode prevSmoothing = graphics.SmoothingMode;
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.SmoothingMode = SmoothingMode.None;
            using var clearBrush = new SolidBrush(Color.Transparent);
            for (int i = 0; i < pipCount; i++)
            {
                graphics.FillRectangle(clearBrush, pipStartX + i * (pipSize + pipGap), pipY, pipSize, pipSize);
            }

            graphics.CompositingMode = prevCompositing;
            graphics.SmoothingMode = prevSmoothing;
        }

        return innerScreen;
    }

    private static RectangleF DrawStackedDesktopsFrame(
        Graphics graphics,
        Size iconSize,
        Color foreground,
        Color secondaryForeground)
    {
        int w = iconSize.Width;
        int h = iconSize.Height;
        int s = Math.Min(w, h);

        int bezel = Math.Max(1, (int)MathF.Round(s * 0.08f));
        int gap = Math.Max(1, (int)MathF.Round(s * 0.06f));
        int offset = s == 24 ? 4 : bezel + gap;
        float radius = bezel == 1 ? 1.75f : MathF.Max(2f, s * 0.12f);

        float cardW = Math.Max(bezel * 2 + 1, w - offset);
        float cardH = Math.Max(bezel * 2 + 1, h - offset);

        var frontOuter = new RectangleF(0, offset, cardW, cardH);
        var innerScreen = new RectangleF(
            bezel,
            offset + bezel,
            Math.Max(1f, cardW - 2 * bezel),
            Math.Max(1f, cardH - 2 * bezel));

        var backOuter = new RectangleF(offset, 0, cardW, cardH);
        var backInner = new RectangleF(
            offset + bezel,
            bezel,
            Math.Max(1f, cardW - 2 * bezel),
            Math.Max(1f, cardH - 2 * bezel));

        using (var backBrush = new SolidBrush(secondaryForeground))
        using (var backPath = new GraphicsPath(FillMode.Alternate))
        using (var backOuterPath = CreateRoundedRectPath(backOuter, radius))
        {
            backPath.AddPath(backOuterPath, connect: false);
            backPath.AddRectangle(backInner);
            graphics.FillPath(backBrush, backPath);
        }

        // Clear a crisp gap around the front desktop so the back desktop peeks cleanly behind it.
        var clearRect = new RectangleF(0, offset - gap, frontOuter.Width + gap, frontOuter.Height + gap);
        CompositingMode prevCompositing = graphics.CompositingMode;
        graphics.CompositingMode = CompositingMode.SourceCopy;
        using (var clearBrush = new SolidBrush(Color.Transparent))
        using (var clearPath = CreateRoundedRectPath(clearRect, radius + gap * 0.5f))
        {
            graphics.FillPath(clearBrush, clearPath);
        }

        graphics.CompositingMode = prevCompositing;

        using (var frontBrush = new SolidBrush(foreground))
        using (var frontPath = new GraphicsPath(FillMode.Alternate))
        using (var frontOuterPath = CreateRoundedRectPath(frontOuter, radius))
        {
            frontPath.AddPath(frontOuterPath, connect: false);
            frontPath.AddRectangle(innerScreen);
            graphics.FillPath(frontBrush, frontPath);
        }

        return innerScreen;
    }

    private static RectangleF DrawMonitorFrame(Graphics graphics, Size iconSize, Color foreground)
    {
        int w = iconSize.Width;
        int h = iconSize.Height;
        int s = Math.Min(w, h);

        int bezel = Math.Max(1, (int)MathF.Round(s * 0.085f));
        int baseH = bezel;
        int neckH = Math.Max(2, (int)MathF.Round(h * 0.125f));
        int frameH = Math.Max(bezel * 2 + 1, h - neckH - baseH);
        float radius = bezel == 1 ? 1.5f : MathF.Max(2f, s * 0.12f);

        var outerRect = new RectangleF(0, 0, w, frameH);
        var innerScreen = new RectangleF(
            bezel,
            bezel,
            Math.Max(1f, w - 2 * bezel),
            Math.Max(1f, frameH - 2 * bezel));

        using var brush = new SolidBrush(foreground);

        using (var framePath = new GraphicsPath(FillMode.Alternate))
        using (var outerPath = CreateRoundedRectPath(outerRect, radius))
        {
            framePath.AddPath(outerPath, connect: false);
            framePath.AddRectangle(innerScreen);
            graphics.FillPath(brush, framePath);
        }

        float centerX = w / 2f;
        PointF[] neck =
        [
            new PointF(centerX - w * 0.11f, frameH - 0.5f),
            new PointF(centerX + w * 0.11f, frameH - 0.5f),
            new PointF(centerX + w * 0.14f, frameH + neckH + 0.5f),
            new PointF(centerX - w * 0.14f, frameH + neckH + 0.5f),
        ];
        graphics.FillPolygon(brush, neck);

        float baseW = MathF.Round(w * 0.54f);
        if (w % 2 == 0 && (int)baseW % 2 != 0)
        {
            baseW += 1f;
        }

        var baseRect = new RectangleF((w - baseW) / 2f, h - baseH, baseW, baseH);
        if (baseH <= 1)
        {
            graphics.FillRectangle(brush, baseRect);
        }
        else
        {
            using var basePath = CreateRoundedRectPath(baseRect, baseH / 2f);
            graphics.FillPath(brush, basePath);
        }

        return innerScreen;
    }

    private static RectangleF DrawRoundedBadgeFrame(Graphics graphics, Size iconSize, Color foreground)
    {
        int w = iconSize.Width;
        int h = iconSize.Height;
        int s = Math.Min(w, h);

        int bezel = Math.Max(1, (int)MathF.Round(s * 0.09f));
        float radius = MathF.Max(3f, s * 0.22f);
        float innerRadius = MathF.Max(1f, radius - bezel);

        var outerRect = new RectangleF(0, 0, w, h);
        var innerScreen = new RectangleF(
            bezel,
            bezel,
            Math.Max(1f, w - 2 * bezel),
            Math.Max(1f, h - 2 * bezel));

        using var brush = new SolidBrush(foreground);
        using var framePath = new GraphicsPath(FillMode.Alternate);
        using var outerPath = CreateRoundedRectPath(outerRect, radius);
        using var innerPath = CreateRoundedRectPath(innerScreen, innerRadius);
        framePath.AddPath(outerPath, connect: false);
        framePath.AddPath(innerPath, connect: false);
        graphics.FillPath(brush, framePath);

        return innerScreen;
    }

    private static RectangleF DrawCarouselFrame(
        Graphics graphics,
        Size iconSize,
        Color foreground,
        Color secondaryForeground)
    {
        int w = iconSize.Width;
        int h = iconSize.Height;
        int s = Math.Min(w, h);

        int bezel = Math.Max(1, (int)MathF.Round(s * 0.08f));
        int sideW = bezel;
        int sideGap = Math.Max(1, (int)MathF.Round(w * 0.065f));
        int centerX = sideW + sideGap;
        int centerW = Math.Max(bezel * 2 + 1, w - centerX * 2);
        int vPad = Math.Max(1, (int)MathF.Round(h * 0.06f));
        int centerH = Math.Max(bezel * 2 + 1, h - vPad * 2);
        float radius = bezel == 1 ? 1.5f : MathF.Max(2f, s * 0.11f);

        var centerOuter = new RectangleF(centerX, vPad, centerW, centerH);
        var innerScreen = new RectangleF(
            centerX + bezel,
            vPad + bezel,
            Math.Max(1f, centerW - 2 * bezel),
            Math.Max(1f, centerH - 2 * bezel));

        using (var brush = new SolidBrush(foreground))
        using (var framePath = new GraphicsPath(FillMode.Alternate))
        using (var outerPath = CreateRoundedRectPath(centerOuter, radius))
        {
            framePath.AddPath(outerPath, connect: false);
            framePath.AddRectangle(innerScreen);
            graphics.FillPath(brush, framePath);
        }

        int sidePadY = Math.Max(3, (int)MathF.Round(h * 0.19f));
        int sideH = Math.Max(1, h - sidePadY * 2);
        var leftBar = new RectangleF(0, sidePadY, sideW, sideH);
        var rightBar = new RectangleF(w - sideW, sidePadY, sideW, sideH);

        using var sideBrush = new SolidBrush(secondaryForeground);
        if (sideW <= 1)
        {
            graphics.FillRectangle(sideBrush, leftBar);
            graphics.FillRectangle(sideBrush, rightBar);
        }
        else
        {
            using var leftPath = CreateRoundedRectPath(leftBar, sideW / 2f);
            using var rightPath = CreateRoundedRectPath(rightBar, sideW / 2f);
            graphics.FillPath(sideBrush, leftPath);
            graphics.FillPath(sideBrush, rightPath);
        }

        return innerScreen;
    }

    private static RectangleF DrawLaptopFrame(Graphics graphics, Size iconSize, Color foreground)
    {
        int w = iconSize.Width;
        int h = iconSize.Height;
        int s = Math.Min(w, h);

        int bezel = Math.Max(1, (int)MathF.Round(s * 0.08f));
        int inset = Math.Max(1, (int)MathF.Round(w * 0.08f));
        int baseH = Math.Max(2, (int)MathF.Round(h * 0.14f));
        int topPad = Math.Max(1, (int)MathF.Round(h * 0.06f));
        int screenH = Math.Max(bezel * 2 + 1, h - topPad - baseH);
        float radius = bezel == 1 ? 1.5f : MathF.Max(2f, s * 0.11f);

        var screenOuter = new RectangleF(inset, topPad, Math.Max(bezel * 2 + 1, w - inset * 2), screenH + 0.5f);
        var innerScreen = new RectangleF(
            inset + bezel,
            topPad + bezel,
            Math.Max(1f, w - 2 * (inset + bezel)),
            Math.Max(1f, screenH - 2 * bezel));

        using var brush = new SolidBrush(foreground);
        using (var framePath = new GraphicsPath(FillMode.Alternate))
        using (var outerPath = CreateRoundedRectPath(screenOuter, radius))
        {
            framePath.AddPath(outerPath, connect: false);
            framePath.AddRectangle(innerScreen);
            graphics.FillPath(brush, framePath);
        }

        var baseRect = new RectangleF(0, h - baseH, w, baseH);
        using var basePath = CreateBottomRoundedRectPath(baseRect, MathF.Max(1f, baseH * 0.55f));
        graphics.FillPath(brush, basePath);

        return innerScreen;
    }

    private static void DrawCenteredDigit(
        Graphics graphics,
        string text,
        Color foreground,
        RectangleF innerArea,
        Size iconSize,
        bool isFramed)
    {
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.Alignment = StringAlignment.Near;
        format.LineAlignment = StringAlignment.Near;
        format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;

        float padX = isFramed ? MathF.Max(1f, innerArea.Width * 0.12f) : innerArea.Width * 0.04f;
        float padY = isFramed ? MathF.Max(1.25f, innerArea.Height * 0.14f) : innerArea.Height * 0.04f;
        float maxW = MathF.Max(1f, innerArea.Width - padX * 2f);
        float maxH = MathF.Max(1f, innerArea.Height - padY * 2f);

        float emSize = innerArea.Height * 1.35f;
        const float minFontSize = 4f;

        using var family = new FontFamily("Segoe UI");
        while (emSize > minFontSize)
        {
            using var path = new GraphicsPath();
            path.AddString(text, family, (int)FontStyle.Bold, emSize, PointF.Empty, format);
            RectangleF bounds = path.GetBounds();
            if (bounds.Width <= maxW && bounds.Height <= maxH)
            {
                break;
            }

            emSize -= 0.5f;
        }

        // Render hinted glyph to a temporary surface and align by actual visible ink pixels.
        int scratchSize = Math.Max(iconSize.Width, iconSize.Height) * 2;
        using var scratch = new Bitmap(scratchSize, scratchSize, PixelFormat.Format32bppArgb);
        using (Graphics scratchGraphics = Graphics.FromImage(scratch))
        using (var font = new Font(family, emSize, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(foreground))
        {
            scratchGraphics.Clear(Color.Transparent);
            scratchGraphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            scratchGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            scratchGraphics.DrawString(text, font, brush, 4f, 4f, format);
        }

        Rectangle fullInkBounds = MeasureInkBounds(scratch, alphaThreshold: 1);
        if (fullInkBounds.IsEmpty)
        {
            return;
        }

        // Use strong visible ink (A >= 64) for vertical cap-height balance, and alpha-weighted
        // center of mass for horizontal placement so asymmetric digits like "1" and "4" stay centered.
        Rectangle tightInkBounds = MeasureInkBounds(scratch, alphaThreshold: 64);
        if (tightInkBounds.IsEmpty)
        {
            tightInkBounds = fullInkBounds;
        }

        double totalAlpha = 0;
        double weightedX = 0;
        for (int y = fullInkBounds.Top; y < fullInkBounds.Bottom; y++)
        {
            for (int x = fullInkBounds.Left; x < fullInkBounds.Right; x++)
            {
                int alpha = scratch.GetPixel(x, y).A;
                if (alpha > 0)
                {
                    totalAlpha += alpha;
                    weightedX += alpha * (x + 0.5);
                }
            }
        }

        double opticalCenterX = totalAlpha > 0
            ? weightedX / totalAlpha
            : tightInkBounds.Left + tightInkBounds.Width / 2.0;
        double innerCenterX = innerArea.X + innerArea.Width / 2.0;
        double tightCenterY = tightInkBounds.Top + tightInkBounds.Height / 2.0;
        double innerCenterY = innerArea.Y + innerArea.Height / 2.0;

        int shiftX = (int)Math.Round(innerCenterX - opticalCenterX);
        int shiftY = (int)Math.Round(innerCenterY - tightCenterY);

        int minShiftX = (int)MathF.Ceiling(innerArea.Left) - tightInkBounds.Left;
        int maxShiftX = (int)MathF.Floor(innerArea.Right) - tightInkBounds.Right;
        if (minShiftX <= maxShiftX)
        {
            shiftX = Math.Clamp(shiftX, minShiftX, maxShiftX);
        }

        int minShiftY = (int)MathF.Ceiling(innerArea.Top) - tightInkBounds.Top;
        int maxShiftY = (int)MathF.Floor(innerArea.Bottom) - tightInkBounds.Bottom;
        if (minShiftY <= maxShiftY)
        {
            shiftY = Math.Clamp(shiftY, minShiftY, maxShiftY);
        }

        int destX = fullInkBounds.Left + shiftX;
        int destY = fullInkBounds.Top + shiftY;

        InterpolationMode prevInterpolation = graphics.InterpolationMode;
        PixelOffsetMode prevPixelOffset = graphics.PixelOffsetMode;
        graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.SetClip(innerArea);
        graphics.DrawImage(
            scratch,
            new Rectangle(destX, destY, fullInkBounds.Width, fullInkBounds.Height),
            fullInkBounds,
            GraphicsUnit.Pixel);
        graphics.ResetClip();
        graphics.InterpolationMode = prevInterpolation;
        graphics.PixelOffsetMode = prevPixelOffset;
    }

    private static Rectangle MeasureInkBounds(Bitmap bitmap, int alphaThreshold)
    {
        int minX = bitmap.Width;
        int minY = bitmap.Height;
        int maxX = -1;
        int maxY = -1;

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).A >= alphaThreshold)
                {
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
        }

        return maxX < minX
            ? Rectangle.Empty
            : Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }

    private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        float diameter = MathF.Min(radius * 2f, MathF.Min(rect.Width, rect.Height));
        if (diameter <= 0.1f)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static GraphicsPath CreateBottomRoundedRectPath(RectangleF rect, float bottomRadius)
    {
        var path = new GraphicsPath();
        float diameter = MathF.Min(bottomRadius * 2f, MathF.Min(rect.Width, rect.Height * 2f));
        if (diameter <= 0.1f)
        {
            path.AddRectangle(rect);
            return path;
        }

        float radius = diameter / 2f;
        path.AddLine(rect.X, rect.Y, rect.Right, rect.Y);
        path.AddLine(rect.Right, rect.Y, rect.Right, rect.Bottom - radius);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddLine(rect.Right - radius, rect.Bottom, rect.X + radius, rect.Bottom);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.AddLine(rect.X, rect.Bottom - radius, rect.X, rect.Y);
        path.CloseFigure();
        return path;
    }

    private static Icon CreateIconFromBitmap(Bitmap bitmap)
    {
        nint hIcon = bitmap.GetHicon();
        try
        {
            using Icon tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);
}
