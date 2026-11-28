namespace LoopGame.Infrastructure.Persistence.Configurations;

public sealed class AssessmentOutboxMessageConfiguration : IEntityTypeConfiguration<AssessmentOutboxMessage>
{
    public void Configure(EntityTypeBuilder<AssessmentOutboxMessage> builder)
    {
        builder.ToTable("AssessmentOutboxMessage");
        builder.HasKey(m => m.EventKey);
        builder.Property(m => m.PayloadJson).HasColumnType("jsonb").IsRequired();
        builder.Property(m => m.Status).HasMaxLength(20).IsRequired();
        builder.Property(m => m.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(m => m.NextAttemptAt).HasColumnType("timestamp with time zone");
        builder.Property(m => m.DispatchedAt).HasColumnType("timestamp with time zone");
        builder.Property(m => m.LastError).HasMaxLength(2000);
        builder.HasIndex(m => new { m.Status, m.NextAttemptAt, m.CreatedAt });
    }
}
