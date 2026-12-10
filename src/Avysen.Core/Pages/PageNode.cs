namespace Avysen.Core.Pages;

/// <summary>A page and the pages under it, sorted by title.</summary>
public sealed record PageNode(LibraryPage Page, IReadOnlyList<PageNode> Children, int Depth);
