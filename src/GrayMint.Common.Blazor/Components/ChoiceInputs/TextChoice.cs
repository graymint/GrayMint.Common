namespace GrayMint.Common.Blazor.Components.ChoiceInputs;

/// <summary>A choice whose value comes from text typed in a box under it, such as a web address.</summary>
public class TextChoice<T> : InputChoice<T>
{
    // the box's label
    public required string Label { get; init; }
    public string? Placeholder { get; init; }

    // shown under the box while its text gives no value
    public required string Error { get; init; }

    // the value's text, or null where the value is not this choice's
    public required Func<T, string?> ToText { get; init; }

    // whether a text, trimmed, gives a value, and the value it gives
    public required Func<string, bool> IsValid { get; init; }
    public required Func<string, T> ToValue { get; init; }

    public override bool Matches(T value)
    {
        return ToText(value) != null;
    }

    internal override ChoiceState<T> CreateState(T value)
    {
        return new TextChoiceState<T>(this, value);
    }
}
