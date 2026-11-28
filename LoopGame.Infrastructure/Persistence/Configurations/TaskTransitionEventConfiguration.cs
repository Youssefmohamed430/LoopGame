namespace LoopGame.Infrastructure.Persistence.Configurations;

public sealed class TaskTransitionEventConfiguration : IEntityTypeConfiguration<TaskTransitionEvent>
{
    public void Configure(EntityTypeBuilder<TaskTransitionEvent> builder)
    {
        builder.ToTable("TaskTransitionEvent");
        builder.HasKey(e => e.TaskTransitionEventId);
        builder.Property(e => e.TaskTransitionEventId).UseIdentityByDefaultColumn();
        builder.Property(e => e.RecordedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("NOW()");
        builder.HasOne(e => e.player).WithMany(p => p.TaskTransitionEvents)
            .HasForeignKey(e => e.PlayerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.Session).WithMany(s => s.TaskTransitionEvents)
            .HasForeignKey(e => new { e.SessionId, e.PlayerId })
            .HasPrincipalKey(s => new { s.Id, s.PlayerId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(e => e.FromTask).WithMany().HasForeignKey(e => e.FromTaskId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(e => e.ToTask).WithMany().HasForeignKey(e => e.ToTaskId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.PlayerId, e.SessionId, e.RecordedAt });
    }
}
