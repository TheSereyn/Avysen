using Avysen.Core.Attachments;

namespace Avysen.Core.Tests.Attachments;

/// <summary>How an attachment's type and name are chosen (#146).</summary>
public class AttachmentTypesTests
{
    [Test]
    [Arguments(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }, "image/png")]
    [Arguments(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [Arguments(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "image/gif")]
    [Arguments(new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3, 4, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    public async Task An_image_is_known_by_its_bytes_whatever_it_claims(byte[] header, string expected)
    {
        await Assert.That(AttachmentTypes.Choose(header, "application/pdf")).IsEqualTo(expected);
        await Assert.That(AttachmentTypes.IsImage(expected)).IsTrue();
    }

    [Test]
    [Arguments("image/png", "application/octet-stream")]
    [Arguments("image/svg+xml", "image/svg+xml")]
    [Arguments("text/html", "text/html")]
    [Arguments("Application/PDF", "application/pdf")]
    [Arguments("text/html; charset=utf-8", "application/octet-stream")]
    [Arguments("", "application/octet-stream")]
    [Arguments(null, "application/octet-stream")]
    [Arguments("not a type", "application/octet-stream")]
    public async Task Anything_else_keeps_a_well_formed_claim_that_isn_t_an_image(string? claimed, string expected)
    {
        var text = "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray();

        var chosen = AttachmentTypes.Choose(text, claimed);

        await Assert.That(chosen).IsEqualTo(expected);
        await Assert.That(AttachmentTypes.IsImage(chosen)).IsFalse();
    }

    [Test]
    public async Task A_file_too_short_to_be_an_image_isn_t_one()
    {
        await Assert.That(AttachmentTypes.Choose([0x89, 0x50], "image/png")).IsEqualTo(AttachmentTypes.Unknown);
        await Assert.That(AttachmentTypes.Choose([], null)).IsEqualTo(AttachmentTypes.Unknown);
    }

    [Test]
    [Arguments("garden.png", "garden.png")]
    [Arguments("/home/someone/Pictures/garden.png", "garden.png")]
    [Arguments("C:\\Users\\someone\\garden.png", "garden.png")]
    [Arguments("  spaced.txt  ", "spaced.txt")]
    [Arguments("tab\there.txt", "tabhere.txt")]
    [Arguments("", "Attachment")]
    [Arguments(null, "Attachment")]
    [Arguments("..", "Attachment")]
    [Arguments("folder/", "Attachment")]
    public async Task A_name_is_its_last_part_without_control_characters(string? name, string expected)
    {
        await Assert.That(AttachmentService.CleanName(name)).IsEqualTo(expected);
    }

    [Test]
    public async Task A_long_name_is_cut_short_keeping_its_extension()
    {
        var name = AttachmentService.CleanName(new string('a', 400) + ".pdf");

        await Assert.That(name.Length).IsEqualTo(Attachment.NameMaxLength);
        await Assert.That(name).EndsWith("a.pdf");
    }
}
