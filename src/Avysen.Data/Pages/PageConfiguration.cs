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
