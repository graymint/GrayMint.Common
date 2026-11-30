namespace GrayMint.Common.Blazor.Components.ChoiceInputs;

/// <summary>A choice whose value is a whole number typed in a box under it, such as a number of minutes.</summary>
public class NumberChoice<T> : InputChoice<T>
{
    // the box's label
    public required string Label { get; init; }
    public int Min { get; init; } = int.MinValue;
    public int Max { get; init; } = int.MaxValue;

    // shown under the box while it holds no number from Min to Max
    public required string Error { get; init; }

    // in the box when the dialog opens on another choice
    public int? DefaultNumber { get; init; }

    // the value's number, or null where the value is not this choice's
    public required Func<T, int?> ToNumber { get; init; }
    public required Func<int, T> ToValue { get; init; }

    public override bool Matches(T value)
    {
        return ToNumber(value) != null;
    }

    internal override ChoiceState<T> CreateState(T value)
    {
        return new NumberChoiceState<T>(this, value);
    }
}
