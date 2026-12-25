using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Drawing.Imaging;
using System.Globalization;
using System.Reflection;

namespace System.Drawing;

/// <summary>
/// Converts <see cref="ImageFormat"/> objects from one data type to another.
/// </summary>
public class ImageFormatConverter : TypeConverter
{
    private static readonly (string Name, ImageFormat Format)[] s_knownFormats =
    [
        ("Bmp", ImageFormat.Bmp),
        ("Emf", ImageFormat.Emf),
        ("Exif", ImageFormat.Exif),
        ("Gif", ImageFormat.Gif),
        ("Heif", ImageFormat.Heif),
        ("Icon", ImageFormat.Icon),
        ("Jpeg", ImageFormat.Jpeg),
        ("MemoryBmp", ImageFormat.MemoryBmp),
        ("Png", ImageFormat.Png),
        ("Tiff", ImageFormat.Tiff),
        ("Webp", ImageFormat.Webp),
        ("Wmf", ImageFormat.Wmf),
    ];

    private StandardValuesCollection? _values;

    public ImageFormatConverter()
    {
    }

    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(InstanceDescriptor) || base.CanConvertTo(context, destinationType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string str)
        {
            string trimmed = str.Trim();
            foreach ((string? name, ImageFormat? format) in s_knownFormats)
            {
                if (string.Equals(name, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return format;
                }
            }

            if (Guid.TryParse(trimmed, out Guid guid))
            {
                return new ImageFormat(guid);
            }
        }

        return base.ConvertFrom(context, culture, value);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        ArgumentNullException.ThrowIfNull(destinationType);
        if (value is ImageFormat format)
        {
            if (destinationType == typeof(string))
            {
                return FindKnownFormatName(format) ?? format.Guid.ToString();
            }

            if (destinationType == typeof(InstanceDescriptor) && CreateInstanceDescriptor(format) is { } descriptor)
            {
                return descriptor;
            }
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    private static string? FindKnownFormatName(ImageFormat format)
    {
        foreach ((string name, ImageFormat known) in s_knownFormats)
        {
            if (known.Equals(format))
            {
                return name;
            }
        }

        return null;
    }

    private static InstanceDescriptor? CreateInstanceDescriptor(ImageFormat format)
    {
        string? name = FindKnownFormatName(format);
        if (name is not null)
        {
            PropertyInfo? prop = typeof(ImageFormat).GetProperty(name);
            if (prop is not null)
            {
                return new InstanceDescriptor(prop, null);
            }
        }

        ConstructorInfo? ctor = typeof(ImageFormat).GetConstructor([typeof(Guid)]);
        return ctor is not null ? new InstanceDescriptor(ctor, new object[] { format.Guid }) : null;
    }

    public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        => _values ??= new StandardValuesCollection(s_knownFormats.Select(k => k.Format).ToArray());

    public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;
}
