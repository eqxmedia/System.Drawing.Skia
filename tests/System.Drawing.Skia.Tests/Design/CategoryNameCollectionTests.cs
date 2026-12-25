using System.Drawing.Design;
using Xunit;

namespace System.Drawing.Skia.Tests.Design;

public sealed class CategoryNameCollectionTests
{
    private const string AppearanceCategory = "Appearance";
    private const string BehaviorCategory = "Behavior";
    private const string LayoutCategory = "Layout";

    [Fact]
    public void Constructor_FromArray_CopiesElementsIndependently()
    {
        string[] source = [AppearanceCategory, BehaviorCategory, LayoutCategory];
        var collection = new CategoryNameCollection(source);

        source[0] = "Mutated";

        Assert.Equal(3, collection.Count);
        Assert.Equal(AppearanceCategory, collection[0]);
        Assert.Equal(BehaviorCategory, collection[1]);
        Assert.Equal(LayoutCategory, collection[2]);
    }

    [Fact]
    public void Constructor_FromEmptyArray_CreatesEmptyCollection()
    {
        var collection = new CategoryNameCollection([]);

        Assert.Empty(collection);
    }

    [Fact]
    public void Constructor_FromNullArray_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new CategoryNameCollection((string[])null!));
    }

    [Fact]
    public void Constructor_FromCollection_CopiesElements()
    {
        var original = new CategoryNameCollection([AppearanceCategory, LayoutCategory]);
        var copy = new CategoryNameCollection(original);

        Assert.Equal(2, copy.Count);
        Assert.Equal(AppearanceCategory, copy[0]);
        Assert.Equal(LayoutCategory, copy[1]);
    }

    [Fact]
    public void Constructor_FromNullCollection_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new CategoryNameCollection((CategoryNameCollection)null!));
    }

    [Fact]
    public void Indexer_OutOfRange_ThrowsArgumentOutOfRangeException()
    {
        var collection = new CategoryNameCollection([AppearanceCategory]);

        Assert.Throws<ArgumentOutOfRangeException>(() => collection[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => collection[1]);
    }

    [Fact]
    public void Contains_ReturnsExpectedResult()
    {
        var collection = new CategoryNameCollection([AppearanceCategory, BehaviorCategory]);

        Assert.True(collection.Contains(AppearanceCategory));
        Assert.True(collection.Contains(BehaviorCategory));
        Assert.False(collection.Contains(LayoutCategory));
        Assert.False(collection.Contains("appearance"));
    }

    [Fact]
    public void IndexOf_ReturnsFirstMatchingIndexOrMinusOne()
    {
        var collection = new CategoryNameCollection([AppearanceCategory, BehaviorCategory, AppearanceCategory]);

        Assert.Equal(0, collection.IndexOf(AppearanceCategory));
        Assert.Equal(1, collection.IndexOf(BehaviorCategory));
        Assert.Equal(-1, collection.IndexOf(LayoutCategory));
    }

    [Fact]
    public void CopyTo_CopiesElementsAtSpecifiedIndex()
    {
        var collection = new CategoryNameCollection([AppearanceCategory, LayoutCategory]);
        string[] target = ["Prefix", string.Empty, string.Empty, "Suffix"];

        collection.CopyTo(target, 1);

        Assert.Equal(["Prefix", AppearanceCategory, LayoutCategory, "Suffix"], target);
    }

    [Fact]
    public void CopyTo_InvalidOffsetOrInsufficientSpace_Throws()
    {
        var collection = new CategoryNameCollection([AppearanceCategory, BehaviorCategory]);
        string[] smallTarget = new string[1];

        Assert.Throws<ArgumentOutOfRangeException>(() => collection.CopyTo(new string[3], -1));
        Assert.Throws<ArgumentException>(() => collection.CopyTo(smallTarget, 0));
    }

    [Fact]
    public void Enumeration_YieldsElementsInOrder()
    {
        var collection = new CategoryNameCollection([AppearanceCategory, BehaviorCategory, LayoutCategory]);
        var items = new List<string>();

        foreach (object item in collection)
        {
            items.Add((string)item);
        }

        Assert.Equal([AppearanceCategory, BehaviorCategory, LayoutCategory], items);
    }
}
