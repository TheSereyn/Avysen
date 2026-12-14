using Avysen.Core.Areas;
using Avysen.Core.Records;

namespace Avysen.Core.Pages;

/// <summary>
/// Creates, renames, nests, moves, archives and deletes pages, and puts them in Areas (in PageService.Areas.cs).
/// </summary>
public sealed partial class PageService(IPageStore store, IAreaStore areas, TimeProvider timeProvider)
{
    /// <summary>Every live page as one tree, each level sorted by title.</summary>
    public async Task<IReadOnlyList<PageNode>> GetTreeAsync(CancellationToken cancellationToken = default) =>
        BuildTree(await store.ListAsync(cancellationToken));

    /// <summary>
    /// The live pages most recently edited, newest first: a page is edited when it is made, renamed or moved, and when
    /// its content is saved. Pages edited at the same moment are in title order, then in the order they were created.
    /// </summary>
    public async Task<IReadOnlyList<LibraryPage>> GetRecentAsync(int count, CancellationToken cancellationToken = default)
    {
        var pages = await store.ListAsync(cancellationToken);
        var contentEdited = await store.ListContentEditedAsync(cancellationToken);
        return pages
            .Select(page => (Page: page, Edited: contentEdited.TryGetValue(page.Id, out var edited) && edited > page.UpdatedAt ? edited : page.UpdatedAt))
            .OrderByDescending(entry => entry.Edited)
            .ThenBy(entry => entry.Page.DisplayTitle, AreaService.NameOrder)
            .ThenBy(entry => entry.Page.CreatedAt).ThenBy(entry => entry.Page.Id)
            .Take(count)
            .Select(entry => entry.Page)
            .ToList();
    }

    /// <summary>The page with this ID, even if it is archived or deleted.</summary>
    public Task<LibraryPage?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        store.FindAsync(id, cancellationToken);

    /// <summary>
    /// Creates a page, at the top level or under another page, with the template it starts from as its content.
    /// A page made under another is in the Areas that page is in, as any page inside it is. A page can start with
    /// no title, which is shown as Untitled until it is named.
    /// </summary>
    public async Task<LibraryPage> CreateAsync(string title, Guid? parentId = null, DocumentType type = DocumentType.Note, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(type))
        {
            throw new RuleException("That isn't a template.");
        }

        if (parentId is { } id && (await store.ListAsync(cancellationToken)).All(page => page.Id != id))
        {
            throw new RuleException("The page to put it in no longer exists.");
        }

        var created = new LibraryPage { Title = CheckedTitle(title), ParentId = parentId, DocumentType = type };
        var content = DocumentTemplates.For(type) is { } template
            ? new PageContent { SchemaVersion = DocumentSchema.Version, Json = DocumentSchema.Write(template) }
            : null;
        await store.AddAsync(created, content, cancellationToken);
        return created;
    }

    /// <summary>
    /// A new top-level Note, its content and the entry adding it to an Area if one is given, checked but not saved,
    /// for a command that saves them with other records in one transaction, such as processing a capture.
    /// </summary>
    /// <exception cref="RuleException">The title is empty or too long, or the Area no longer exists.</exception>
    /// <exception cref="InvalidDocumentException">The document isn't one the schema allows.</exception>
    public async Task<(LibraryPage Page, PageContent Content, IReadOnlyList<AreaPageEntry> Areas)> PrepareAsync(
        string title, Guid? areaId, DocumentNode document, CancellationToken cancellationToken = default)
    {
        var page = new LibraryPage { Title = CheckedTitle(title, required: true), DocumentType = DocumentType.Note };
        if (areaId is { } id && (await areas.ListAsync(cancellationToken)).All(area => area.Id != id))
        {
            throw new RuleException("That area no longer exists.");
        }

        // Read back as the editor's would be, so it is held to the same rules.
        var json = DocumentSchema.Write(document);
        DocumentSchema.Read(json);
        IReadOnlyList<AreaPageEntry> entries = areaId is { } added ? [new AreaPageEntry { AreaId = added, Kind = AreaPageKind.Added }] : [];
        return (page, new PageContent { SchemaVersion = DocumentSchema.Version, Json = json }, entries);
    }

    /// <summary>Renames a page. An empty title makes it untitled again.</summary>
    public async Task RenameAsync(LibraryPage page, string title, CancellationToken cancellationToken = default)
    {
        var validTitle = CheckedTitle(title);
        var previous = page.Title;
        page.Title = validTitle;
        await SaveOrRevertAsync([page], () => page.Title = previous, cancellationToken);
    }

    /// <summary>
    /// Fills a page that has no content with a template's, and records the template the page started from, in one
    /// transaction. A page can only start from a template while it is empty, so what is written is never replaced.
    /// </summary>
    /// <exception cref="RuleException">The page already has content, or there is no such template.</exception>
    /// <exception cref="RecordConflictException">The page or its content was changed since it was read; nothing was saved.</exception>
    public async Task StartFromTemplateAsync(LibraryPage page, DocumentType template, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(template))
        {
            throw new RuleException("That isn't a template.");
        }

        var content = await store.FindContentAsync(page.Id, cancellationToken);
        if (content is not null && !DocumentSchema.IsEmpty(ReadContent(content)))
        {
            throw new RuleException("This page already has content, so it can't start from a template.");
        }

        var starting = DocumentTemplates.For(template);
        content ??= new PageContent { Id = page.Id, Json = "" };
        var (previousJson, previousVersion, previousType) = (content.Json, content.SchemaVersion, page.DocumentType);
        content.Json = DocumentSchema.Write(starting ?? DocumentSchema.Empty());
        content.SchemaVersion = DocumentSchema.Version;
        page.DocumentType = template;
        try
        {
            await store.StartFromTemplateAsync(page, content, cancellationToken);
        }
        catch
        {
            (content.Json, content.SchemaVersion, page.DocumentType) = (previousJson, previousVersion, previousType);
            throw;
        }
    }

    /// <summary>Sets how wide the page's content is drawn.</summary>
    public async Task SetWidthAsync(LibraryPage page, PageWidth width, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(width))
        {
            throw new RuleException("That isn't a page width.");
        }

        if (width == page.Width)
        {
            return;
        }

        var previous = page.Width;
        page.Width = width;
        await SaveOrRevertAsync([page], () => page.Width = previous, cancellationToken);
    }

    /// <summary>Moves a page, with the pages under it, under another page or to the top level.</summary>
    /// <exception cref="RuleException">The new parent is the page itself or one beneath it.</exception>
    public async Task MoveAsync(LibraryPage page, Guid? newParentId, CancellationToken cancellationToken = default)
    {
        if (newParentId == page.ParentId)
        {
            return;
        }

        if (newParentId is { } parentId)
        {
            var pages = await store.ListAsync(cancellationToken);
            if (pages.All(candidate => candidate.Id != parentId))
            {
                throw new RuleException("The page to move it into no longer exists.");
            }

            if (parentId == page.Id || DescendantsOf(page.Id, pages).Any(descendant => descendant.Id == parentId))
            {
                throw new RuleException("A page can't be moved into itself or a page beneath it.");
            }
        }

        var previous = page.ParentId;
        page.ParentId = newParentId;
        await SaveOrRevertAsync([page], () => page.ParentId = previous, cancellationToken);
    }

    /// <summary>The pages <paramref name="page"/> could move into: every page except itself and those beneath it.</summary>
    public async Task<IReadOnlyList<PageNode>> GetMoveTargetsAsync(LibraryPage page, CancellationToken cancellationToken = default)
    {
        var pages = await store.ListAsync(cancellationToken);
        var excluded = DescendantsOf(page.Id, pages).Select(descendant => descendant.Id).Append(page.Id).ToHashSet();
        return Flatten(BuildTree(pages)).Where(node => !excluded.Contains(node.Page.Id)).ToList();
    }

    /// <summary>Archives a page and the pages beneath it, returning how to undo it.</summary>
    public async Task<PageUndo> ArchiveAsync(LibraryPage page, CancellationToken cancellationToken = default) =>
        PageUndo.Of(PageUndo.Action.Archive, await ChangeSubtreeAsync(page, subtreePage => subtreePage.IsArchived = true, cancellationToken));

    /// <summary>Moves a page and the pages beneath it to the trash in one transaction, returning how to undo it.</summary>
    public async Task<PageUndo> DeleteAsync(LibraryPage page, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        return PageUndo.Of(PageUndo.Action.Delete, await ChangeSubtreeAsync(page, subtreePage => subtreePage.DeletedAt = now, cancellationToken));
    }

    /// <summary>
    /// Unarchives or restores exactly the pages an archive or delete changed, in one transaction.
    /// Pages beneath that were archived or deleted before stay as they were.
    /// </summary>
    /// <exception cref="RecordConflictException">One of them was changed since; nothing was saved.</exception>
    public async Task UndoAsync(PageUndo undo, CancellationToken cancellationToken = default)
    {
        var pages = undo.Pages.Select(PageUndo.Copy).ToList();
        foreach (var page in pages)
        {
            if (undo.Kind == PageUndo.Action.Archive)
            {
                page.IsArchived = false;
            }
            else
            {
                page.DeletedAt = null;
            }
        }

        await store.UpdateAsync(pages, cancellationToken);
    }

    /// <summary>A page's content as stored, or an empty document if it has never been saved.</summary>
    public async Task<PageContent> GetContentAsync(LibraryPage page, CancellationToken cancellationToken = default) =>
        await store.FindContentAsync(page.Id, cancellationToken)
            ?? new PageContent { Id = page.Id, SchemaVersion = DocumentSchema.Version, Json = DocumentSchema.Write(DocumentSchema.Empty()) };

    /// <summary>Reads stored content strictly and checks it, as a document saved now would be.</summary>
    /// <exception cref="InvalidDocumentException">It was written by a newer version of Avysen, or isn't a document the schema allows.</exception>
    public static DocumentNode ReadContent(PageContent content) =>
        content.SchemaVersion > DocumentSchema.Version
            ? throw new InvalidDocumentException("The content was written by a newer version of Avysen.")
            : DocumentSchema.Read(content.Json);

    /// <summary>
    /// Checks a document from the editor and saves it as the page's content. The pages and Areas it links
    /// to and the tasks it embeds are recorded as links in the same transaction.
    /// </summary>
    /// <exception cref="InvalidDocumentException">The document breaks the schema; nothing was saved.</exception>
    /// <exception cref="RecordConflictException">The content was saved elsewhere since it was read; nothing was saved.</exception>
    public async Task SaveContentAsync(PageContent content, ReadOnlyMemory<byte> json, CancellationToken cancellationToken = default)
    {
        var document = DocumentSchema.Read(json.Span);
        var links = DocumentSchema.LinksOf(document)
            .Select(link => new RecordLink { SourceKind = RecordKind.Page, SourceId = content.Id, TargetKind = link.Kind, TargetId = link.Id, Kind = link.Link })
            .ToList();
        var (previousJson, previousVersion) = (content.Json, content.SchemaVersion);
        content.Json = DocumentSchema.Write(document);
        content.SchemaVersion = DocumentSchema.Version;
        try
        {
            await store.SaveContentAsync(content, links, cancellationToken);
        }
        catch
        {
            (content.Json, content.SchemaVersion) = (previousJson, previousVersion);
            throw;
        }
    }

    /// <summary>The most link targets <see cref="FindLinkTargetsAsync"/> returns.</summary>
    public const int LinkTargetLimit = 20;

    /// <summary>
    /// The live pages and Areas whose titles hold what was typed, ignoring case, for linking from a page: those whose
    /// titles start with it first, then the rest, each by title. A page isn't offered a link to itself.
    /// </summary>
    public async Task<IReadOnlyList<LinkTarget>> FindLinkTargetsAsync(string query, Guid? fromPageId = null, CancellationToken cancellationToken = default)
    {
        var typed = query.Trim();
        var pages = (await store.ListAsync(cancellationToken))
            .Where(page => page.Id != fromPageId)
            .Select(page => new LinkTarget(RecordKind.Page, page.Id, page.DisplayTitle, LinkTargetState.Live));
        var areaTargets = (await areas.ListAsync(cancellationToken))
            .Select(area => new LinkTarget(RecordKind.Area, area.Id, area.Name, LinkTargetState.Live));
        return pages.Concat(areaTargets)
            .Where(target => target.Title.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .OrderBy(target => target.Title.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(target => target.Title, AreaService.NameOrder)
            .ThenBy(target => target.Kind)
            .ThenBy(target => target.Id)
            .Take(LinkTargetLimit)
            .ToList();
    }

    /// <summary>The pages and Areas a page's links go to, as they are now, in the order asked for. Tasks are left out.</summary>
    public async Task<IReadOnlyList<LinkTarget>> DescribeLinkTargetsAsync(IEnumerable<(RecordKind Kind, Guid Id)> links, CancellationToken cancellationToken = default)
    {
        var wanted = links.Where(link => link.Kind is RecordKind.Page or RecordKind.Area).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var livePages = (await store.ListAsync(cancellationToken)).ToDictionary(page => page.Id);
        var liveAreas = (await areas.ListAsync(cancellationToken)).ToDictionary(area => area.Id);
        var described = new List<LinkTarget>(wanted.Count);
        foreach (var (kind, id) in wanted)
        {
            // Those that aren't live are rare, so each is looked up alone.
            Record? record = kind == RecordKind.Page
                ? livePages.GetValueOrDefault(id) ?? await store.FindAsync(id, cancellationToken)
                : liveAreas.GetValueOrDefault(id) ?? await areas.FindAsync(id, cancellationToken);
            var title = record switch
            {
                LibraryPage page => page.DisplayTitle,
                Area area => area.Name,
                _ => "",
            };
            var state = record switch
            {
                null => LinkTargetState.Missing,
                { IsDeleted: true } => LinkTargetState.Deleted,
                { IsArchived: true } => LinkTargetState.Archived,
                _ => LinkTargetState.Live,
            };
            described.Add(new LinkTarget(kind, id, title, state));
        }

        return described;
    }

    /// <summary>The live pages whose content links to this page, by title.</summary>
    public async Task<IReadOnlyList<LibraryPage>> GetBacklinksAsync(LibraryPage page, CancellationToken cancellationToken = default)
    {
        var sources = (await store.ListLinksToAsync(RecordKind.Page, page.Id, cancellationToken))
            .Where(link => link.SourceKind == RecordKind.Page && link.Kind == LinkKind.Mention && link.SourceId != page.Id)
            .Select(link => link.SourceId)
            .ToHashSet();
        if (sources.Count == 0)
        {
            return [];
        }

        return (await store.ListAsync(cancellationToken))
            .Where(source => sources.Contains(source.Id))
            .OrderBy(source => source.DisplayTitle, AreaService.NameOrder)
            .ThenBy(source => source.CreatedAt).ThenBy(source => source.Id)
            .ToList();
    }

    /// <summary>The links from a page, such as those its content makes.</summary>
    public Task<IReadOnlyList<RecordLink>> GetLinksFromAsync(LibraryPage page, CancellationToken cancellationToken = default) =>
        store.ListLinksFromAsync(RecordKind.Page, page.Id, cancellationToken);

    /// <summary>The pages, at every depth, beneath the page with <paramref name="id"/>.</summary>
    public static IEnumerable<LibraryPage> DescendantsOf(Guid id, IReadOnlyCollection<LibraryPage> pages)
    {
        var children = pages.ToLookup(page => page.ParentId);
        var pending = new Stack<Guid>([id]);
        var seen = new HashSet<Guid> { id };
        while (pending.TryPop(out var current))
        {
            foreach (var child in children[current])
            {
                // A cycle in stored data must not loop forever.
                if (seen.Add(child.Id))
                {
                    pending.Push(child.Id);
                    yield return child;
                }
            }
        }
    }

    /// <summary>Every node of a tree, parents before their children, in display order.</summary>
    public static IEnumerable<PageNode> Flatten(IEnumerable<PageNode> nodes) =>
        nodes.SelectMany(node => Flatten(node.Children).Prepend(node));

    /// <summary>The pages from the top level down to the parent of <paramref name="id"/>, in a tree.</summary>
    public static IReadOnlyList<LibraryPage> AncestorsOf(Guid id, IReadOnlyList<PageNode> tree)
    {
        var byId = Flatten(tree).ToDictionary(node => node.Page.Id, node => node.Page);
        var ancestors = new List<LibraryPage>();
        var current = byId.GetValueOrDefault(id)?.ParentId;
        while (current is { } parentId && byId.TryGetValue(parentId, out var parent) && ancestors.Count < byId.Count)
        {
            ancestors.Insert(0, parent);
            current = parent.ParentId;
        }

        return ancestors;
    }

    /// <summary>Changes a page and its live descendants in one save, returning them as saved.</summary>
    private async Task<IReadOnlyList<LibraryPage>> ChangeSubtreeAsync(LibraryPage page, Action<LibraryPage> change, CancellationToken cancellationToken)
    {
        var pages = await store.ListAsync(cancellationToken);
        // The caller's copy carries the revision the user saw, so a stale one still conflicts.
        var subtree = DescendantsOf(page.Id, pages).Prepend(page).ToList();
        var (wasArchived, wasDeletedAt) = (page.IsArchived, page.DeletedAt);
        foreach (var subtreePage in subtree)
        {
            change(subtreePage);
        }

        await SaveOrRevertAsync(subtree, () => (page.IsArchived, page.DeletedAt) = (wasArchived, wasDeletedAt), cancellationToken);
        return subtree;
    }

    private async Task SaveOrRevertAsync(IReadOnlyCollection<LibraryPage> pages, Action revert, CancellationToken cancellationToken)
    {
        try
        {
            await store.UpdateAsync(pages, cancellationToken);
        }
        catch
        {
            revert();
            throw;
        }
    }

    private static IReadOnlyList<PageNode> BuildTree(IReadOnlyCollection<LibraryPage> pages)
    {
        var ids = pages.Select(page => page.Id).ToHashSet();
        // A page whose parent isn't live is shown at the top level rather than lost.
        var children = pages.ToLookup(page => page.ParentId is { } parent && ids.Contains(parent) ? page.ParentId : null);
        var onPath = new HashSet<Guid>();

        IReadOnlyList<PageNode> Level(Guid? parentId, int depth) =>
            children[parentId]
                .OrderBy(page => page.DisplayTitle, AreaService.NameOrder)
                .ThenBy(page => page.CreatedAt).ThenBy(page => page.Id)
                .Where(page => onPath.Add(page.Id))
                .Select(page =>
                {
                    var node = new PageNode(page, Level(page.Id, depth + 1), depth);
                    onPath.Remove(page.Id);
                    return node;
                })
                .ToList();

        return Level(null, 0);
    }

    private static string CheckedTitle(string title, bool required = false)
    {
        var trimmed = title.Trim();
        if (required && trimmed.Length == 0)
        {
            throw new RuleException("A page needs a title.");
        }

        if (trimmed.Length > LibraryPage.TitleMaxLength)
        {
            throw new RuleException($"A page's title can be at most {LibraryPage.TitleMaxLength} characters.");
        }

        return trimmed;
    }
}
