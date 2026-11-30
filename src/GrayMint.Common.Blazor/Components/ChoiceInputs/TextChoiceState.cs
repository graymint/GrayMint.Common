namespace GrayMint.Common.Blazor.Components.ChoiceInputs;

internal sealed class TextChoiceState<T> : ChoiceState<T>
{
    private readonly T _value;
    private readonly string? _text;

    public TextChoice<T> Choice { get; }
    public string? Text { get; set; }

    public TextChoiceState(TextChoice<T> choice, T value)
    {
        Choice = choice;
        _value = value;
        _text = choice.ToText(value);
        Text = _text;
    }

    public override string? Error => Text != null && Choice.IsValid(Text.Trim()) ? null : Choice.Error;
    public override bool IsChanged => Text != _text;

    // a text left as it was keeps its value as it was, as a value's text may not give it back the same
    public override T GetValue()
    {
        if (!IsChanged && _text != null)
            return _value;

        return Choice.ToValue((Text ?? throw new InvalidOperationException("The box has no text.")).Trim());
    }
}
