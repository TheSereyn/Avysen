using Microsoft.AspNetCore.Components;

namespace Avysen.UI.Components;

/// <summary>A control that holds one value. Inside a <see cref="Field"/>, it's joined to the field's label, hint and error.</summary>
public abstract class ControlBase<TValue> : ComponentBase
{
    /// <summary>The control's element, set when it renders.</summary>
    protected ElementReference Element { get; set; }

    [Parameter, EditorRequired]
    public TValue Value { get; set; } = default!;

    [Parameter]
    public EventCallback<TValue> ValueChanged { get; set; }

    [Parameter(CaptureUnmatchedValues = true)]
    public IReadOnlyDictionary<string, object>? Passed { get; set; }

    [CascadingParameter]
    private FieldContext? Field { get; set; }

    /// <summary>The attributes passed to the control, with those that join it to its field.</summary>
    protected IReadOnlyDictionary<string, object> AllAttributes
    {
        get
        {
            var all = new Dictionary<string, object> { ["autocomplete"] = "off" };
            if (Field is not null)
            {
                all["id"] = Field.ControlId;
                if (Field.Invalid)
                {
                    all["aria-invalid"] = "true";
                }
            }

            foreach (var (name, value) in Passed ?? new Dictionary<string, object>())
            {
                all[name] = value;
            }

            // A description of the control's own adds to the field's.
            if (Field?.DescribedBy is { } describedBy)
            {
                all["aria-describedby"] = all.GetValueOrDefault("aria-describedby") is string own ? $"{describedBy} {own}" : describedBy;
            }

            return all;
        }
    }

    public ValueTask FocusAsync() => Element.FocusAsync();

    protected Task SetAsync(TValue value) => ValueChanged.InvokeAsync(value);
}
