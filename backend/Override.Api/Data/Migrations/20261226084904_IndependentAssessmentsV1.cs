using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Override.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class IndependentAssessmentsV1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "independent_assessments",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    SubjectNameNormalized = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    SuggestedTopic = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Difficulty = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "intermediate"),
                    EstimatedMinutes = table.Column<int>(type: "integer", nullable: true),
                    PassingPercentage = table.Column<int>(type: "integer", nullable: true),
                    Instructions = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SchemaVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "1.0"),
                    QuestionCount = table.Column<int>(type: "integer", nullable: false),
                    TotalMarks = table.Column<double>(type: "double precision", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CurrentVersion = table.Column<int>(type: "integer", nullable: false),
                    IsRemoved = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    RemovedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_independent_assessments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_independent_assessments_user_profiles_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "independent_assessment_versions",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssessmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    QuestionsJson = table.Column<string>(type: "jsonb", nullable: false),
                    AnswerKeysJson = table.Column<string>(type: "jsonb", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_independent_assessment_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_independent_assessment_versions_independent_assessments_Ass~",
                        column: x => x.AssessmentId,
                        principalSchema: "override",
                        principalTable: "independent_assessments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "independent_assessment_attempts",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssessmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssessmentVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptNumber = table.Column<int>(type: "integer", nullable: false),
                    SubjectName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    SubjectNameNormalized = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    AssessmentTitle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Difficulty = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PassingPercentage = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "InProgress"),
                    ScoringMethod = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Automatic"),
                    CurrentQuestionIndex = table.Column<int>(type: "integer", nullable: false),
                    ElapsedSeconds = table.Column<int>(type: "integer", nullable: false),
                    AnswersJson = table.Column<string>(type: "jsonb", nullable: false),
                    FlaggedQuestionIdsJson = table.Column<string>(type: "jsonb", nullable: false),
                    SelfEvaluationsJson = table.Column<string>(type: "jsonb", nullable: false),
                    ResultSnapshotJson = table.Column<string>(type: "jsonb", nullable: true),
                    TotalQuestions = table.Column<int>(type: "integer", nullable: false),
                    AnsweredCount = table.Column<int>(type: "integer", nullable: false),
                    CorrectCount = table.Column<int>(type: "integer", nullable: false),
                    PartiallyCorrectCount = table.Column<int>(type: "integer", nullable: false),
                    IncorrectCount = table.Column<int>(type: "integer", nullable: false),
                    UnansweredCount = table.Column<int>(type: "integer", nullable: false),
                    EarnedMarks = table.Column<double>(type: "double precision", nullable: false),
                    TotalMarks = table.Column<double>(type: "double precision", nullable: false),
                    ScorePercent = table.Column<double>(type: "double precision", nullable: false),
                    Passed = table.Column<bool>(type: "boolean", nullable: true),
                    ConcurrencyVersion = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    StartedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSavedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_independent_assessment_attempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_independent_assessment_attempts_independent_assessment_vers~",
                        column: x => x.AssessmentVersionId,
                        principalSchema: "override",
                        principalTable: "independent_assessment_versions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_independent_assessment_attempts_independent_assessments_Ass~",
                        column: x => x.AssessmentId,
                        principalSchema: "override",
                        principalTable: "independent_assessments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_independent_assessment_attempts_user_profiles_UserId",
                        column: x => x.UserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessment_attempts_AssessmentId",
                schema: "override",
                table: "independent_assessment_attempts",
                column: "AssessmentId");

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessment_attempts_AssessmentVersionId",
                schema: "override",
                table: "independent_assessment_attempts",
                column: "AssessmentVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessment_attempts_UserId_AssessmentId_Attempt~",
                schema: "override",
                table: "independent_assessment_attempts",
                columns: new[] { "UserId", "AssessmentId", "AttemptNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessment_attempts_UserId_CompletedAtUtc",
                schema: "override",
                table: "independent_assessment_attempts",
                columns: new[] { "UserId", "CompletedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessment_attempts_UserId_Status",
                schema: "override",
                table: "independent_assessment_attempts",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessment_attempts_UserId_SubjectNameNormalized",
                schema: "override",
                table: "independent_assessment_attempts",
                columns: new[] { "UserId", "SubjectNameNormalized" });

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessment_versions_AssessmentId_Version",
                schema: "override",
                table: "independent_assessment_versions",
                columns: new[] { "AssessmentId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessments_OwnerUserId_Category",
                schema: "override",
                table: "independent_assessments",
                columns: new[] { "OwnerUserId", "Category" });

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessments_OwnerUserId_IsRemoved_CreatedAtUtc",
                schema: "override",
                table: "independent_assessments",
                columns: new[] { "OwnerUserId", "IsRemoved", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_independent_assessments_OwnerUserId_SubjectNameNormalized",
                schema: "override",
                table: "independent_assessments",
                columns: new[] { "OwnerUserId", "SubjectNameNormalized" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "independent_assessment_attempts",
                schema: "override");

            migrationBuilder.DropTable(
                name: "independent_assessment_versions",
                schema: "override");

            migrationBuilder.DropTable(
                name: "independent_assessments",
                schema: "override");
        }
    }
}
