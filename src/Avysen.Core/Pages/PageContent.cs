using Avysen.Core.Records;

namespace Avysen.Core.Pages;

/// <summary>
/// A page's content: one document in the editor's JSON form. It shares its ID with its page, and has
/// a revision of its own, so renaming a page never conflicts with typing in it.
/// </summary>
public sealed class PageContent : Record
{
    /// <summary>The version of <see cref="DocumentSchema"/> the document was written in.</summary>
    public int SchemaVersion { get; set; }

    public required string Json { get; set; }
}
