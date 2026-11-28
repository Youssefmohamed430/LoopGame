using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoopGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNarrativeOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "NarrativeOutboxMessage",
                schema: "public",
                columns: table => new
                {
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChoiceId = table.Column<int>(type: "integer", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DispatchedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NarrativeOutboxMessage", x => x.MessageId);
                    table.ForeignKey(
                        name: "FK_NarrativeOutboxMessage_Choice_ChoiceId",
                        column: x => x.ChoiceId,
                        principalSchema: "public",
                        principalTable: "Choice",
                        principalColumn: "ChoiceId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NarrativeOutboxMessage_ChoiceId",
                schema: "public",
                table: "NarrativeOutboxMessage",
                column: "ChoiceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NarrativeOutboxMessage_Status_NextAttemptAt_CreatedAt",
                schema: "public",
                table: "NarrativeOutboxMessage",
                columns: new[] { "Status", "NextAttemptAt", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NarrativeOutboxMessage",
                schema: "public");
        }
    }
}
