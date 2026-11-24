using LoopGame.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoopGame.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261124150000_AddStoryBeatAnchorFlag")]
public partial class AddStoryBeatAnchorFlag : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsAnchorBeat",
            schema: "public",
            table: "StoryBeat",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddCheckConstraint(
            name: "CHK_Beat_AnchorDefinition",
            schema: "public",
            table: "StoryBeat",
            sql: "\"IsAnchorBeat\" = false OR (beat_type = 'narrative' AND \"HasChoices\" = true AND \"IsAiGenerated\" = false AND \"PlayerId\" IS NULL)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CHK_Beat_AnchorDefinition",
            schema: "public",
            table: "StoryBeat");
        migrationBuilder.DropColumn(
            name: "IsAnchorBeat",
            schema: "public",
            table: "StoryBeat");
    }
}
