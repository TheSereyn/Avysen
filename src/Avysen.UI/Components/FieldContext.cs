namespace Avysen.UI.Components;

/// <summary>What a Field tells the control inside it, to join the two for assistive technology.</summary>
public sealed record FieldContext(string ControlId, string? DescribedBy, bool Invalid);
