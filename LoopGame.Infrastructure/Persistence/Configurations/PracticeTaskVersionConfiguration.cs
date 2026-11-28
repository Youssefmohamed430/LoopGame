namespace LoopGame.Infrastructure.Persistence.Configurations;

public sealed class PracticeTaskVersionConfiguration : IEntityTypeConfiguration<PracticeTaskVersion>
{
    public void Configure(EntityTypeBuilder<PracticeTaskVersion> builder)
    {
        builder.ToTable("PracticeTaskVersion");
        builder.HasKey(v => v.TaskVersionId);
        builder.Property(v => v.TaskVersionId).UseIdentityByDefaultColumn();
        builder.Property(v => v.Title).HasMaxLength(200).IsRequired();
        builder.Property(v => v.Description).IsRequired();
        builder.Property(v => v.ConceptTag).HasConversion<string>().HasColumnType("varchar(50)");
        builder.Property(v => v.Difficulty).HasMaxLength(20).IsRequired();
        builder.Property(v => v.EgpReward).HasPrecision(8, 2);
        builder.Property(v => v.TestCasesJson).HasColumnType("jsonb").IsRequired();
        builder.Property(v => v.CreatedAt).HasColumnType("timestamp with time zone");
        builder.HasIndex(v => new { v.TaskId, v.VersionNumber }).IsUnique();
        builder.HasOne(v => v.Task).WithMany(t => t.Versions)
            .HasForeignKey(v => v.TaskId).OnDelete(DeleteBehavior.Restrict);
    }
}
