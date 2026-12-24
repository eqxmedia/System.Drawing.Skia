using System.Collections;
using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;

namespace System.Drawing;

/// <summary>
/// Converts <see cref="Font"/> objects from one data type to another.
/// </summary>
public class FontConverter : TypeConverter
{
    public FontConverter()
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
            string text = str.Trim();
            if (text.Length == 0)
            {
                return null;
            }

            culture ??= CultureInfo.CurrentCulture;
            char sep = culture.TextInfo.ListSeparator[0];
            string[] parts = text.Split(sep);
            string name = parts[0].Trim();
            float size = 8.25f;
            GraphicsUnit unit = GraphicsUnit.Point;
            FontStyle style = FontStyle.Regular;

            if (parts.Length >= 2)
            {
                ParseSizeAndUnit(parts[1].Trim(), culture, out size, out unit);
            }

            for (int i = 2; i < parts.Length; i++)
            {
                string token = parts[i].Trim();
                if (token.StartsWith("style=", StringComparison.OrdinalIgnoreCase))
                {
                    token = token["style=".Length..].Trim();
                }

                if (Enum.TryParse<FontStyle>(token, ignoreCase: true, out FontStyle parsed))
                {
                    style |= parsed;
                }
            }

            return new Font(name, size, style, unit);
        }

        return base.ConvertFrom(context, culture, value);
    }

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
    {
        ArgumentNullException.ThrowIfNull(destinationType);
        if (value is Font font)
        {
            if (destinationType == typeof(string))
            {
                culture ??= CultureInfo.CurrentCulture;
                string sep = culture.TextInfo.ListSeparator + " ";
                string unitStr = UnitToString(font.Unit);
                string result = $"{font.Name}{sep}{font.Size.ToString(culture)}{unitStr}";
                if (font.Style != FontStyle.Regular)
                {
                    result += $"{sep}style={font.Style}";
                }

                return result;
            }

            if (destinationType == typeof(InstanceDescriptor))
            {
                ConstructorInfo? ctor = typeof(Font).GetConstructor([typeof(string), typeof(float), typeof(FontStyle), typeof(GraphicsUnit)]);
                if (ctor is not null)
                {
                    return new InstanceDescriptor(ctor, new object[] { font.Name, font.Size, font.Style, font.Unit });
                }
            }
        }

        return base.ConvertTo(context, culture, value, destinationType);
    }

    public override object CreateInstance(ITypeDescriptorContext? context, IDictionary propertyValues)
    {
        ArgumentNullException.ThrowIfNull(propertyValues);
        string name = propertyValues["Name"] as string ?? "Microsoft Sans Serif";
        float size = propertyValues["Size"] is float f ? f : 8.25f;
        GraphicsUnit unit = propertyValues["Unit"] is GraphicsUnit u ? u : GraphicsUnit.Point;
        FontStyle style = FontStyle.Regular;
        if (propertyValues["Bold"] is true)
        {
            style |= FontStyle.Bold;
        }

        if (propertyValues["Italic"] is true)
        {
            style |= FontStyle.Italic;
        }

        if (propertyValues["Underline"] is true)
        {
            style |= FontStyle.Underline;
        }

        if (propertyValues["Strikeout"] is true)
        {
            style |= FontStyle.Strikeout;
        }

        return new Font(name, size, style, unit);
    }

    public override bool GetCreateInstanceSupported(ITypeDescriptorContext? context) => true;

    [RequiresUnreferencedCode("The Type of value cannot be statically discovered. The public parameterless constructor or the 'Default' static field may be trimmed from the Attribute's Type.")]
    public override PropertyDescriptorCollection GetProperties(ITypeDescriptorContext? context, object value, Attribute[]? attributes)
    {
        PropertyDescriptorCollection props = TypeDescriptor.GetProperties(typeof(Font), attributes);
        return props.Sort(["Name", "Size", "Unit"]);
    }

    public override bool GetPropertiesSupported(ITypeDescriptorContext? context) => true;

    private static void ParseSizeAndUnit(string token, CultureInfo culture, out float size, out GraphicsUnit unit)
    {
        unit = GraphicsUnit.Point;
        int numEnd = 0;
        while (numEnd < token.Length && (char.IsDigit(token[numEnd]) || token[numEnd] is '.' or ',' or '-' or '+'))
        {
            numEnd++;
        }

        string numPart = token[..numEnd];
        string unitPart = token[numEnd..].Trim().ToLowerInvariant();
        if (!float.TryParse(numPart, NumberStyles.Float, culture, out size))
        {
            size = 8.25f;
        }

        unit = unitPart switch
        {
            "px" => GraphicsUnit.Pixel,
            "pt" or "" => GraphicsUnit.Point,
            "in" => GraphicsUnit.Inch,
            "mm" => GraphicsUnit.Millimeter,
            "doc" => GraphicsUnit.Document,
            "world" => GraphicsUnit.World,
            "display" => GraphicsUnit.Display,
            _ => GraphicsUnit.Point,
        };
    }

    private static string UnitToString(GraphicsUnit unit) => unit switch
    {
        GraphicsUnit.Pixel => "px",
        GraphicsUnit.Point => "pt",
        GraphicsUnit.Inch => "in",
        GraphicsUnit.Millimeter => "mm",
        GraphicsUnit.Document => "doc",
        GraphicsUnit.Display => "display",
        GraphicsUnit.World => "world",
        _ => "pt",
    };

    /// <summary>Converts a font name from one data type to another.</summary>
    public sealed class FontNameConverter : TypeConverter, IDisposable
    {
        private StandardValuesCollection? _values;

        public FontNameConverter()
        {
        }

        public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
            => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

        public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
            => value is string s ? s : base.ConvertFrom(context, culture, value);

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            if (_values is null)
            {
                string[] names = FontFamily.Families.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).ToArray();
                _values = new StandardValuesCollection(names);
            }

            return _values;
        }

        public override bool GetStandardValuesExclusive(ITypeDescriptorContext? context) => false;
        public override bool GetStandardValuesSupported(ITypeDescriptorContext? context) => true;

        void IDisposable.Dispose()
        {
            _values = null;
        }
    }

    /// <summary>Converts font units to and from other unit types.</summary>
    public class FontUnitConverter : EnumConverter
    {
        public FontUnitConverter()
            : base(typeof(GraphicsUnit))
        {
        }

        public override StandardValuesCollection GetStandardValues(ITypeDescriptorContext? context)
        {
            StandardValuesCollection? baseValues = base.GetStandardValues(context);
            if (baseValues is null)
            {
                return new StandardValuesCollection(Array.Empty<GraphicsUnit>());
            }

            var filtered = new List<object>();
            foreach (var v in baseValues)
            {
                if (v is GraphicsUnit unit && unit != GraphicsUnit.Display)
                {
                    filtered.Add(unit);
                }
            }

            return new StandardValuesCollection(filtered);
        }
    }
}
