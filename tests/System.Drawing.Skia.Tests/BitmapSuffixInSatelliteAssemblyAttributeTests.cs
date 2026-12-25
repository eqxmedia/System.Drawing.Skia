using Xunit;

namespace System.Drawing.Skia.Tests;

public sealed class BitmapSuffixInSatelliteAssemblyAttributeTests
{
    [Fact]
    public void Constructor_CreatesAttributeInstance()
    {
        var attribute = new BitmapSuffixInSatelliteAssemblyAttribute();

        Assert.NotNull(attribute);
        Assert.IsAssignableFrom<Attribute>(attribute);
    }

    [Fact]
    public void AttributeUsage_TargetsAssemblyOnly()
    {
        object[] attributes = typeof(BitmapSuffixInSatelliteAssemblyAttribute)
            .GetCustomAttributes(typeof(AttributeUsageAttribute), inherit: false);

        AttributeUsageAttribute usage = Assert.Single(attributes.Cast<AttributeUsageAttribute>());
        Assert.Equal(AttributeTargets.Assembly, usage.ValidOn);
        Assert.False(usage.AllowMultiple);
        Assert.True(usage.Inherited);
    }

    [Fact]
    public void Type_IsPublicNonSealedClassInheritingAttribute()
    {
        Type type = typeof(BitmapSuffixInSatelliteAssemblyAttribute);

        Assert.True(type.IsPublic);
        Assert.False(type.IsSealed);
        Assert.Equal(typeof(Attribute), type.BaseType);
    }
}
