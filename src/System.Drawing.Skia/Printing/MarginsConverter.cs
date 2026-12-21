using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Globalization;
using System.Reflection;

namespace System.Drawing.Printing;

/// <summary>
/// Provides a <see cref="MarginsConverter"/> for <see cref="Margins"/>.
/// </summary>
public class MarginsConverter : ExpandableObjectConverter
{
    public MarginsConverter()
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
            if (trimmed.Length == 0)
            {
                return null;
            }

            culture ??= CultureInfo.CurrentCulture;
            char sep = culture.TextInfo.ListSeparator[0];
            string[] tokens = trimmed.Split(sep);
            if (tokens.Length == 4)
            {
                TypeConverter intConverter = TypeDescriptor.GetConverter(typeof(int));
                int left = (int)intConverter.ConvertFromString(context, culture, tokens[0])!;
                int right = (int)intConverter.ConvertFromString(context, culture, tokens[1])!;
                int top = (int)intConverter.ConvertFromString(context, culture, tokens[2])!;
                int bottom = (int)intConverter.ConvertFromString(context, culture, tokens[3])!;
                return new Margins(left, right, top, bottom);
            }

            throw new ArgumentException($"Text '{trimmed}' cannot be parsed as Margins.");
        }

        return base.ConvertFrom(context, culture, value);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        ArgumentNullException.ThrowIfNull(destinationType);
        if (value is Margins margins)
        {
            if (destinationType == typeof(string))
            {
                culture ??= CultureInfo.CurrentCulture;
                string sep = culture.TextInfo.ListSeparator + " ";
                TypeConverter intConverter = TypeDescriptor.GetConverter(typeof(int));
                return string.Join(
                    sep,
                    intConverter.ConvertToString(context, culture, margins.Left),
                    intConverter.ConvertToString(context, culture, margins.Right),
                    intConverter.ConvertToString(context, culture, margins.Top),
                    intConverter.ConvertToString(context, culture, margins.Bottom));
            }

            if (destinationType == typeof(InstanceDescriptor))
            {
                ConstructorInfo? ctor = typeof(Margins).GetConstructor([typeof(int), typeof(int), typeof(int), typeof(int)]);
                if (ctor is not null)
                {
                    return new InstanceDescriptor(ctor, new object[] { margins.Left, margins.Right, margins.Top, margins.Bottom });
                }
            }
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;

    public override object CreateInstance(ITypeDescriptorContext? context, IDictionary propertyValues)
    {
        ArgumentNullException.ThrowIfNull(propertyValues);
        object? left = propertyValues["Left"];
        object? right = propertyValues["Right"];
        object? top = propertyValues["Top"];
        object? bottom = propertyValues["Bottom"];
        if (left is int l && right is int r && top is int t && bottom is int b)
        {
            return new Margins(l, r, t, b);
        }

        throw new ArgumentException("Invalid property values for Margins.");
    }
}
