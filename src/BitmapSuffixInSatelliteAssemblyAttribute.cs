namespace System.Drawing;

/// <summary>
/// Opts into interpreting the bitmap suffix configuration value for resources in a satellite assembly.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public class BitmapSuffixInSatelliteAssemblyAttribute : Attribute
{
    /// <summary>Initializes a new instance of the <see cref="BitmapSuffixInSatelliteAssemblyAttribute"/> class.</summary>
    public BitmapSuffixInSatelliteAssemblyAttribute()
    {
    }
}
