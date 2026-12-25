using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using SkiaSharp;

namespace System.Drawing;

/// <summary>
/// Converts <see cref="Image"/> objects from one data type to another.
/// </summary>
public class ImageConverter : TypeConverter
{
    public ImageConverter()
    {
    }

    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(byte[]) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(byte[]) || destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is byte[] bytes)
        {
            using var ms = new MemoryStream(bytes);
            return Image.FromStream(ms);
        }

        return base.ConvertFrom(context, culture, value);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        ArgumentNullException.ThrowIfNull(destinationType);
        if (destinationType == typeof(string))
        {
            return value is null ? "(none)" : value.ToString();
        }

        if (destinationType == typeof(byte[]))
        {
            if (value is null)
            {
                return Array.Empty<byte>();
            }

            if (value is Image image)
            {
                using var ms = new MemoryStream();
                if (image.NativeBitmap is { } bmp)
                {
                    using SKData data = Image.EncodeFastPng(bmp);
                    data.SaveTo(ms);
                }

                return ms.ToArray();
            }
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    [RequiresUnreferencedCode("The Type of value cannot be statically discovered. The public parameterless constructor or the 'Default' static field may be trimmed from the Attribute's Type.")]
    public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object value, Attribute[]? attributes)
        => TypeDescriptor.GetProperties(typeof(Image), attributes);

    public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;
}
