using Avysen.Core.Pages;

namespace Avysen.UI.Pages;

/// <summary>A page to move, and the page to move it into, or null for the top level.</summary>
public sealed record PageMove(LibraryPage Page, Guid? ParentId);
