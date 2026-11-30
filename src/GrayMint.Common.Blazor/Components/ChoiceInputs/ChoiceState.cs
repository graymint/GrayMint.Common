namespace GrayMint.Common.Blazor.Components.ChoiceInputs;

// a choice as one dialog holds it: the value it gives, and why it can't give one yet
internal abstract class ChoiceState<T>
{
    // why the choice can't give a value yet, shown under its box
    public virtual string? Error => null;

    // whether its box holds something else than when the dialog opened
    public virtual bool IsChanged => false;

    public abstract T GetValue();
}
