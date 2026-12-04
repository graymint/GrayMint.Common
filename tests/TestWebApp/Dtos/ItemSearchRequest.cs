namespace TestWebApp.Dtos;

/// <summary>
/// A search of the items, taken from the query.
/// </summary>
public class ItemSearchRequest
{
    /// <summary>Items whose name starts with this.</summary>
    public string? Name { get; init; }

    /// <summary>Items of this size alone.</summary>
    public ItemSize? Size { get; init; }
}
