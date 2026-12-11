using Avysen.Core.Backups;
using Avysen.UI.Backups;
using Bunit;

namespace Avysen.UI.Tests.Backups;

public class BackupsSectionTests
{
    [Test]
    public async Task Shows_the_settings_and_says_there_are_no_backups_yet()
    {
        using var context = new AppTestContext();

        var section = context.Render<BackupsSection>();

        await Assert.That(section.Find("#backup-folder").TextContent).IsEqualTo(context.BackupStore.Folder);
        await Assert.That(section.Find("#backup-time").GetAttribute("value")).IsEqualTo("12:00:00");
        await Assert.That(section.Find("#backup-keep").GetAttribute("value")).IsEqualTo("10");
        await Assert.That(section.Find("#second-folder").TextContent.Trim()).IsEqualTo("No second folder");
        await Assert.That(section.Find(".empty-state p").TextContent).IsEqualTo("No backups yet.");
    }

    [Test]
    public async Task Lists_backups_newest_first_in_the_users_zone()
    {
        using var context = new AppTestContext();
        var folder = context.BackupStore.Folder;
        context.BackupStore.Add(folder, new Backup(Path.Combine(folder, "a"), new DateTimeOffset(2026, 6, 30, 11, 0, 0, TimeSpan.Zero), BackupKind.Daily, 840_000));
        context.BackupStore.Add(folder, new Backup(Path.Combine(folder, "b"), new DateTimeOffset(2026, 7, 1, 8, 15, 0, TimeSpan.Zero), BackupKind.BeforeMigration, 3_500_000));

        var section = context.Render<BackupsSection>();

        var rows = section.FindAll(".backup-list li").Select(row => string.Join(" | ", row.Children.Select(child => child.TextContent.Trim()))).ToList();
        await Assert.That(rows).IsEquivalentTo(
            ["1 Jul 2026, 09:15 | Before an upgrade | 3.3 MB | Restore…", "30 Jun 2026, 12:00 | Daily | 821 KB | Restore…"],
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    public async Task Backs_up_now_and_lists_the_new_backup()
    {
        using var context = new AppTestContext();
        var section = context.Render<BackupsSection>();

        section.FindAll("button").Single(button => button.TextContent.Trim() == "Back up now").Click();

        await Assert.That(section.Find("[role=status]").TextContent).IsEqualTo("Backed up");
        await Assert.That(context.BackupStore.List(context.BackupStore.Folder).Single().Kind).IsEqualTo(BackupKind.Manual);
        await Assert.That(section.FindAll(".backup-list li")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Says_when_the_backup_fails()
    {
        using var context = new AppTestContext();
        context.BackupStore.FailCreates = true;
        var section = context.Render<BackupsSection>();

        section.FindAll("button").Single(button => button.TextContent.Trim() == "Back up now").Click();

        await Assert.That(section.Find("[role=alert]").TextContent.Trim()).IsEqualTo("The backup couldn't be taken.");
        await Assert.That(section.Find("[role=status]").TextContent).IsEmpty();
        await Assert.That(section.Find("button").HasAttribute("disabled")).IsFalse();
    }

    [Test]
    public async Task Leaves_attachments_out_when_asked_and_says_which_backups_have_none()
    {
        using var context = new AppTestContext();
        var section = context.Render<BackupsSection>();
        await Assert.That(section.Find("#backup-attachments").GetAttribute("value")).IsEqualTo("included");
        await Assert.That(section.Find("#backup-attachments-hint").TextContent).Contains("a backup can't bring them back");

        section.Find("#backup-attachments").Change("left-out");
        section.FindAll("button").Single(button => button.TextContent.Trim() == "Back up now").Click();

        await Assert.That((await context.Backups.GetSettingsAsync()).IncludeAttachments).IsFalse();
        await Assert.That(section.Find(".backup-list .kind").TextContent).IsEqualTo("Backed up by you, without attachments");
        await Assert.That(section.FindAll("[role=alert]")).IsEmpty();
    }

    [Test]
    public async Task Says_how_many_attachments_could_not_be_backed_up()
    {
        using var context = new AppTestContext();
        context.BackupStore.MissingAttachments = 1;
        var section = context.Render<BackupsSection>();

        section.FindAll("button").Single(button => button.TextContent.Trim() == "Back up now").Click();

        await Assert.That(section.Find("[role=status]").TextContent).IsEqualTo("Backed up");
        await Assert.That(section.Find("[role=alert]").TextContent.Trim()).IsEqualTo("1 attachment couldn't be backed up, because its file is missing or damaged.");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Says_before_restoring_that_a_backup_holds_no_attachments(bool leftOut)
    {
        using var context = new AppTestContext();
        context.RestoreStore.AttachmentsLeftOut = leftOut;
        AddDaily(context);
        var section = context.Render<BackupsSection>();

        section.Find("button[aria-label='Restore the backup from 30 Jun 2026, 12:00']").Click();

        await Assert.That(section.Find("[role=group]").TextContent.Contains("It holds no attachments. Images and files that are still on this computer stay, and any that aren't will be missing", StringComparison.Ordinal))
            .IsEqualTo(leftOut);
    }

    [Test]
    public async Task Says_when_the_backups_folder_cannot_be_read()
    {
        using var context = new AppTestContext();
        context.BackupStore.FailLists = true;

        var section = context.Render<BackupsSection>();

        await Assert.That(section.Find("[role=alert]").TextContent.Trim()).IsEqualTo("The folder of backups couldn't be read.");
        await Assert.That(section.FindAll(".backup-list li")).IsEmpty();
    }

    [Test]
    public async Task Shows_a_backup_taken_elsewhere()
    {
        using var context = new AppTestContext();
        var section = context.Render<BackupsSection>();

        await context.Backups.BackUpAsync(BackupKind.Manual);

        section.WaitForState(() => section.FindAll(".backup-list li").Count == 1);
        await Assert.That(section.FindAll(".backup-list li")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Saves_the_daily_time_and_the_number_to_keep()
    {
        using var context = new AppTestContext();
        var section = context.Render<BackupsSection>();

        section.Find("#backup-time").Change("21:30:00");
        section.Find("#backup-keep").Change("4");

        await Assert.That(await context.Backups.GetSettingsAsync()).IsEqualTo(new BackupSettings(new TimeOnly(21, 30), 4, null));
        await Assert.That(section.Find("[role=status]").TextContent).IsEqualTo("Saved");
    }

    [Test]
    [Arguments("0")]
    [Arguments("")]
    [Arguments("101")]
    public async Task Refuses_a_number_to_keep_out_of_range(string value)
    {
        using var context = new AppTestContext();
        var section = context.Render<BackupsSection>();

        section.Find("#backup-keep").Change(value);

        await Assert.That(section.Find("[role=alert]").TextContent.Trim()).IsEqualTo("Keep from 1 to 100 daily backups.");
        await Assert.That((await context.Backups.GetSettingsAsync()).Keep).IsEqualTo(10);
    }

    [Test]
    public async Task Chooses_a_second_folder_with_the_system_chooser_and_can_stop_copying()
    {
        using var context = new AppTestContext();
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "avysen-tests", Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            context.JSInterop.Setup<string?>("avysen.chooseFolder", "backups").SetResult(folder);
            var section = context.Render<BackupsSection>();

            section.FindAll("button").Single(button => button.TextContent.Trim() == "Choose folder…").Click();

            await Assert.That(section.Find("#second-folder code").TextContent).IsEqualTo(folder);
            await Assert.That((await context.Backups.GetSettingsAsync()).SecondFolder).IsEqualTo(folder);

            section.FindAll("button").Single(button => button.TextContent.Trim() == "Stop copying").Click();

            await Assert.That((await context.Backups.GetSettingsAsync()).SecondFolder).IsNull();
            await Assert.That(section.FindAll("button").Select(button => button.TextContent.Trim())).DoesNotContain("Stop copying");
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    [Test]
    public async Task Keeps_the_setting_when_the_chooser_is_cancelled()
    {
        using var context = new AppTestContext();
        context.JSInterop.Setup<string?>("avysen.chooseFolder", "backups").SetResult(null);
        var section = context.Render<BackupsSection>();

        section.FindAll("button").Single(button => button.TextContent.Trim() == "Choose folder…").Click();

        await Assert.That(context.SettingsStore.Values).IsEmpty();
        await Assert.That(section.FindAll("[role=alert]")).IsEmpty();
    }

    [Test]
    public async Task Says_the_chooser_needs_the_desktop_app()
    {
        using var context = new AppTestContext();
        context.JSInterop.Setup<string?>("avysen.chooseFolder", "backups").SetException(new Microsoft.JSInterop.JSException("avysen is not defined"));
        var section = context.Render<BackupsSection>();

        section.FindAll("button").Single(button => button.TextContent.Trim() == "Choose folder…").Click();

        await Assert.That(section.Find("[role=alert]").TextContent.Trim()).IsEqualTo("Choosing a folder needs the Avysen desktop app.");
    }

    [Test]
    public async Task Checks_a_listed_backup_and_asks_before_restoring_it()
    {
        using var context = new AppTestContext();
        var backup = AddDaily(context);
        var section = context.Render<BackupsSection>();

        section.Find("button[aria-label='Restore the backup from 30 Jun 2026, 12:00']").Click();

        await Assert.That(context.RestoreStore.Checked).IsEquivalentTo([backup.Path]);
        var confirm = section.Find("[role=group]");
        await Assert.That(confirm.GetAttribute("aria-labelledby")).IsEqualTo("restore-question");
        await Assert.That(section.Find("#restore-question").TextContent).IsEqualTo("Restore the backup from 30 Jun 2026, 12:00?");
        await Assert.That(confirm.TextContent).Contains("Daily, 1,234 records, made by Avysen 0.2.0.");
        await Assert.That(confirm.TextContent).Contains("the restore finishes when you restart Avysen.");
        await Assert.That(context.RestoreStore.Staged).IsEmpty();
        // It's asked beside the backup.
        await Assert.That(section.FindAll(".backup-list li [role=group]")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Restores_and_restarts_through_the_shell()
    {
        using var context = new AppTestContext();
        var restarts = 0;
        using var connected = context.Restart.Connect(() =>
        {
            restarts++;
            return Task.CompletedTask;
        });
        var backup = AddDaily(context);
        var section = context.Render<BackupsSection>();
        section.Find("button[aria-label='Restore the backup from 30 Jun 2026, 12:00']").Click();
        await Assert.That(section.Find("[role=group]").TextContent).Contains("Avysen restarts with the restored data.");

        section.FindAll("[role=group] button").Single(button => button.TextContent.Trim() == "Restore").Click();

        await Assert.That(context.RestoreStore.Staged).IsEquivalentTo([backup.Path]);
        await Assert.That(restarts).IsEqualTo(1);
        await Assert.That(context.BackupStore.List(context.BackupStore.Folder).Select(listed => listed.Kind)).Contains(BackupKind.BeforeRestore);
        await Assert.That(section.Find("[role=status]").TextContent).IsEqualTo("Restarting Avysen…");
        await Assert.That(section.FindAll("[role=group]")).IsEmpty();
        await Assert.That(section.Find("button").HasAttribute("disabled")).IsTrue();
    }

    [Test]
    public async Task Says_to_restart_by_hand_without_the_shell()
    {
        using var context = new AppTestContext();
        AddDaily(context);
        var section = context.Render<BackupsSection>();
        section.Find("button[aria-label='Restore the backup from 30 Jun 2026, 12:00']").Click();

        section.FindAll("[role=group] button").Single(button => button.TextContent.Trim() == "Restore").Click();

        await Assert.That(section.Find("[role=status]").TextContent).IsEqualTo("The backup is ready. Restart Avysen to finish restoring.");
    }

    [Test]
    public async Task Cancel_restores_nothing()
    {
        using var context = new AppTestContext();
        AddDaily(context);
        var section = context.Render<BackupsSection>();
        section.Find("button[aria-label='Restore the backup from 30 Jun 2026, 12:00']").Click();

        section.FindAll("[role=group] button").Single(button => button.TextContent.Trim() == "Cancel").Click();

        await Assert.That(section.FindAll("[role=group]")).IsEmpty();
        await Assert.That(context.RestoreStore.Staged).IsEmpty();
    }

    [Test]
    public async Task Shows_why_a_backup_cannot_be_restored()
    {
        using var context = new AppTestContext();
        context.RestoreStore.Refusal = "This backup can't be restored. It was made by a newer version of Avysen.";
        AddDaily(context);
        var section = context.Render<BackupsSection>();

        section.Find("button[aria-label='Restore the backup from 30 Jun 2026, 12:00']").Click();

        await Assert.That(section.Find("[role=alert]").TextContent.Trim()).IsEqualTo("This backup can't be restored. It was made by a newer version of Avysen.");
        await Assert.That(section.FindAll("[role=group]")).IsEmpty();
    }

    [Test]
    public async Task Restores_from_a_file_chosen_with_the_system_chooser()
    {
        using var context = new AppTestContext();
        context.JSInterop.Setup<string?>("avysen.chooseBackup").SetResult("/media/usb/avysen-backup-20260630T110000Z-daily.zip");
        var section = context.Render<BackupsSection>();

        section.FindAll("button").Single(button => button.TextContent.Trim() == "Restore from a file…").Click();

        await Assert.That(context.RestoreStore.Checked).IsEquivalentTo(["/media/usb/avysen-backup-20260630T110000Z-daily.zip"]);
        await Assert.That(section.FindAll("[role=group]")).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Says_the_file_chooser_needs_the_desktop_app()
    {
        using var context = new AppTestContext();
        context.JSInterop.Setup<string?>("avysen.chooseBackup").SetException(new Microsoft.JSInterop.JSException("avysen is not defined"));
        var section = context.Render<BackupsSection>();

        section.FindAll("button").Single(button => button.TextContent.Trim() == "Restore from a file…").Click();

        await Assert.That(section.Find("[role=alert]").TextContent.Trim()).IsEqualTo("Choosing a file needs the Avysen desktop app.");
    }

    private static Backup AddDaily(AppTestContext context)
    {
        var folder = context.BackupStore.Folder;
        return context.BackupStore.Add(folder, new Backup(Path.Combine(folder, "avysen-backup-20260630T110000Z-daily.zip"), new DateTimeOffset(2026, 6, 30, 11, 0, 0, TimeSpan.Zero), BackupKind.Daily, 840_000));
    }

    [Test]
    [Arguments(500L, "1 KB")]
    [Arguments(860_160L, "840 KB")]
    [Arguments(1_572_864L, "1.5 MB")]
    [Arguments(3_221_225_472L, "3.0 GB")]
    public async Task Shows_sizes_in_round_units(long bytes, string text)
    {
        using var context = new AppTestContext();

        await Assert.That(BackupFormat.Size(bytes)).IsEqualTo(text);
    }
}
