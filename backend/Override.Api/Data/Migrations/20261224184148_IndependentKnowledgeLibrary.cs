using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Override.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class IndependentKnowledgeLibrary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CategoryId",
                schema: "override",
                table: "catalog_nodes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                schema: "override",
                table: "catalog_nodes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DisplayOrder",
                schema: "override",
                table: "catalog_nodes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsActiveLibrary",
                schema: "override",
                table: "catalog_nodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                schema: "override",
                table: "catalog_nodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsLegacy",
                schema: "override",
                table: "catalog_nodes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "TagsJson",
                schema: "override",
                table: "catalog_nodes",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_CategoryId",
                schema: "override",
                table: "catalog_nodes",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_DisplayOrder",
                schema: "override",
                table: "catalog_nodes",
                column: "DisplayOrder");

            migrationBuilder.CreateIndex(
                name: "IX_catalog_nodes_NodeType_IsActiveLibrary_IsArchived",
                schema: "override",
                table: "catalog_nodes",
                columns: new[] { "NodeType", "IsActiveLibrary", "IsArchived" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_catalog_nodes_CategoryId",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropIndex(
                name: "IX_catalog_nodes_DisplayOrder",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropIndex(
                name: "IX_catalog_nodes_NodeType_IsActiveLibrary_IsArchived",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "Description",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "DisplayOrder",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "IsActiveLibrary",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "IsLegacy",
                schema: "override",
                table: "catalog_nodes");

            migrationBuilder.DropColumn(
                name: "TagsJson",
                schema: "override",
                table: "catalog_nodes");
        }
    }
}
