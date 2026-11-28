using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace LoopGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Phase4TaskVersionTaxonomyAndOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AttemptNumber",
                schema: "public",
                table: "PracticeAttempt",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ErrorType",
                schema: "public",
                table: "PracticeAttempt",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<bool>(
                name: "IsCorrect",
                schema: "public",
                table: "PracticeAttempt",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsFirstAttemptCorrect",
                schema: "public",
                table: "PracticeAttempt",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LearningCategory",
                schema: "public",
                table: "PracticeAttempt",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<Guid>(
                name: "SessionId",
                schema: "public",
                table: "PracticeAttempt",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TaskVersionId",
                schema: "public",
                table: "PracticeAttempt",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TaxonomyVersion",
                schema: "public",
                table: "PracticeAttempt",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "EventKey",
                schema: "public",
                table: "AssessmentEvent",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AssessmentOutboxMessage",
                schema: "public",
                columns: table => new
                {
                    EventKey = table.Column<Guid>(type: "uuid", nullable: false),
                    PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DispatchedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssessmentOutboxMessage", x => x.EventKey);
                });

            migrationBuilder.CreateTable(
                name: "PlayerSessions",
                schema: "public",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    ShiftId = table.Column<int>(type: "integer", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastActivityAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PausedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AccumulatedActiveSeconds = table.Column<long>(type: "bigint", nullable: false),
                    IsPaused = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerSessions", x => x.Id);
                    table.UniqueConstraint("AK_PlayerSessions_Id_PlayerId", x => new { x.Id, x.PlayerId });
                    table.ForeignKey(
                        name: "FK_PlayerSessions_Player_PlayerId",
                        column: x => x.PlayerId,
                        principalSchema: "public",
                        principalTable: "Player",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PlayerSessions_Shift_ShiftId",
                        column: x => x.ShiftId,
                        principalSchema: "public",
                        principalTable: "Shift",
                        principalColumn: "ShiftId",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PracticeTaskVersion",
                schema: "public",
                columns: table => new
                {
                    TaskVersionId = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TaskId = table.Column<int>(type: "integer", nullable: false),
                    VersionNumber = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    StarterCode = table.Column<string>(type: "text", nullable: true),
                    ConceptTag = table.Column<string>(type: "varchar(50)", nullable: false),
                    Difficulty = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    MaxAttempts = table.Column<short>(type: "smallint", nullable: false),
                    EgpReward = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    TestCasesJson = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PracticeTaskVersion", x => x.TaskVersionId);
                    table.ForeignKey(
                        name: "FK_PracticeTaskVersion_PracticeTask_TaskId",
                        column: x => x.TaskId,
                        principalSchema: "public",
                        principalTable: "PracticeTask",
                        principalColumn: "TaskId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TaskTransitionEvent",
                schema: "public",
                columns: table => new
                {
                    TaskTransitionEventId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromTaskId = table.Column<int>(type: "integer", nullable: true),
                    ToTaskId = table.Column<int>(type: "integer", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskTransitionEvent", x => x.TaskTransitionEventId);
                    table.ForeignKey(
                        name: "FK_TaskTransitionEvent_PlayerSessions_SessionId_PlayerId",
                        columns: x => new { x.SessionId, x.PlayerId },
                        principalSchema: "public",
                        principalTable: "PlayerSessions",
                        principalColumns: new[] { "Id", "PlayerId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TaskTransitionEvent_Player_PlayerId",
                        column: x => x.PlayerId,
                        principalSchema: "public",
                        principalTable: "Player",
                        principalColumn: "PlayerId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TaskTransitionEvent_PracticeTask_FromTaskId",
                        column: x => x.FromTaskId,
                        principalSchema: "public",
                        principalTable: "PracticeTask",
                        principalColumn: "TaskId",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_TaskTransitionEvent_PracticeTask_ToTaskId",
                        column: x => x.ToTaskId,
                        principalSchema: "public",
                        principalTable: "PracticeTask",
                        principalColumn: "TaskId",
                        onDelete: ReferentialAction.Restrict);
                });

            // Preserve the exact task and evaluator state for existing attempts.
            migrationBuilder.Sql("""
                INSERT INTO public."PracticeTaskVersion"
                    ("TaskId", "VersionNumber", "Title", "Description", "StarterCode", "ConceptTag", "Difficulty", "MaxAttempts", "EgpReward", "TestCasesJson", "CreatedAt")
                SELECT t."TaskId", 1, t."Title", t."Description", t."StarterCode", t."ConceptTag", t."Difficulty", t."MaxAttempts", t."EgpReward",
                    COALESCE((SELECT jsonb_agg(jsonb_build_object('TestCaseId', tc."TestCaseId", 'TestInput', tc."TestInput", 'ExpectedOutput', tc."ExpectedOutput", 'IsHidden', tc."IsHidden", 'Description', tc."Description") ORDER BY tc."TestCaseId")
                              FROM public."TestCase" tc WHERE tc."TaskId" = t."TaskId"), '[]'::jsonb), t."CreatedAt"
                FROM public."PracticeTask" t;

                WITH numbered AS (
                    SELECT a."AttemptId", a."TaskId", row_number() OVER (PARTITION BY a."PlayerId", a."TaskId" ORDER BY a."SubmittedAt", a."AttemptId") AS attempt_number
                    FROM public."PracticeAttempt" a
                )
                UPDATE public."PracticeAttempt" a SET "AttemptNumber" = n.attempt_number::integer,
                    "TaskVersionId" = v."TaskVersionId",
                    "IsCorrect" = (jsonb_typeof(a."TestResults") = 'array' AND jsonb_array_length(a."TestResults") > 0 AND NOT EXISTS (
                        SELECT 1 FROM jsonb_array_elements(a."TestResults") r WHERE COALESCE(r->>'passed', 'false') <> 'true')),
                    "IsFirstAttemptCorrect" = CASE WHEN n.attempt_number = 1 THEN (jsonb_typeof(a."TestResults") = 'array' AND jsonb_array_length(a."TestResults") > 0 AND NOT EXISTS (
                        SELECT 1 FROM jsonb_array_elements(a."TestResults") r WHERE COALESCE(r->>'passed', 'false') <> 'true')) ELSE NULL END,
                    "ErrorType" = 'Unknown', "LearningCategory" = 'Unknown', "TaxonomyVersion" = 1
                FROM numbered n
                JOIN public."PracticeTaskVersion" v ON v."TaskId" = n."TaskId" AND v."VersionNumber" = 1
                WHERE a."AttemptId" = n."AttemptId";
                """);

            migrationBuilder.AlterColumn<int>(
                name: "TaskVersionId",
                schema: "public",
                table: "PracticeAttempt",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 0);

            migrationBuilder.Sql("""
                INSERT INTO public."PracticeTaskVersion"
                    ("TaskId", "VersionNumber", "Title", "Description", "StarterCode", "ConceptTag", "Difficulty", "MaxAttempts", "EgpReward", "TestCasesJson", "CreatedAt")
                SELECT t."TaskId", 1, t."Title", t."Description", t."StarterCode", t."ConceptTag", t."Difficulty", t."MaxAttempts", t."EgpReward",
                    COALESCE((SELECT jsonb_agg(jsonb_build_object('TestCaseId', tc."TestCaseId", 'TestInput', tc."TestInput", 'ExpectedOutput', tc."ExpectedOutput", 'IsHidden', tc."IsHidden", 'Description', tc."Description") ORDER BY tc."TestCaseId")
                              FROM public."TestCase" tc WHERE tc."TaskId" = t."TaskId"), '[]'::jsonb), t."CreatedAt"
                FROM public."PracticeTask" t;

                WITH numbered AS (
                    SELECT a."AttemptId", a."TaskId", row_number() OVER (PARTITION BY a."PlayerId", a."TaskId" ORDER BY a."SubmittedAt", a."AttemptId") AS attempt_number
                    FROM public."PracticeAttempt" a
                )
                UPDATE public."PracticeAttempt" a SET "AttemptNumber" = n.attempt_number::integer,
                    "TaskVersionId" = v."TaskVersionId",
                    "IsCorrect" = (jsonb_typeof(a."TestResults") = 'array' AND jsonb_array_length(a."TestResults") > 0 AND NOT EXISTS (
                        SELECT 1 FROM jsonb_array_elements(a."TestResults") r WHERE COALESCE(r->>'passed', 'false') <> 'true')),
                    "IsFirstAttemptCorrect" = CASE WHEN n.attempt_number = 1 THEN (jsonb_typeof(a."TestResults") = 'array' AND jsonb_array_length(a."TestResults") > 0 AND NOT EXISTS (
                        SELECT 1 FROM jsonb_array_elements(a."TestResults") r WHERE COALESCE(r->>'passed', 'false') <> 'true')) ELSE NULL END,
                    "ErrorType" = 'Unknown', "LearningCategory" = 'Unknown', "TaxonomyVersion" = 1
                FROM numbered n
                JOIN public."PracticeTaskVersion" v ON v."TaskId" = n."TaskId" AND v."VersionNumber" = 1
                WHERE a."AttemptId" = n."AttemptId";
                """);

            migrationBuilder.AlterColumn<int>(
                name: "TaskVersionId",
                schema: "public",
                table: "PracticeAttempt",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAttempt_PlayerId_TaskId_AttemptNumber",
                schema: "public",
                table: "PracticeAttempt",
                columns: new[] { "PlayerId", "TaskId", "AttemptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAttempt_SessionId_PlayerId",
                schema: "public",
                table: "PracticeAttempt",
                columns: new[] { "SessionId", "PlayerId" });

            migrationBuilder.CreateIndex(
                name: "IX_PracticeAttempt_TaskVersionId",
                schema: "public",
                table: "PracticeAttempt",
                column: "TaskVersionId");

            migrationBuilder.AddCheckConstraint(
                name: "CHK_PracticeAttempt_TaxonomyVersion",
                schema: "public",
                table: "PracticeAttempt",
                sql: "\"TaxonomyVersion\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentEvent_EventKey",
                schema: "public",
                table: "AssessmentEvent",
                column: "EventKey",
                unique: true,
                filter: "\"EventKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentEvent_SessionId_PlayerId",
                schema: "public",
                table: "AssessmentEvent",
                columns: new[] { "SessionId", "PlayerId" });

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentOutboxMessage_Status_NextAttemptAt_CreatedAt",
                schema: "public",
                table: "AssessmentOutboxMessage",
                columns: new[] { "Status", "NextAttemptAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerSessions_PlayerId",
                schema: "public",
                table: "PlayerSessions",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerSessions_ShiftId",
                schema: "public",
                table: "PlayerSessions",
                column: "ShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_PracticeTaskVersion_TaskId_VersionNumber",
                schema: "public",
                table: "PracticeTaskVersion",
                columns: new[] { "TaskId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskTransitionEvent_FromTaskId",
                schema: "public",
                table: "TaskTransitionEvent",
                column: "FromTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskTransitionEvent_PlayerId_SessionId_RecordedAt",
                schema: "public",
                table: "TaskTransitionEvent",
                columns: new[] { "PlayerId", "SessionId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskTransitionEvent_SessionId_PlayerId",
                schema: "public",
                table: "TaskTransitionEvent",
                columns: new[] { "SessionId", "PlayerId" });

            migrationBuilder.CreateIndex(
                name: "IX_TaskTransitionEvent_ToTaskId",
                schema: "public",
                table: "TaskTransitionEvent",
                column: "ToTaskId");

            migrationBuilder.AddForeignKey(
                name: "FK_AssessmentEvent_PlayerSessions_SessionId_PlayerId",
                schema: "public",
                table: "AssessmentEvent",
                columns: new[] { "SessionId", "PlayerId" },
                principalSchema: "public",
                principalTable: "PlayerSessions",
                principalColumns: new[] { "Id", "PlayerId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PracticeAttempt_PlayerSessions_SessionId_PlayerId",
                schema: "public",
                table: "PracticeAttempt",
                columns: new[] { "SessionId", "PlayerId" },
                principalSchema: "public",
                principalTable: "PlayerSessions",
                principalColumns: new[] { "Id", "PlayerId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PracticeAttempt_PracticeTaskVersion_TaskVersionId",
                schema: "public",
                table: "PracticeAttempt",
                column: "TaskVersionId",
                principalSchema: "public",
                principalTable: "PracticeTaskVersion",
                principalColumn: "TaskVersionId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AssessmentEvent_PlayerSessions_SessionId_PlayerId",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropForeignKey(
                name: "FK_PracticeAttempt_PlayerSessions_SessionId_PlayerId",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropForeignKey(
                name: "FK_PracticeAttempt_PracticeTaskVersion_TaskVersionId",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropTable(
                name: "AssessmentOutboxMessage",
                schema: "public");

            migrationBuilder.DropTable(
                name: "PracticeTaskVersion",
                schema: "public");

            migrationBuilder.DropTable(
                name: "TaskTransitionEvent",
                schema: "public");

            migrationBuilder.DropTable(
                name: "PlayerSessions",
                schema: "public");

            migrationBuilder.DropIndex(
                name: "IX_PracticeAttempt_PlayerId_TaskId_AttemptNumber",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropIndex(
                name: "IX_PracticeAttempt_SessionId_PlayerId",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropIndex(
                name: "IX_PracticeAttempt_TaskVersionId",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropCheckConstraint(
                name: "CHK_PracticeAttempt_TaxonomyVersion",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentEvent_EventKey",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropIndex(
                name: "IX_AssessmentEvent_SessionId_PlayerId",
                schema: "public",
                table: "AssessmentEvent");

            migrationBuilder.DropColumn(
                name: "AttemptNumber",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "ErrorType",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "IsCorrect",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "IsFirstAttemptCorrect",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "LearningCategory",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "SessionId",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "TaskVersionId",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "TaxonomyVersion",
                schema: "public",
                table: "PracticeAttempt");

            migrationBuilder.DropColumn(
                name: "EventKey",
                schema: "public",
                table: "AssessmentEvent");
        }
    }
}
