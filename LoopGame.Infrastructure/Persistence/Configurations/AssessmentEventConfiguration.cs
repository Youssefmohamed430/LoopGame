namespace LoopGame.Infrastructure.Persistence.Configurations;

public class AssessmentEventConfiguration : IEntityTypeConfiguration<AssessmentEvent>
{
    public void Configure(EntityTypeBuilder<AssessmentEvent> builder)
    {
        builder.ToTable("AssessmentEvent");

        // BIGINT primary key for high-volume inserts
        builder.HasKey(e => e.EventId);
        builder.Property(e => e.EventId)
               .UseIdentityByDefaultColumn();
        builder.HasIndex(e => e.EventKey).IsUnique().HasFilter("\"EventKey\" IS NOT NULL");

        builder.Property(e => e.EventType)
               .HasColumnType("varchar(50)")
               .IsRequired();

        builder.HasCheckConstraint("CHK_Assessment_EventType",
            "\"EventType\" IN ('choice_submission','practice_attempt','hint_request'," +
            "'side_task_submission','desktop_interaction','consequence_trigger'," +
            "'gate_cleared','shift_completed')");

        builder.Property(e => e.ConceptTag)
               .HasColumnType("varchar(50)")
               .HasConversion(
                   v => v.HasValue ? v.Value.ToString() : null,
                   v => string.IsNullOrEmpty(v) ? null : Enum.Parse<Concept>(v, true));

        builder.Property(e => e.Tier)
               .HasColumnType("varchar(20)");

        // PostgreSQL native jsonb column
        builder.Property(e => e.Payload)
               .HasColumnType("jsonb");

        builder.Property(e => e.RecordedAt)
               .HasColumnType("timestamp with time zone")
               .HasDefaultValueSql("NOW()");

        builder.HasOne(e => e.Player)
               .WithMany(p => p.AssessmentEvents)
               .HasForeignKey(e => e.PlayerId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(e => e.Shift)
               .WithMany(s => s.AssessmentEvents)
               .HasForeignKey(e => e.ShiftId)
               .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(e => e.PracticeTask)
                .WithMany(t => t.AssessmentEvents)
                .HasForeignKey(e => e.TaskId)
                .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(e => e.Session)
               .WithMany(s => s.Events)
               .HasForeignKey(e => new { e.SessionId, e.PlayerId })
               .HasPrincipalKey(s => new { s.Id, s.PlayerId })
               .OnDelete(DeleteBehavior.Restrict);

        // Composite index: AI weakest concept calculation
        builder.HasIndex(e => new { e.PlayerId, e.EventType, e.RecordedAt })
               .HasDatabaseName("IX_Assessment_Player_Type");

        builder.HasIndex(x => new
        {
            x.PlayerId,
            x.SessionId,
            x.RecordedAt
        });

        builder.HasIndex(x => new
        {
            x.PlayerId,
            x.ShiftId,
            x.RecordedAt
        });
    }
}
