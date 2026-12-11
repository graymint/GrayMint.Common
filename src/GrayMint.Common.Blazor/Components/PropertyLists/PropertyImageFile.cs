namespace GrayMint.Common.Blazor.Components.PropertyLists;

/// <summary>An image picked in a <see cref="PropertyImageItem"/>, as the browser made it: smaller, in the item's format.</summary>
public sealed class PropertyImageFile
{
    public required byte[] Content { get; init; }
    public required string ContentType { get; init; }

    /// <summary>The picked file's own name, as the device had it.</summary>
    public required string Name { get; init; }
}
