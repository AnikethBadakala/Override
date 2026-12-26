using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Override.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SimplifyReferencesAndMetadataOnlyLessons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_reference_documents_reference_categories_CategoryId",
                schema: "override",
                table: "reference_documents");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                schema: "override",
                table: "reference_documents",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Published",
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldDefaultValue: "Draft");

            migrationBuilder.AlterColumn<Guid>(
                name: "CategoryId",
                schema: "override",
                table: "reference_documents",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "ExternalUrl",
                schema: "override",
                table: "reference_documents",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceType",
                schema: "override",
                table: "reference_documents",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "markdown");

            migrationBuilder.AddColumn<bool>(
                name: "PayloadPurged",
                schema: "override",
                table: "lessons",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PayloadPurgedAtUtc",
                schema: "override",
                table: "lessons",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_reference_documents_ReferenceType",
                schema: "override",
                table: "reference_documents",
                column: "ReferenceType");

            migrationBuilder.AddForeignKey(
                name: "FK_reference_documents_reference_categories_CategoryId",
                schema: "override",
                table: "reference_documents",
                column: "CategoryId",
                principalSchema: "override",
                principalTable: "reference_categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_reference_documents_reference_categories_CategoryId",
                schema: "override",
                table: "reference_documents");

            migrationBuilder.DropIndex(
                name: "IX_reference_documents_ReferenceType",
                schema: "override",
                table: "reference_documents");

            migrationBuilder.DropColumn(
                name: "ExternalUrl",
                schema: "override",
                table: "reference_documents");

            migrationBuilder.DropColumn(
                name: "ReferenceType",
                schema: "override",
                table: "reference_documents");

            migrationBuilder.DropColumn(
                name: "PayloadPurged",
                schema: "override",
                table: "lessons");

            migrationBuilder.DropColumn(
                name: "PayloadPurgedAtUtc",
                schema: "override",
                table: "lessons");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                schema: "override",
                table: "reference_documents",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Draft",
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldDefaultValue: "Published");

            migrationBuilder.AlterColumn<Guid>(
                name: "CategoryId",
                schema: "override",
                table: "reference_documents",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_reference_documents_reference_categories_CategoryId",
                schema: "override",
                table: "reference_documents",
                column: "CategoryId",
                principalSchema: "override",
                principalTable: "reference_categories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
