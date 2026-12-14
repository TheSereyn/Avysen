using Avysen.Core.Areas;
using Avysen.Core.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Long lists draw only the rows in view, and the policy that blocks style attributes has nothing to report (#232).</summary>
public class LongListTests
{
    private const int TaskCount = 300;

    [Test]
    public async Task Today_with_many_tasks_reports_no_violation_and_draws_only_part_of_them()
    {
        await using var host = await BrowserHost.StartAsync();
        await AddTasksAsync(host, null);

        await host.OpenAsync("/today");

        await Assertions.Expect(host.Page.Locator(".task-row").First).ToBeVisibleAsync();
        await Assert.That(await host.Page.Locator(".task-row").CountAsync()).IsLessThan(TaskCount);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task An_area_with_many_tasks_reports_no_violation()
    {
        await using var host = await BrowserHost.StartAsync();
        var area = await host.Services.GetRequiredService<AreaService>().CreateAsync("Home");
        await AddTasksAsync(host, area.Id);

        await host.OpenAsync($"/areas/{area.Id}");

        await Assertions.Expect(host.Page.Locator(".task-row").First).ToBeVisibleAsync();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task The_page_is_as_tall_as_all_the_tasks_and_scrolling_draws_the_rest()
    {
        await using var host = await BrowserHost.StartAsync();
        await AddTasksAsync(host, null);
        await host.OpenAsync("/today");
        await Assertions.Expect(host.Page.Locator(".task-row").First).ToBeVisibleAsync();
        var firstTitle = await host.Page.Locator(".task-row .title").First.InnerTextAsync();
        var rowHeight = (await host.Page.Locator(".task-row").First.BoundingBoxAsync())!.Height;

        // The spacers stand in for every row not drawn, so the page is about as tall as the whole list.
        await host.Page.WaitForFunctionAsync($"() => document.documentElement.scrollHeight > {TaskCount * rowHeight * 0.9}");

        await host.Page.EvaluateAsync("() => window.scrollTo(0, document.documentElement.scrollHeight)");
        await host.Page.WaitForFunctionAsync("""
            () => [...document.querySelectorAll('.task-row')].some((row) => {
              const box = row.getBoundingClientRect();
              return box.top < innerHeight && box.bottom > innerHeight - 100;
            })
            """);

        await Assert.That(await host.Page.Locator(".task-row").CountAsync()).IsLessThan(TaskCount);
        await Assert.That(await host.Page.Locator(".task-row .title").First.InnerTextAsync()).IsNotEqualTo(firstTitle);

        await host.Page.EvaluateAsync("() => window.scrollTo(0, 0)");
        await Assertions.Expect(host.Page.Locator(".task-row .title").First).ToHaveTextAsync(firstTitle);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    private static async Task AddTasksAsync(BrowserHost host, Guid? areaId)
    {
        var tasks = host.Services.GetRequiredService<TaskService>();
        for (var number = 1; number <= TaskCount; number++)
        {
            await tasks.CreateAsync(new TaskDetails($"Task {number:000}", "", WorkTaskStatus.ToDo, Priority.None, new DateOnly(2020, 1, 1), null, areaId));
        }
    }
}
