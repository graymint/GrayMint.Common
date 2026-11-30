namespace GrayMint.Common.Blazor.Components.ChoiceInputs;

internal sealed class NumberChoiceState<T> : ChoiceState<T>
{
    private readonly T _value;
    private readonly int? _number;

    public NumberChoice<T> Choice { get; }
    public int? Number { get; set; }

    public NumberChoiceState(NumberChoice<T> choice, T value)
    {
        Choice = choice;
        _value = value;
        _number = choice.ToNumber(value);
        Number = _number ?? choice.DefaultNumber;
    }

    public override string? Error => Number >= Choice.Min && Number <= Choice.Max ? null : Choice.Error;
    public override bool IsChanged => Number != _number;

    // a number left as it was keeps its value as it was, with what the box can't show, such as seconds
    public override T GetValue()
    {
        if (!IsChanged && _number != null)
            return _value;

        return Choice.ToValue(Number ?? throw new InvalidOperationException("The box has no number."));
    }
}
