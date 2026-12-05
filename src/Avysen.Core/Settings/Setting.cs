using Avysen.Core.Records;

namespace Avysen.Core.Settings;

/// <summary>One application setting, stored by key. The value is JSON.</summary>
public sealed class Setting : Record
{
    public required string Key { get; set; }

    public required string Value { get; set; }
}
