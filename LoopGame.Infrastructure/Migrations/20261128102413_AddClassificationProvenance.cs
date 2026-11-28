using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoopGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddClassificationProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ClassificationConfidence",
                schema: "public",
                table: "PracticeAttempt",
                type: "numeric(4,3)",
                precision: 4,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ClassificationExplanation",
                schema: "public",
                table: "PracticeAttempt",
                type: "character varying(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ClassificationSource",
                schema: "public",
                table: "PracticeAttempt",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "RuleBased");

            migrationBuilder.AddColumn<DateTime>(
                name: "ClassifiedAt",
                schema: "public",
                table: "PracticeAttempt",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "NOW()");

            migrationBuilder.AddColumn<bool>(
                name: "IsClassificationConfirmed",
                schema: "public",
                table: "PracticeAttempt",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CHK_PracticeAttempt_ClassificationConfidence",
                schema: "public",
                table: "PracticeAttempt",
                sql: "\"ClassificationConfidence\" BETWEEN 0 AND 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CHK_PracticeAttempt_ClassificationConfidence",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "ClassificationConfidence",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "ClassificationExplanation",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "ClassificationSource",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "ClassifiedAt",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "IsClassificationConfirmed",
                schema: "public",
                table: "PracticeAttempt");
        }
    }
}
