using System.Drawing;
using DesktopId;
using Xunit;

namespace DesktopId.Tests;

public sealed class TrayIconRendererTests
{
    [Fact]
    public void RenderTextIcon_DarkTaskbar_RendersLightPixelsOnTransparentBackground()
    {
        var size = new Size(16, 16);
        using Icon icon = TrayIconRenderer.RenderTextIcon("1", isLightTaskbar: false, size);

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

        Assert.True(hasTransparentPixel, "Expected transparent background pixels.");
        Assert.True(hasBrightPixel, "Expected bright foreground pixels for dark taskbar.");
    }

    [Fact]
    public void RenderTextIcon_LightTaskbar_RendersDarkPixelsAtHighDpi()
    {
        var size = new Size(32, 32);
        using Icon icon = TrayIconRenderer.RenderTextIcon("1", isLightTaskbar: true, size);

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

        Assert.True(hasTransparentPixel, "Expected transparent background pixels.");
        Assert.True(hasDarkPixel, "Expected dark foreground pixels for light taskbar.");
    }

    [Theory]
    [InlineData("1", 16)]
    [InlineData("10", 16)]
    [InlineData("12", 24)]
    public void RenderTextIcon_VariousLabelsAndSizes_ProducesValidIcon(string label, int dimension)
    {
        var size = new Size(dimension, dimension);
        using Icon icon = TrayIconRenderer.RenderTextIcon(label, isLightTaskbar: false, size);

        Assert.Equal(size, icon.Size);
        Assert.NotEqual(nint.Zero, icon.Handle);
    }

    [Fact]
    public void RenderTextIcon_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentException>(() => TrayIconRenderer.RenderTextIcon("", false, new Size(16, 16)));
        Assert.Throws<ArgumentException>(() => TrayIconRenderer.RenderTextIcon("   ", false, new Size(16, 16)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrayIconRenderer.RenderTextIcon("1", false, new Size(0, 16)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrayIconRenderer.RenderTextIcon("1", false, new Size(16, -1)));
    }

    [Fact]
    public void RenderTextIcon_RepeatedCreationAndDisposal_Succeeds()
    {
        var size = new Size(16, 16);
        for (int i = 1; i <= 100; i++)
        {
            using Icon icon = TrayIconRenderer.RenderTextIcon(i.ToString(), i % 2 == 0, size);
            Assert.Equal(size, icon.Size);
        }
    }
}
