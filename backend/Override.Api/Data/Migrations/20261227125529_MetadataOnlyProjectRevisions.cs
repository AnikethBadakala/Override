using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Override.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class MetadataOnlyProjectRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PayloadPurged",
                schema: "override",
                table: "project_revisions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PayloadPurgedAtUtc",
                schema: "override",
                table: "project_revisions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PayloadPurged",
                schema: "override",
                table: "project_revisions");

            migrationBuilder.DropColumn(
                name: "PayloadPurgedAtUtc",
                schema: "override",
                table: "project_revisions");
        }
    }
}
