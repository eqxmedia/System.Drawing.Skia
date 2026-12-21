using System.Collections;

namespace System.Drawing.Design;

/// <summary>
/// Represents a collection of category name strings.
/// </summary>
public sealed class CategoryNameCollection : ReadOnlyCollectionBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CategoryNameCollection"/> class using the specified collection.
    /// </summary>
    public CategoryNameCollection(CategoryNameCollection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        InnerList.AddRange(value);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="CategoryNameCollection"/> class using the specified array of names.
    /// </summary>
    public CategoryNameCollection(string[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        InnerList.AddRange(value);
    }

    /// <summary>
    /// Gets the category name stored at the specified index.
    /// </summary>
    public string this[int index] => (string)InnerList[index]!;

    /// <summary>
    /// Indicates whether the specified category is contained in the collection.
    /// </summary>
    public bool Contains(string value) => InnerList.Contains(value);

    /// <summary>
    /// Copies the collection elements to the specified array at the specified index.
    /// </summary>
    public void CopyTo(string[] array, int index) => InnerList.CopyTo(array, index);

    /// <summary>
    /// Gets the index of the specified value.
    /// </summary>
    public int IndexOf(string value) => InnerList.IndexOf(value);
}
