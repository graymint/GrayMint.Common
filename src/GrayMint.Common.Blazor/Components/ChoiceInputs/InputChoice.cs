namespace GrayMint.Common.Blazor.Components.ChoiceInputs;

/// <summary>
/// One of a setting's choices in a <see cref="ChoiceInputBox{T}"/>: a fixed value, or a value typed in a box under it.
/// </summary>
public abstract class InputChoice<T>
{
    public required string Title { get; init; }

    // what the choice means, under its title
    public string? Description { get; init; }

    // the row's text for a value of this choice; the choice's title when not set
    public Func<T, string>? Text { get; init; }

    public abstract bool Matches(T value);

    public string GetText(T value)
    {
        return Text?.Invoke(value) ?? Title;
    }

    // what one dialog holds of this choice, from the value the dialog opened with
    internal abstract ChoiceState<T> CreateState(T value);
}
