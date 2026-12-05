using Avysen.Core.Captures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Avysen.Data.Captures;

internal sealed class CaptureConfiguration : IEntityTypeConfiguration<Capture>
{
    public void Configure(EntityTypeBuilder<Capture> builder)
    {
        builder.ToTable("Captures");
        builder.HasKey(capture => capture.Id);
        builder.Property(capture => capture.Text).HasMaxLength(Capture.TextMaxLength);
        builder.Property(capture => capture.Link).HasMaxLength(Capture.LinkMaxLength);
        builder.HasIndex(capture => capture.State);
    }
}

internal sealed class CaptureOutputConfiguration : IEntityTypeConfiguration<CaptureOutput>
{
    public void Configure(EntityTypeBuilder<CaptureOutput> builder)
    {
        builder.ToTable("CaptureOutputs");
        builder.HasKey(output => output.Id);
        builder.HasOne<Capture>().WithMany().HasForeignKey(output => output.CaptureId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(output => output.CaptureId);
        // The produced record can be of several types, so it has no foreign key; the index finds a record's origin.
        builder.HasIndex(output => output.RecordId);
    }
}
