using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Skia.Tests.Imaging;

public sealed class ImageCodecInfoTests
{
    [Fact]
    public void GetImageEncoders_ReturnsAllBuiltInCodecsWithEncoderFlags()
    {
        ImageCodecInfo[] encoders = ImageCodecInfo.GetImageEncoders();

        Assert.Equal(7, encoders.Length);
        Assert.Contains(encoders, c => c.FormatID == ImageFormat.Bmp.Guid && c.MimeType == "image/bmp");
        Assert.Contains(encoders, c => c.FormatID == ImageFormat.Jpeg.Guid && c.MimeType == "image/jpeg");
        Assert.Contains(encoders, c => c.FormatID == ImageFormat.Gif.Guid && c.MimeType == "image/gif");
        Assert.Contains(encoders, c => c.FormatID == ImageFormat.Tiff.Guid && c.MimeType == "image/tiff");
        Assert.Contains(encoders, c => c.FormatID == ImageFormat.Png.Guid && c.MimeType == "image/png");
        Assert.Contains(encoders, c => c.FormatID == ImageFormat.Icon.Guid && c.MimeType == "image/x-icon");
        Assert.Contains(encoders, c => c.FormatID == ImageFormat.Webp.Guid && c.MimeType == "image/webp");

        foreach (ImageCodecInfo codec in encoders)
        {
            Assert.NotEqual(Guid.Empty, codec.Clsid);
            Assert.NotEqual(Guid.Empty, codec.FormatID);
            Assert.False(string.IsNullOrWhiteSpace(codec.CodecName));
            Assert.False(string.IsNullOrWhiteSpace(codec.FormatDescription));
            Assert.False(string.IsNullOrWhiteSpace(codec.FilenameExtension));
            Assert.True(codec.Flags.HasFlag(ImageCodecFlags.Encoder));
            Assert.True(codec.Flags.HasFlag(ImageCodecFlags.Builtin));
            Assert.True(codec.Flags.HasFlag(ImageCodecFlags.SupportBitmap));
            Assert.Equal(1, codec.Version);
            Assert.NotNull(codec.SignaturePatterns);
            Assert.NotNull(codec.SignatureMasks);
            Assert.Equal(codec.SignaturePatterns.Length, codec.SignatureMasks.Length);
        }
    }

    [Fact]
    public void GetImageDecoders_ReturnsAllBuiltInCodecsWithDecoderFlags()
    {
        ImageCodecInfo[] decoders = ImageCodecInfo.GetImageDecoders();

        Assert.Equal(7, decoders.Length);
        foreach (ImageCodecInfo codec in decoders)
        {
            Assert.True(codec.Flags.HasFlag(ImageCodecFlags.Decoder));
            Assert.False(codec.Flags.HasFlag(ImageCodecFlags.Encoder));
            Assert.True(codec.Flags.HasFlag(ImageCodecFlags.Builtin));
        }
    }
}
