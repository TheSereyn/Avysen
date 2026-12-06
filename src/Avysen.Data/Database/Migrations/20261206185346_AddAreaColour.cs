using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avysen.Data.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddAreaColour : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Colour",
                table: "Areas",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            // Existing areas take the eight colours in turn, oldest first. Those in use go before archived and
            // deleted ones, so that they differ as far as possible.
            migrationBuilder.Sql("""
                UPDATE "Areas" SET "Colour" = "Turns"."Colour"
                FROM (
                    SELECT "Id", (ROW_NUMBER() OVER (ORDER BY "IsArchived" OR "DeletedAt" IS NOT NULL, "CreatedAt", "Id") - 1) % 8 AS "Colour"
                    FROM "Areas"
                ) AS "Turns"
                WHERE "Turns"."Id" = "Areas"."Id";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Colour",
                table: "Areas");
        }
    }
}
