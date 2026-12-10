namespace Avysen.UI.Pages;

/// <summary>Where saving a document has got to, for the page to show.</summary>
public enum DocumentSaveStatus
{
    /// <summary>Everything in the editor is saved.</summary>
    Saved,

    /// <summary>There are changes the editor will save once typing stops.</summary>
    Unsaved,

    Saving,

    /// <summary>The last save didn't happen; the page says why.</summary>
    NotSaved,
}

/// <summary>What a page's save of a document came to.</summary>
public enum DocumentSaveResult
{
    Saved,

    /// <summary>Not saved this time; the editor tries again after the next change, on blur or when asked.</summary>
    Failed,

    /// <summary>Not saved, and the editor stops saving until its content is replaced, such as after a conflict.</summary>
    Stopped,
}
