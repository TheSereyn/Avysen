using Avysen.Core.Areas;
using Avysen.Core.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Avysen.Data.Tasks;

internal sealed class WorkTaskConfiguration : IEntityTypeConfiguration<WorkTask>
{
    public void Configure(EntityTypeBuilder<WorkTask> builder)
    {
        builder.ToTable("Tasks");
        builder.HasKey(task => task.Id);
        builder.Property(task => task.Title).HasMaxLength(WorkTask.TitleMaxLength);
        builder.HasOne<Area>().WithMany().HasForeignKey(task => task.AreaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkTask>().WithMany().HasForeignKey(task => task.ParentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(task => task.DueDate);
        builder.Ignore(task => task.IsOpen);
        builder.Ignore(task => task.IsSubtask);
    }
}

internal sealed class TaskActivityConfiguration : IEntityTypeConfiguration<TaskActivity>
{
    public void Configure(EntityTypeBuilder<TaskActivity> builder)
    {
        builder.ToTable("TaskActivity");
        builder.HasKey(activity => activity.Id);
        builder.HasOne<WorkTask>().WithMany().HasForeignKey(activity => activity.TaskId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(activity => activity.TaskId);
    }
}
