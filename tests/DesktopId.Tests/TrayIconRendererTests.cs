using System.Drawing;
using DesktopId;
using Xunit;

namespace DesktopId.Tests;

public sealed class TrayIconRendererTests
{
    public static IEnumerable<object[]> AllStyles()
    {
        foreach (TrayIconStyle style in Enum.GetValues<TrayIconStyle>())
        {
            yield return [style];
        }
    }

    [Theory]
    [MemberData(nameof(AllStyles))]
    public void RenderTextIcon_DarkTaskbar_RendersLightPixelsOnTransparentBackground(TrayIconStyle style)
    {
        var size = new Size(16, 16);
        using Icon icon = TrayIconRenderer.RenderTextIcon("1", isLightTaskbar: false, size, style);

        Assert.Equal(size, icon.Size);

        using Bitmap bitmap = icon.ToBitmap();
        bool hasTransparentPixel = false;
        bool hasBrightPixel = false;

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color pixel = bitmap.GetPixel(x, y);
                if (pixel.A == 0)
                {
                    hasTransparentPixel = true;
                }
                else if (pixel.A > 128 && pixel.R > 200 && pixel.G > 200 && pixel.B > 200)
                {
                    hasBrightPixel = true;
                }
            }
        }

        Assert.True(hasTransparentPixel, $"Expected transparent background pixels for {style}.");
        Assert.True(hasBrightPixel, $"Expected bright foreground pixels for dark taskbar ({style}).");
    }

    [Theory]
    [MemberData(nameof(AllStyles))]
    public void RenderTextIcon_LightTaskbar_RendersDarkPixelsAtHighDpi(TrayIconStyle style)
    {
        var size = new Size(32, 32);
        using Icon icon = TrayIconRenderer.RenderTextIcon("1", isLightTaskbar: true, size, style);

        Assert.Equal(size, icon.Size);

        using Bitmap bitmap = icon.ToBitmap();
        bool hasTransparentPixel = false;
        bool hasDarkPixel = false;

        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color pixel = bitmap.GetPixel(x, y);
                if (pixel.A == 0)
                {
                    hasTransparentPixel = true;
                }
                else if (pixel.A > 128 && pixel.R < 64 && pixel.G < 64 && pixel.B < 64)
                {
                    hasDarkPixel = true;
                }
            }
        }

        Assert.True(hasTransparentPixel, $"Expected transparent background pixels for {style}.");
        Assert.True(hasDarkPixel, $"Expected dark foreground pixels for light taskbar ({style}).");
    }

    [Theory]
    [InlineData("1", 16)]
    [InlineData("4", 20)]
    [InlineData("9", 24)]
    [InlineData("10", 16)]
    [InlineData("12", 32)]
    public void RenderTextIcon_VariousLabelsAndSizes_ProducesValidIcon(string label, int dimension)
    {
        var size = new Size(dimension, dimension);
        using Icon icon = TrayIconRenderer.RenderTextIcon(label, isLightTaskbar: false, size);

        Assert.Equal(size, icon.Size);
        Assert.NotEqual(nint.Zero, icon.Handle);
    }

    [Theory]
    [MemberData(nameof(AllStyles))]
    public void RenderTextIcon_DifferentDigits_ProduceDistinctBitmaps(TrayIconStyle style)
    {
        var size = new Size(24, 24);
        using Bitmap one = TrayIconRenderer.RenderBitmap("1", isLightTaskbar: false, size, style);
        using Bitmap two = TrayIconRenderer.RenderBitmap("2", isLightTaskbar: false, size, style);
        using Bitmap nine = TrayIconRenderer.RenderBitmap("9", isLightTaskbar: false, size, style);

        Assert.True(CountDifferingPixels(one, two) > 0, $"Expected '1' and '2' to differ for {style}.");
        Assert.True(CountDifferingPixels(two, nine) > 0, $"Expected '2' and '9' to differ for {style}.");
    }

    [Fact]
    public void RenderBitmap_MonitorStyle_HasStandAtBottomCenterWithTransparentBottomCorners()
    {
        var size = new Size(24, 24);
        using Bitmap bitmap = TrayIconRenderer.RenderBitmap("2", isLightTaskbar: false, size, TrayIconStyle.Monitor);

        Assert.Equal(0, bitmap.GetPixel(0, size.Height - 1).A);
        Assert.Equal(0, bitmap.GetPixel(size.Width - 1, size.Height - 1).A);
        Assert.True(bitmap.GetPixel(size.Width / 2, size.Height - 1).A > 128, "Expected monitor base at bottom center.");
    }

    [Fact]
    public void RenderBitmap_StackedDesktopsStyle_HasBackLayerPeekAndTransparentTopLeftCorner()
    {
        var size = new Size(24, 24);
        using Bitmap bitmap = TrayIconRenderer.RenderBitmap("2", isLightTaskbar: false, size, TrayIconStyle.StackedDesktops);

        Assert.Equal(0, bitmap.GetPixel(0, 0).A);
        Assert.True(bitmap.GetPixel(size.Width / 2, 0).A > 100, "Expected back desktop top edge near top center.");
    }

    [Fact]
    public void RenderBitmap_DesktopTaskbarStyle_HasTopBezelAndBottomTaskbarPips()
    {
        var size = new Size(24, 24);
        using Bitmap bitmap = TrayIconRenderer.RenderBitmap("2", isLightTaskbar: false, size, TrayIconStyle.DesktopTaskbar);

        // Centered taskbar strip has 3 transparent cutout pips near the bottom center.
        int centerPipY = size.Height - 4;
        bool hasTransparentPip = false;
        for (int x = size.Width / 2 - 4; x <= size.Width / 2 + 4; x++)
        {
            if (bitmap.GetPixel(x, centerPipY).A == 0)
            {
                hasTransparentPip = true;
                break;
            }
        }

        Assert.True(hasTransparentPip, "Expected transparent Windows taskbar app pips in bottom bar.");
    }

    [Theory]
    [InlineData("1", 16)]
    [InlineData("1", 20)]
    [InlineData("1", 24)]
    [InlineData("1", 32)]
    [InlineData("4", 24)]
    [InlineData("8", 24)]
    public void RenderBitmap_PlainNumber_OpticallyCentersDigitHorizontally(string digit, int dimension)
    {
        var size = new Size(dimension, dimension);
        using Bitmap bitmap = TrayIconRenderer.RenderBitmap(digit, isLightTaskbar: false, size, TrayIconStyle.PlainNumber);

        double totalAlpha = 0;
        double weightedX = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                int alpha = bitmap.GetPixel(x, y).A;
                if (alpha > 0)
                {
                    totalAlpha += alpha;
                    weightedX += alpha * (x + 0.5);
                }
            }
        }

        Assert.True(totalAlpha > 0);
        double opticalCenterX = weightedX / totalAlpha;
        double expectedCenterX = dimension / 2.0;
        Assert.InRange(Math.Abs(opticalCenterX - expectedCenterX), 0.0, 0.55);
    }

    [Fact]
    public void AllTrayIconStyles_HaveUniqueNonEmptyDisplayNames()
    {
        TrayIconStyle[] styles = Enum.GetValues<TrayIconStyle>();
        string[] names = styles.Select(s => s.GetDisplayName()).ToArray();

        Assert.All(names, name => Assert.False(string.IsNullOrWhiteSpace(name)));
        Assert.Equal(styles.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void RenderTextIcon_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentException>(() => TrayIconRenderer.RenderTextIcon("", false, new Size(16, 16)));
        Assert.Throws<ArgumentException>(() => TrayIconRenderer.RenderTextIcon("   ", false, new Size(16, 16)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrayIconRenderer.RenderTextIcon("1", false, new Size(0, 16)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrayIconRenderer.RenderTextIcon("1", false, new Size(16, -1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrayIconRenderer.RenderTextIcon("1", false, new Size(16, 16), (TrayIconStyle)999));
    }

    [Fact]
    public void RenderTextIcon_RepeatedCreationAndDisposal_Succeeds()
    {
        var size = new Size(16, 16);
        TrayIconStyle[] styles = Enum.GetValues<TrayIconStyle>();
        for (int i = 1; i <= 100; i++)
        {
            TrayIconStyle style = styles[i % styles.Length];
            using Icon icon = TrayIconRenderer.RenderTextIcon(i.ToString(), i % 2 == 0, size, style);
            Assert.Equal(size, icon.Size);
        }
    }

    private static int CountDifferingPixels(Bitmap a, Bitmap b)
    {
        int differences = 0;
        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                if (a.GetPixel(x, y) != b.GetPixel(x, y))
                {
                    differences++;
                }
            }
        }

        return differences;
    }
}
