using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoopGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddErrorTaxonomyConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CHK_PracticeAttempt_ClassificationSource",
                schema: "public",
                table: "PracticeAttempt",
                sql: "\"ClassificationSource\" IN ('RuleBased','AI','Human')");

            migrationBuilder.AddCheckConstraint(
                name: "CHK_PracticeAttempt_ErrorType",
                schema: "public",
                table: "PracticeAttempt",
                sql: "\"ErrorType\" IN ('CompilationError','RuntimeError','TimeoutError','WrongAnswer','ExecutionInfrastructureError','Success','Unknown')");

            migrationBuilder.AddCheckConstraint(
                name: "CHK_PracticeAttempt_LearningCategory",
                schema: "public",
                table: "PracticeAttempt",
                sql: "\"LearningCategory\" IN ('Variables','Conditions','Loops','Arrays','Functions','Other','Unknown','Basics')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CHK_PracticeAttempt_ClassificationSource",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropCheckConstraint(
                name: "CHK_PracticeAttempt_ErrorType",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropCheckConstraint(
                name: "CHK_PracticeAttempt_LearningCategory",
                schema: "public",
                table: "PracticeAttempt");
        }
    }
}
