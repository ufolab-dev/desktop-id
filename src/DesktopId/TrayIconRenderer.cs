using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace DesktopId;

internal static partial class TrayIconRenderer
{
    private static readonly Color LightTaskbarTextColor = Color.FromArgb(255, 24, 24, 24);
    private static readonly Color DarkTaskbarTextColor = Color.White;

    public static Icon RenderTextIcon(string text, bool isLightTaskbar, Size iconSize)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        if (iconSize.Width <= 0 || iconSize.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(iconSize), "Icon dimensions must be positive.");
        }

        using var bitmap = new Bitmap(iconSize.Width, iconSize.Height, PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Transparent);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            Color textColor = isLightTaskbar ? LightTaskbarTextColor : DarkTaskbarTextColor;
            using var brush = new SolidBrush(textColor);
            using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
            format.Alignment = StringAlignment.Center;
            format.LineAlignment = StringAlignment.Center;
            format.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;

            using Font font = CreateFittedFont(graphics, text, iconSize, format);
            var layoutRect = new RectangleF(0, 0, iconSize.Width, iconSize.Height);
            graphics.DrawString(text, font, brush, layoutRect, format);
        }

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

    private static Font CreateFittedFont(Graphics graphics, string text, Size iconSize, StringFormat format)
    {
        float maxWidth = iconSize.Width * 0.94f;
        float maxHeight = iconSize.Height * 0.94f;
        float fontSize = iconSize.Height * 0.88f;
        const float minFontSize = 6f;

        while (fontSize > minFontSize)
        {
            var candidate = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            SizeF measured = graphics.MeasureString(text, candidate, PointF.Empty, format);
            if (measured.Width <= maxWidth && measured.Height <= maxHeight)
            {
                return candidate;
            }

            candidate.Dispose();
            fontSize -= 0.5f;
        }

        return new Font("Segoe UI", minFontSize, FontStyle.Bold, GraphicsUnit.Pixel);
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);
}
