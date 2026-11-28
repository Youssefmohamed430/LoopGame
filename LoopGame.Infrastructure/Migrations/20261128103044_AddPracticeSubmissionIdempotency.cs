using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoopGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPracticeSubmissionIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "IdempotencyKey",
                schema: "public",
                table: "PracticeAttempt",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAttempt_PlayerId_IdempotencyKey",
                schema: "public",
                table: "PracticeAttempt",
                columns: new[] { "PlayerId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PracticeAttempt_PlayerId_IdempotencyKey",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                schema: "public",
                table: "PracticeAttempt");
        }
    }
}
