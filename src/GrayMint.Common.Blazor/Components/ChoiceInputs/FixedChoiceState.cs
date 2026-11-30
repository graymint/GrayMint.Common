namespace GrayMint.Common.Blazor.Components.ChoiceInputs;

internal sealed class FixedChoiceState<T>(T value) : ChoiceState<T>
{
    public override T GetValue()
    {
        return value;
    }
}
