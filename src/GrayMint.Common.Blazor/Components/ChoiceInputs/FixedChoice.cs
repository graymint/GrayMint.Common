namespace GrayMint.Common.Blazor.Components.ChoiceInputs;

/// <summary>A choice that is one value, such as Off.</summary>
public class FixedChoice<T> : InputChoice<T>
{
    public required T Value { get; init; }

    // the values that are this choice's; the value itself when not set
    public Func<T, bool>? IsMatch { get; init; }

    public override bool Matches(T value)
    {
        return IsMatch?.Invoke(value) ?? EqualityComparer<T>.Default.Equals(value, Value);
    }

    internal override ChoiceState<T> CreateState(T value)
    {
        return new FixedChoiceState<T>(Value);
    }
}
