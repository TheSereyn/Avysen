using Avysen.Core.Pages;
using Avysen.Core.Tasks;

namespace Avysen.Core.Tests.Pages;

public class TaskListEmbedTests
{
    private static readonly Guid _pageArea = Guid.CreateVersion7();

    [Test]
    public async Task By_default_it_lists_the_open_tasks_in_the_page_s_area_and_its_sub_areas()
    {
        var filter = TaskListEmbed.From(null, null, null, null, null).ToFilter(_pageArea);

        await Assert.That(filter.AreaIds).IsEquivalentTo([_pageArea]);
        await Assert.That(filter.IncludeSubAreas).IsTrue();
        await Assert.That(filter.Statuses).IsEquivalentTo(TaskFilter.OpenStatuses);
        await Assert.That(filter.Due).IsEmpty();
        await Assert.That(filter.Priorities).IsEmpty();
    }

    [Test]
    public async Task Each_setting_becomes_its_condition_in_the_task_filter()
    {
        var area = Guid.CreateVersion7();

        var settings = TaskListEmbed.From(area.ToString(), false, "done", "next7Days", "high");
        var filter = settings.ToFilter(_pageArea);

        await Assert.That(filter.AreaIds).IsEquivalentTo([area]);
        await Assert.That(filter.IncludeSubAreas).IsFalse();
        await Assert.That(filter.Statuses).IsEquivalentTo([WorkTaskStatus.Done]);
        await Assert.That(filter.Due).IsEquivalentTo([DueCondition.Next7Days]);
        await Assert.That(filter.Priorities).IsEquivalentTo([Priority.High]);
        await Assert.That((settings.StatusWord, settings.DueWord, settings.PriorityWord)).IsEqualTo(("done", "next7Days", "high"));
    }

    [Test]
    [Arguments("open", new[] { WorkTaskStatus.ToDo, WorkTaskStatus.InProgress, WorkTaskStatus.Waiting })]
    [Arguments("waiting", new[] { WorkTaskStatus.Waiting })]
    [Arguments("done", new[] { WorkTaskStatus.Done })]
    [Arguments("all", new WorkTaskStatus[0])]
    public async Task Status_words_choose_statuses(string word, WorkTaskStatus[] statuses) =>
        await Assert.That(TaskListEmbed.From(null, null, word, null, null).ToFilter(_pageArea).Statuses).IsEquivalentTo(statuses);

    [Test]
    public async Task Any_area_lists_every_area_and_never_needs_the_page_s()
    {
        var settings = TaskListEmbed.From("any", true, null, null, "none");

        await Assert.That(settings.ToFilter(null).AreaIds).IsEmpty();
        await Assert.That(settings.NeedsPageArea(null)).IsFalse();
        await Assert.That(settings.ToFilter(null).Priorities).IsEquivalentTo([Priority.None]);
    }

    [Test]
    public async Task This_area_on_a_page_without_one_has_nothing_to_list()
    {
        var settings = TaskListEmbed.From("this", true, null, null, null);

        await Assert.That(settings.NeedsPageArea(null)).IsTrue();
        await Assert.That(settings.NeedsPageArea(_pageArea)).IsFalse();
    }

    [Test]
    public async Task A_word_it_does_not_know_reads_as_the_default()
    {
        var settings = TaskListEmbed.From("somewhere", null, "sleeping", "someday", "urgent");

        await Assert.That(settings).IsEqualTo(new TaskListEmbed());
    }
}
