using LoopGame.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoopGame.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261124153000_AddDynamicConsequenceSource")]
public partial class AddDynamicConsequenceSource : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "SourcePlayerChoiceId",
            schema: "public",
            table: "Consequence",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "UQ_Consequence_SourcePlayerChoice",
            schema: "public",
            table: "Consequence",
            column: "SourcePlayerChoiceId",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Consequence_PlayerChoice_SourcePlayerChoiceId",
            schema: "public",
            table: "Consequence",
            column: "SourcePlayerChoiceId",
            principalSchema: "public",
            principalTable: "PlayerChoice",
            principalColumn: "PlayerChoiceId",
            onDelete: ReferentialAction.SetNull);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Consequence_PlayerChoice_SourcePlayerChoiceId",
            schema: "public",
            table: "Consequence");

        migrationBuilder.DropIndex(
            name: "UQ_Consequence_SourcePlayerChoice",
            schema: "public",
            table: "Consequence");

        migrationBuilder.DropColumn(
            name: "SourcePlayerChoiceId",
            schema: "public",
            table: "Consequence");
    }
}
