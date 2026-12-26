using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Override.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PromptsAndReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reference_categories",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Slug = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reference_categories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "reference_documents",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Slug = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    TagsJson = table.Column<string>(type: "jsonb", nullable: false, defaultValue: "[]"),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Draft"),
                    MarkdownContent = table.Column<string>(type: "text", nullable: false),
                    ContentLengthBytes = table.Column<int>(type: "integer", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceFileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    UploadedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reference_documents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_reference_documents_reference_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "override",
                        principalTable: "reference_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_reference_documents_user_profiles_PublishedByUserId",
                        column: x => x.PublishedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_reference_documents_user_profiles_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_reference_documents_user_profiles_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "assessment_prompt_revisions",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionNumber = table.Column<int>(type: "integer", nullable: false),
                    TemplateContent = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, defaultValue: "Draft"),
                    ChangeSummary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assessment_prompt_revisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_assessment_prompt_revisions_user_profiles_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_assessment_prompt_revisions_user_profiles_PublishedByUserId",
                        column: x => x.PublishedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "assessment_prompt_templates",
                schema: "override",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActiveRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_assessment_prompt_templates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_assessment_prompt_templates_assessment_prompt_revisions_Act~",
                        column: x => x.ActiveRevisionId,
                        principalSchema: "override",
                        principalTable: "assessment_prompt_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_assessment_prompt_templates_user_profiles_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalSchema: "override",
                        principalTable: "user_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_assessment_prompt_revisions_CreatedByUserId",
                schema: "override",
                table: "assessment_prompt_revisions",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_assessment_prompt_revisions_PublishedByUserId",
                schema: "override",
                table: "assessment_prompt_revisions",
                column: "PublishedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_assessment_prompt_revisions_TemplateId_RevisionNumber",
                schema: "override",
                table: "assessment_prompt_revisions",
                columns: new[] { "TemplateId", "RevisionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assessment_prompt_revisions_TemplateId_Status",
                schema: "override",
                table: "assessment_prompt_revisions",
                columns: new[] { "TemplateId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_assessment_prompt_templates_ActiveRevisionId",
                schema: "override",
                table: "assessment_prompt_templates",
                column: "ActiveRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_assessment_prompt_templates_Category",
                schema: "override",
                table: "assessment_prompt_templates",
                column: "Category",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assessment_prompt_templates_IsActive",
                schema: "override",
                table: "assessment_prompt_templates",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_assessment_prompt_templates_UpdatedByUserId",
                schema: "override",
                table: "assessment_prompt_templates",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_reference_categories_DisplayOrder",
                schema: "override",
                table: "reference_categories",
                column: "DisplayOrder");

            migrationBuilder.CreateIndex(
                name: "IX_reference_categories_Slug",
                schema: "override",
                table: "reference_categories",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reference_documents_CategoryId",
                schema: "override",
                table: "reference_documents",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_reference_documents_PublishedByUserId",
                schema: "override",
                table: "reference_documents",
                column: "PublishedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_reference_documents_Status",
                schema: "override",
                table: "reference_documents",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_reference_documents_Status_UpdatedAtUtc",
                schema: "override",
                table: "reference_documents",
                columns: new[] { "Status", "UpdatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_reference_documents_Title",
                schema: "override",
                table: "reference_documents",
                column: "Title");

            migrationBuilder.CreateIndex(
                name: "IX_reference_documents_UpdatedByUserId",
                schema: "override",
                table: "reference_documents",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_reference_documents_UploadedByUserId",
                schema: "override",
                table: "reference_documents",
                column: "UploadedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_assessment_prompt_revisions_assessment_prompt_templates_Tem~",
                schema: "override",
                table: "assessment_prompt_revisions",
                column: "TemplateId",
                principalSchema: "override",
                principalTable: "assessment_prompt_templates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_assessment_prompt_revisions_assessment_prompt_templates_Tem~",
                schema: "override",
                table: "assessment_prompt_revisions");

            migrationBuilder.DropTable(
                name: "reference_documents",
                schema: "override");

            migrationBuilder.DropTable(
                name: "reference_categories",
                schema: "override");

            migrationBuilder.DropTable(
                name: "assessment_prompt_templates",
                schema: "override");

            migrationBuilder.DropTable(
                name: "assessment_prompt_revisions",
                schema: "override");
        }
    }
}
