using System.ComponentModel;
using System.Globalization;

namespace System.Drawing;

/// <summary>
/// Converts an <see cref="Icon"/> object from one data type to another.
/// </summary>
public class IconConverter : ExpandableObjectConverter
{
    public IconConverter()
    {
    }

    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(byte[]) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(Image) ||
           destinationType == typeof(Bitmap) ||
           destinationType == typeof(byte[]) ||
           destinationType == typeof(string) ||
           base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is byte[] bytes)
        {
            using var ms = new MemoryStream(bytes);
            return new Icon(ms);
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

        if (value is Icon icon)
        {
            if (destinationType == typeof(Image) || destinationType == typeof(Bitmap))
            {
                return icon.ToBitmap();
            }

            if (destinationType == typeof(byte[]))
            {
                using var ms = new MemoryStream();
                icon.Save(ms);
                return ms.ToArray();
            }
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }
}
