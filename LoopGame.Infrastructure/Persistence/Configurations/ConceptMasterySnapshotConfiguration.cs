namespace LoopGame.Infrastructure.Persistence.Configurations;

public class ConceptMasterySnapshotConfiguration : IEntityTypeConfiguration<ConceptMasterySnapshot>
{
    public void Configure(EntityTypeBuilder<ConceptMasterySnapshot> builder)
    {
        builder.ToTable("ConceptMasterySnapshot");
        builder.HasKey(s => s.SnapshotId);
        builder.HasIndex(s => new { s.PlayerId, s.ShiftId, s.ConceptTag }).IsUnique();

        builder.Property(s => s.ConceptTag)
               .HasColumnType("varchar(50)")
               .IsRequired()
               .HasConversion(
                   v => v.ToString(),
                   v => Enum.Parse<Concept>(v, true));

        // DECIMAL(5,4): e.g. 0.7500
        builder.Property(s => s.MasteryScore)
               .HasPrecision(5, 4);

        builder.HasCheckConstraint("CHK_Mastery_Score",
            "\"MasteryScore\" BETWEEN 0 AND 1");

        builder.Property(s => s.EvidenceCount)
               .HasDefaultValue(0);

        builder.Property(s => s.SnapshottedAt)
               .HasColumnType("timestamp with time zone")
               .HasDefaultValueSql("NOW()");

        builder.HasOne(s => s.Player)
               .WithMany(p => p.MasterySnapshots)
               .HasForeignKey(s => s.PlayerId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.Shift)
               .WithMany(sh => sh.MasterySnapshots)
               .HasForeignKey(s => s.ShiftId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
