using Avysen.Core.Areas;
using Avysen.Core.Records;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.Core.Tests.Areas;

public class AreaServiceTests
{
    private readonly MemoryAreaStore _store = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));
    private readonly AreaService _areas;

    public AreaServiceTests() => _areas = new AreaService(_store, _time);

    [Test]
    public async Task Creating_an_area_trims_its_name()
    {
        var area = await _areas.CreateAsync("  Home  ");

        await Assert.That(area.Name).IsEqualTo("Home");
        await Assert.That(area.ParentId).IsNull();
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task An_area_needs_a_name(string name)
    {
        await Assert.That(() => _areas.CreateAsync(name)).Throws<RuleException>();
    }

    [Test]
    public async Task A_name_longer_than_the_limit_is_refused()
    {
        await Assert.That(() => _areas.CreateAsync(new string('a', Area.NameMaxLength + 1))).Throws<RuleException>();
    }

    [Test]
    public async Task A_sub_area_needs_a_live_parent()
    {
        var parent = await _areas.CreateAsync("Home");
        await _areas.ArchiveAsync(parent);

        await Assert.That(() => _areas.CreateAsync("Garden", parent.Id)).Throws<RuleException>();
    }

    [Test]
    public async Task The_tree_nests_areas_and_sorts_each_level_by_name_in_natural_order()
    {
        var work = await _areas.CreateAsync("work");
        await _areas.CreateAsync("Home");
        await _areas.CreateAsync("Project 10", work.Id);
        await _areas.CreateAsync("Project 2", work.Id);

        var tree = await _areas.GetTreeAsync();

        await Assert.That(tree.Select(node => node.Area.Name)).IsEquivalentTo(["Home", "work"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(tree[1].Children.Select(node => node.Area.Name)).IsEquivalentTo(["Project 2", "Project 10"], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(tree[1].Children[0].Depth).IsEqualTo(1);
    }

    [Test]
    public async Task Renaming_changes_the_name()
    {
        var area = await _areas.CreateAsync("Hme");

        await _areas.RenameAsync(area, "Home");

        await Assert.That((await _areas.GetTreeAsync())[0].Area.Name).IsEqualTo("Home");
    }

    [Test]
    public async Task A_conflicting_rename_is_refused_and_the_name_goes_back()
    {
        var area = await _areas.CreateAsync("Home");
        _store.ChangeElsewhere(area.Id);

        await Assert.That(() => _areas.RenameAsync(area, "House")).Throws<RecordConflictException>();
        await Assert.That(area.Name).IsEqualTo("Home");
    }

    [Test]
    public async Task An_area_moves_under_another_and_back_to_the_top_level()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _areas.CreateAsync("Garden");

        await _areas.MoveAsync(garden, home.Id);
        await Assert.That((await _areas.GetTreeAsync()).Single().Children.Single().Area.Name).IsEqualTo("Garden");

        await _areas.MoveAsync(garden, null);
        await Assert.That((await _areas.GetTreeAsync()).Count).IsEqualTo(2);
    }

    [Test]
    public async Task Moving_an_area_into_itself_is_refused()
    {
        var home = await _areas.CreateAsync("Home");

        await Assert.That(() => _areas.MoveAsync(home, home.Id)).Throws<RuleException>();
    }

    [Test]
    public async Task Moving_an_area_into_one_of_its_own_sub_areas_is_refused_at_any_depth()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _areas.CreateAsync("Garden", home.Id);
        var shed = await _areas.CreateAsync("Shed", garden.Id);

        await Assert.That(() => _areas.MoveAsync(home, garden.Id)).Throws<RuleException>();
        await Assert.That(() => _areas.MoveAsync(home, shed.Id)).Throws<RuleException>();
        await Assert.That(home.ParentId).IsNull();
        await Assert.That(_store.All.Single(area => area.Id == home.Id).ParentId).IsNull();
    }

    [Test]
    public async Task The_move_targets_leave_out_the_area_and_its_sub_areas()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _areas.CreateAsync("Garden", home.Id);
        await _areas.CreateAsync("Shed", garden.Id);
        await _areas.CreateAsync("Work");

        var targets = await _areas.GetMoveTargetsAsync(garden);

        await Assert.That(targets.Select(node => node.Area.Name)).IsEquivalentTo(["Home", "Work"]);
    }

    [Test]
    public async Task Archiving_an_area_archives_its_sub_areas()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _areas.CreateAsync("Garden", home.Id);
        await _areas.CreateAsync("Shed", garden.Id);
        await _areas.CreateAsync("Work");

        await _areas.ArchiveAsync(home);

        await Assert.That((await _areas.GetTreeAsync()).Select(node => node.Area.Name)).IsEquivalentTo(["Work"]);
        await Assert.That(_store.All.Count(area => area.IsArchived)).IsEqualTo(3);
    }

    [Test]
    public async Task Deleting_an_area_moves_it_and_its_sub_areas_to_the_trash()
    {
        var home = await _areas.CreateAsync("Home");
        await _areas.CreateAsync("Garden", home.Id);

        await _areas.DeleteAsync(home);

        await Assert.That(await _areas.GetTreeAsync()).IsEmpty();
        await Assert.That(_store.All.All(area => area.DeletedAt == _time.GetUtcNow())).IsTrue();
    }

    [Test]
    public async Task A_conflicting_delete_changes_nothing()
    {
        var home = await _areas.CreateAsync("Home");
        await _areas.CreateAsync("Garden", home.Id);
        _store.ChangeElsewhere(home.Id);

        await Assert.That(() => _areas.DeleteAsync(home)).Throws<RecordConflictException>();
        await Assert.That(home.DeletedAt).IsNull();
        await Assert.That(_store.All.All(area => area.DeletedAt is null)).IsTrue();
    }

    [Test]
    public async Task Undoing_an_archive_brings_back_exactly_the_areas_archived_with_it()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _areas.CreateAsync("Garden", home.Id);
        var shed = await _areas.CreateAsync("Shed", garden.Id);
        var old = await _areas.CreateAsync("Old greenhouse", home.Id);
        await _areas.ArchiveAsync(old);

        var undo = await _areas.ArchiveAsync(home);
        await Assert.That(undo.Areas.Select(area => area.Id)).IsEquivalentTo([home.Id, garden.Id, shed.Id]);

        await _areas.UndoAsync(undo);

        await Assert.That(AreaService.Flatten(await _areas.GetTreeAsync()).Select(node => node.Area.Name)).IsEquivalentTo(["Home", "Garden", "Shed"]);
        await Assert.That(_store.All.Single(area => area.Id == old.Id).IsArchived).IsTrue();
    }

    [Test]
    public async Task Undoing_a_delete_restores_exactly_the_areas_deleted_with_it()
    {
        var home = await _areas.CreateAsync("Home");
        await _areas.CreateAsync("Garden", home.Id);
        var old = await _areas.CreateAsync("Old greenhouse", home.Id);
        await _areas.DeleteAsync(old);
        _time.Advance(TimeSpan.FromMinutes(5));

        var undo = await _areas.DeleteAsync(home);
        await _areas.UndoAsync(undo);

        await Assert.That(AreaService.Flatten(await _areas.GetTreeAsync()).Select(node => node.Area.Name)).IsEquivalentTo(["Home", "Garden"]);
        await Assert.That(_store.All.Single(area => area.Id == old.Id).DeletedAt).IsNotNull();
    }

    [Test]
    public async Task An_undo_after_a_change_elsewhere_conflicts_and_changes_nothing()
    {
        var home = await _areas.CreateAsync("Home");
        var garden = await _areas.CreateAsync("Garden", home.Id);
        var undo = await _areas.ArchiveAsync(home);
        _store.ChangeElsewhere(garden.Id);

        await Assert.That(() => _areas.UndoAsync(undo)).Throws<RecordConflictException>();
        await Assert.That(_store.All.All(area => area.IsArchived)).IsTrue();
    }
}
