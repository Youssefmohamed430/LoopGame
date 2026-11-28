namespace LoopGame.Infrastructure.Persistence.Configurations;

public class PracticeAttemptConfiguration : IEntityTypeConfiguration<PracticeAttempt>
{
    public void Configure(EntityTypeBuilder<PracticeAttempt> builder)
    {
        builder.ToTable("PracticeAttempt");
        builder.HasKey(a => a.AttemptId);

        // ChoiceTier enum → string
        builder.Property(a => a.Tier)
               .HasColumnType("varchar(20)")
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<ChoiceTier>(v));

        builder.HasCheckConstraint("CHK_PracticeAttempt_Tier",
            "\"Tier\" IN ('Ideal', 'Acceptable', 'Debt', 'Mistake')");

        // PostgreSQL native jsonb column
        builder.Property(a => a.TestResults)
               .HasColumnType("jsonb")
               .IsRequired();

        builder.Property(a => a.SubmittedAt)
               .HasColumnType("timestamp with time zone")
               .HasDefaultValueSql("NOW()");

        builder.HasOne(a => a.Player)
               .WithMany(p => p.PracticeAttempts)
               .HasForeignKey(a => a.PlayerId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(a => a.Task)
               .WithMany(t => t.Attempts)
               .HasForeignKey(a => a.TaskId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.TaskVersion)
               .WithMany(v => v.Attempts)
               .HasForeignKey(a => a.TaskVersionId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.Session)
               .WithMany()
               .HasForeignKey(a => new { a.SessionId, a.PlayerId })
               .HasPrincipalKey(s => new { s.Id, s.PlayerId })
               .OnDelete(DeleteBehavior.Restrict);

        builder.Property(a => a.ErrorType).HasMaxLength(40).HasDefaultValue("Unknown").IsRequired();
        builder.Property(a => a.LearningCategory).HasMaxLength(40).HasDefaultValue("Unknown").IsRequired();
        builder.Property(a => a.TaxonomyVersion).HasDefaultValue(1);
        builder.Property(a => a.ClassificationSource).HasMaxLength(20).HasDefaultValue("RuleBased").IsRequired();
        builder.Property(a => a.ClassificationConfidence).HasPrecision(4, 3);
        builder.Property(a => a.ClassificationExplanation).HasMaxLength(500).IsRequired();
        builder.Property(a => a.ClassifiedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("NOW()");
        builder.HasCheckConstraint("CHK_PracticeAttempt_ClassificationConfidence", "\"ClassificationConfidence\" BETWEEN 0 AND 1");
        builder.HasCheckConstraint("CHK_PracticeAttempt_TaxonomyVersion", "\"TaxonomyVersion\" > 0");
        builder.HasCheckConstraint("CHK_PracticeAttempt_ErrorType",
            "\"ErrorType\" IN ('CompilationError','RuntimeError','TimeoutError','WrongAnswer','ExecutionInfrastructureError','Success','Unknown')");
        builder.HasCheckConstraint("CHK_PracticeAttempt_LearningCategory",
            "\"LearningCategory\" IN ('Variables','Conditions','Loops','Arrays','Functions','Other','Unknown','Basics')");
        builder.HasCheckConstraint("CHK_PracticeAttempt_ClassificationSource",
            "\"ClassificationSource\" IN ('RuleBased','AI','Human')");
        builder.HasIndex(a => new { a.PlayerId, a.TaskId, a.AttemptNumber }).IsUnique();
        builder.HasIndex(a => new { a.PlayerId, a.IdempotencyKey }).IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");

        // Composite index: anti-struggle detector & hint logic
        builder.HasIndex(a => new { a.PlayerId, a.TaskId, a.SubmittedAt })
               .HasDatabaseName("IX_Attempt_Player_Task");
    }
}
