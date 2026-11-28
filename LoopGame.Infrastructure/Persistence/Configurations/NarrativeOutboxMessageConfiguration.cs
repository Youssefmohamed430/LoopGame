namespace LoopGame.Infrastructure.Persistence.Configurations;

public sealed class NarrativeOutboxMessageConfiguration : IEntityTypeConfiguration<NarrativeOutboxMessage>
{
    public void Configure(EntityTypeBuilder<NarrativeOutboxMessage> builder)
    {
        builder.ToTable("NarrativeOutboxMessage");
        builder.HasKey(m => m.MessageId);
        builder.Property(m => m.Status).HasMaxLength(20).IsRequired();
        builder.Property(m => m.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(m => m.NextAttemptAt).HasColumnType("timestamp with time zone");
        builder.Property(m => m.DispatchedAt).HasColumnType("timestamp with time zone");
        builder.Property(m => m.LastError).HasMaxLength(2000);
        builder.HasIndex(m => m.ChoiceId).IsUnique();
        builder.HasIndex(m => new { m.Status, m.NextAttemptAt, m.CreatedAt });
        builder.HasOne(m => m.Choice).WithMany().HasForeignKey(m => m.ChoiceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
