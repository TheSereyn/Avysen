using Avysen.Core.Areas;
using Avysen.Core.Pages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Avysen.Data.Pages;

internal sealed class PageConfiguration : IEntityTypeConfiguration<LibraryPage>
{
    public void Configure(EntityTypeBuilder<LibraryPage> builder)
    {
        builder.ToTable("Pages");
        builder.HasKey(page => page.Id);
        builder.Property(page => page.Title).HasMaxLength(LibraryPage.TitleMaxLength);
        // Pages are never removed from the table while they have pages beneath them; deleting moves them to the trash.
        builder.HasOne<LibraryPage>().WithMany().HasForeignKey(page => page.ParentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Area>().WithMany().HasForeignKey(page => page.AreaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PageContentConfiguration : IEntityTypeConfiguration<PageContent>
{
    public void Configure(EntityTypeBuilder<PageContent> builder)
    {
        builder.ToTable("PageContents");
        builder.HasKey(content => content.Id);
        // The content shares its page's ID, so it is never generated.
        builder.Property(content => content.Id).ValueGeneratedNever();
        builder.HasOne<LibraryPage>().WithOne().HasForeignKey<PageContent>(content => content.Id).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RecordLinkConfiguration : IEntityTypeConfiguration<RecordLink>
{
    public void Configure(EntityTypeBuilder<RecordLink> builder)
    {
        builder.ToTable("Links");
        builder.HasKey(link => link.Id);
        // Either end can be of several types, so neither has a foreign key. The indexes find a record's
        // links, and the records that link to it.
        builder.HasIndex(link => new { link.SourceKind, link.SourceId });
        builder.HasIndex(link => new { link.TargetKind, link.TargetId });
    }
}
