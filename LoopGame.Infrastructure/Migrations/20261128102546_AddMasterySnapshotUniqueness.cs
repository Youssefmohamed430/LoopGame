using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoopGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMasterySnapshotUniqueness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM public."ConceptMasterySnapshot" duplicate
                USING (
                    SELECT "SnapshotId", row_number() OVER (
                        PARTITION BY "PlayerId", "ShiftId", "ConceptTag"
                        ORDER BY "SnapshottedAt" DESC, "SnapshotId" DESC) AS position
                    FROM public."ConceptMasterySnapshot"
                ) ranked
                WHERE duplicate."SnapshotId" = ranked."SnapshotId" AND ranked.position > 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_ConceptMasterySnapshot_PlayerId",
                schema: "public",
                table: "ConceptMasterySnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_ConceptMasterySnapshot_PlayerId_ShiftId_ConceptTag",
                schema: "public",
                table: "ConceptMasterySnapshot",
                columns: new[] { "PlayerId", "ShiftId", "ConceptTag" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ConceptMasterySnapshot_PlayerId_ShiftId_ConceptTag",
                schema: "public",
                table: "ConceptMasterySnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_ConceptMasterySnapshot_PlayerId",
                schema: "public",
                table: "ConceptMasterySnapshot",
                column: "PlayerId");
        }
    }
}
