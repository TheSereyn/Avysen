using Avysen.Core.Attachments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Avysen.Data.Attachments;

internal sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.ToTable("Attachments");
        builder.HasKey(attachment => attachment.Id);
        builder.Property(attachment => attachment.Hash).HasMaxLength(64);
        builder.Property(attachment => attachment.Name).HasMaxLength(Attachment.NameMaxLength);
        builder.Property(attachment => attachment.ContentType).HasMaxLength(Attachment.ContentTypeMaxLength);
        // Finds the records that share a file, so cleaning up keeps a file while any page refers to one.
        builder.HasIndex(attachment => attachment.Hash);
    }
}
