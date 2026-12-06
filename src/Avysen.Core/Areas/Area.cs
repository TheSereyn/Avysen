using Avysen.Core.Records;

namespace Avysen.Core.Areas;

/// <summary>An ongoing area of responsibility, such as Home or Health. Areas nest to any depth.</summary>
public sealed class Area : Record
{
    public const int NameMaxLength = 200;

    public required string Name { get; set; }

    /// <summary>The area this one sits under, or null for a top-level area.</summary>
    public Guid? ParentId { get; set; }

    public AreaColour Colour { get; set; }
}
