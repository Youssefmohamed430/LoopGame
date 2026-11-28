
namespace LoopGame.Infrastructure.Persistence.Configurations;

public class PlayerSessionConfiguration : IEntityTypeConfiguration<PlayerSession>
{
    public void Configure(EntityTypeBuilder<PlayerSession> builder)
    {
        builder.ToTable("PlayerSessions");

        builder.HasKey(ps => ps.Id);
        builder.HasAlternateKey(ps => new { ps.Id, ps.PlayerId });

        builder.HasOne(ps => ps.Player)
            .WithMany(p => p.Sessions)
            .HasForeignKey(ps => ps.PlayerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(ps => ps.Shift)
            .WithMany(s => s.Sessions)
            .HasForeignKey(ps => ps.ShiftId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
