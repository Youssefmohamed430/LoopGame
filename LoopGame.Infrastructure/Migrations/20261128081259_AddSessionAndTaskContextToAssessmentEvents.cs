using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LoopGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionAndTaskContextToAssessmentEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SessionId",
                schema: "public",
                table: "AssessmentEvent",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ShiftId",
                schema: "public",
                table: "AssessmentEvent",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TaskId",
                schema: "public",
                table: "AssessmentEvent",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentEvent_PlayerId_SessionId_RecordedAt",
                schema: "public",
                table: "AssessmentEvent",
                columns: new[] { "PlayerId", "SessionId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentEvent_PlayerId_ShiftId_RecordedAt",
                schema: "public",
                table: "AssessmentEvent",
                columns: new[] { "PlayerId", "ShiftId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentEvent_ShiftId",
                schema: "public",
                table: "AssessmentEvent",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentEvent_TaskId",
                schema: "public",
                table: "AssessmentEvent",
                column: "TaskId");

            migrationBuilder.AddForeignKey(
                name: "FK_AssessmentEvent_PracticeTask_TaskId",
                schema: "public",
                table: "AssessmentEvent",
                column: "TaskId",
                principalSchema: "public",
                principalTable: "PracticeTask",
                principalColumn: "TaskId",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_AssessmentEvent_Shift_ShiftId",
                schema: "public",
                table: "AssessmentEvent",
                column: "ShiftId",
                principalSchema: "public",
                principalTable: "Shift",
                principalColumn: "ShiftId",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssessmentEvent_PracticeTask_TaskId",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropForeignKey(
                name: "FK_AssessmentEvent_Shift_ShiftId",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentEvent_PlayerId_SessionId_RecordedAt",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentEvent_PlayerId_ShiftId_RecordedAt",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentEvent_ShiftId",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentEvent_TaskId",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropColumn(
                name: "SessionId",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropColumn(
                name: "ShiftId",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropColumn(
                name: "TaskId",
                schema: "public",
                table: "AssessmentEvent");
        }
    }
}
