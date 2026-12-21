using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KENZ.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVirtualTryOn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'[Products]', N'ArOffsetX') IS NULL
                    ALTER TABLE [Products] ADD [ArOffsetX] real NOT NULL DEFAULT 0.0;
                IF COL_LENGTH(N'[Products]', N'ArOffsetY') IS NULL
                    ALTER TABLE [Products] ADD [ArOffsetY] real NOT NULL DEFAULT 0.0;
                IF COL_LENGTH(N'[Products]', N'ArOffsetZ') IS NULL
                    ALTER TABLE [Products] ADD [ArOffsetZ] real NOT NULL DEFAULT 0.0;
                IF COL_LENGTH(N'[Products]', N'ArRotationX') IS NULL
                    ALTER TABLE [Products] ADD [ArRotationX] real NOT NULL DEFAULT 0.0;
                IF COL_LENGTH(N'[Products]', N'ArRotationY') IS NULL
                    ALTER TABLE [Products] ADD [ArRotationY] real NOT NULL DEFAULT 0.0;
                IF COL_LENGTH(N'[Products]', N'ArRotationZ') IS NULL
                    ALTER TABLE [Products] ADD [ArRotationZ] real NOT NULL DEFAULT 0.0;
                IF COL_LENGTH(N'[Products]', N'ArScale') IS NULL
                    ALTER TABLE [Products] ADD [ArScale] real NOT NULL DEFAULT 1.0;
                IF COL_LENGTH(N'[Products]', N'Model3dUrl') IS NULL
                    ALTER TABLE [Products] ADD [Model3dUrl] nvarchar(500) NULL;
                IF COL_LENGTH(N'[Products]', N'TryOnType') IS NULL
                    ALTER TABLE [Products] ADD [TryOnType] nvarchar(50) NULL;
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArOffsetX",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ArOffsetY",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ArOffsetZ",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ArRotationX",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ArRotationY",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ArRotationZ",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ArScale",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "Model3dUrl",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "TryOnType",
                table: "Products");
        }
    }
}
