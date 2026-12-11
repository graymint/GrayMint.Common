namespace GrayMint.Common.Blazor.Components.JsonViews;

// A text as JsonFormatter shows it
public class JsonFormat
{
    // as it is shown, which the copy button copies
    public required string Text { get; init; }

    // the same in HTML, each JSON token in a span of its kind
    public required string Html { get; init; }
}
