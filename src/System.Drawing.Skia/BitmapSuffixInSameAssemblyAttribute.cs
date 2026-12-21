namespace System.Drawing;

/// <summary>
/// Opts into interpreting the bitmap suffix configuration value for resources in the same assembly.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public class BitmapSuffixInSameAssemblyAttribute : Attribute
{
    /// <summary>Initializes a new instance of the <see cref="BitmapSuffixInSameAssemblyAttribute"/> class.</summary>
    public BitmapSuffixInSameAssemblyAttribute()
    {
    }
}
