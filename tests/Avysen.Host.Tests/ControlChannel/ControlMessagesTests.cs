using Avysen.Host.ControlChannel;

namespace Avysen.Host.Tests.ControlChannel;

public class ControlMessagesTests
{
    [Test]
    public async Task Serializes_ready_as_one_line_with_its_port()
    {
        var line = ControlMessages.Serialize(new ReadyMessage(51234));

        await Assert.That(line).IsEqualTo("""{"type":"ready","port":51234}""");
    }

    [Test]
    public async Task Serializes_the_capture_shortcut_with_its_accelerator()
    {
        var line = ControlMessages.Serialize(new CaptureShortcutMessage("Control+Alt+Space"));

        await Assert.That(line).IsEqualTo("""{"type":"captureShortcut","accelerator":"Control\u002BAlt\u002BSpace"}""");
    }

    [Test]
    public async Task Serializes_a_notification_with_its_title_and_body()
    {
        var line = ControlMessages.Serialize(new NotifyMessage("Backup failed", "Try again."));

        await Assert.That(line).IsEqualTo("""{"type":"notify","title":"Backup failed","body":"Try again."}""");
    }

    [Test]
    public async Task Serializes_restart_with_only_its_type()
    {
        await Assert.That(ControlMessages.Serialize(new RestartMessage())).IsEqualTo("""{"type":"restart"}""");
    }

    [Test]
    public async Task Parses_back_up_now()
    {
        var result = ControlMessages.Parse("""{"type":"backUpNow"}""");

        await Assert.That(result).IsEqualTo(new ParsedShellLine(new BackUpNowMessage()));
    }

    [Test]
    public async Task Parses_quit()
    {
        var result = ControlMessages.Parse("""{"type":"quit"}""");

        await Assert.That(result).IsEqualTo(new ParsedShellLine(new QuitMessage()));
    }

    [Test]
    [Arguments("""{"type":"show-window"}""", "show-window")]
    [Arguments("""{"type":"Quit"}""", "Quit")]
    [Arguments("""{"type":"ready","port":1}""", "ready")]
    public async Task Reports_a_message_type_it_does_not_know(string line, string type)
    {
        var result = ControlMessages.Parse(line);

        await Assert.That(result).IsEqualTo(new UnknownShellLine(type));
    }

    [Test]
    [Arguments("not json")]
    [Arguments("""{"type":"quit""")]
    [Arguments("[]")]
    [Arguments("""{"kind":"quit"}""")]
    [Arguments("""{"type":7}""")]
    [Arguments("""{"type":"quit","extra":true}""")]
    [Arguments("""{"type":"quit","type":"quit"}""")]
    [Arguments("""{"type":"backUpNow","kind":"daily"}""")]
    public async Task Rejects_a_line_that_is_not_a_valid_message(string line)
    {
        var result = ControlMessages.Parse(line);

        await Assert.That(result).IsTypeOf<InvalidShellLine>();
    }

    [Test]
    public async Task Invalid_line_reason_does_not_repeat_the_line()
    {
        const string Line = """{"type":"quit","secret":"do-not-log"}""";

        var result = (InvalidShellLine)ControlMessages.Parse(Line);

        await Assert.That(result.Reason).DoesNotContain("do-not-log");
    }
}
