using System.Reflection;

namespace System.Drawing;

/// <summary>
/// Allows you to specify an icon to represent a control in a container, such as the Microsoft Visual Studio Form Designer.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public class ToolboxBitmapAttribute : Attribute
{
    private const int SmallIconSize = 16;
    private const int LargeIconSize = 32;

    /// <summary>A <see cref="ToolboxBitmapAttribute"/> object that has its small image and its large image set to null.</summary>
    public static readonly ToolboxBitmapAttribute Default = new((Image?)null, null);

    private Image? _smallImage;
    private Image? _largeImage;
    private readonly string? _imageFile;
    private readonly Type? _imageType;
    private readonly string? _imageName;

    public ToolboxBitmapAttribute(string imageFile)
        : this((Image?)null, null)
    {
        _imageFile = imageFile;
    }

    public ToolboxBitmapAttribute(Type t)
        : this(t, null!)
    {
    }

    public ToolboxBitmapAttribute(Type t, string name)
    {
        _imageType = t;
        _imageName = name;
    }

    private ToolboxBitmapAttribute(Image? smallImage, Image? largeImage)
    {
        _smallImage = smallImage;
        _largeImage = largeImage;
    }

    /// <inheritdoc/>
    public override bool Equals(object? value)
    {
        if (ReferenceEquals(this, value))
        {
            return true;
        }

        return value is ToolboxBitmapAttribute other &&
               other._imageType == _imageType &&
               string.Equals(other._imageName, _imageName, StringComparison.Ordinal) &&
               string.Equals(other._imageFile, _imageFile, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_imageType, _imageName, _imageFile);

    public Image? GetImage(object? component) => GetImage(component, large: false);

    public Image? GetImage(object? component, bool large)
        => component is null ? null : GetImage(component.GetType(), large);

    public Image? GetImage(Type type) => GetImage(type, large: false);

    public Image? GetImage(Type type, bool large) => GetImage(type, null, large);

    public Image? GetImage(Type type, string? imgName, bool large)
    {
        if (_smallImage is null)
        {
            if (!string.IsNullOrEmpty(_imageFile) && File.Exists(_imageFile))
            {
                _smallImage = Image.FromFile(_imageFile);
            }
            else if (_imageType is not null || type is not null)
            {
                _smallImage = GetImageFromResource(_imageType ?? type, imgName ?? _imageName, large: false);
            }
        }

        if (large)
        {
            if (_largeImage is null && _smallImage is not null)
            {
                _largeImage = new Bitmap(_smallImage, LargeIconSize, LargeIconSize);
            }

            return _largeImage;
        }

        return _smallImage;
    }

    public static Image? GetImageFromResource(Type t, string? imageName, bool large)
    {
        ArgumentNullException.ThrowIfNull(t);
        string resourceBase = imageName ?? t.Name;
        Assembly assembly = t.Assembly;
        string? ns = t.Namespace;

        string[] candidates =
        [
            string.IsNullOrEmpty(ns) ? resourceBase : $"{ns}.{resourceBase}",
            string.IsNullOrEmpty(ns) ? $"{resourceBase}.bmp" : $"{ns}.{resourceBase}.bmp",
            string.IsNullOrEmpty(ns) ? $"{resourceBase}.ico" : $"{ns}.{resourceBase}.ico",
            string.IsNullOrEmpty(ns) ? $"{resourceBase}.png" : $"{ns}.{resourceBase}.png",
            resourceBase,
        ];

        foreach (string candidate in candidates)
        {
            using Stream? stream = assembly.GetManifestResourceStream(candidate);
            if (stream is null)
            {
                continue;
            }

            if (candidate.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            {
                using var icon = new Icon(stream);
                var bmp = icon.ToBitmap();
                return large ? new Bitmap(bmp, LargeIconSize, LargeIconSize) : new Bitmap(bmp, SmallIconSize, SmallIconSize);
            }

            var img = Image.FromStream(stream);
            return large ? new Bitmap(img, LargeIconSize, LargeIconSize) : img;
        }

        return null;
    }
}
