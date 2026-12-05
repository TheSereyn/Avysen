using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avysen.Data.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Position",
                table: "Tasks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            // Existing tasks keep their order: a new task's position is its creation time in UTC
            // ticks, which is also how CreatedAt is stored.
            migrationBuilder.Sql("UPDATE \"Tasks\" SET \"Position\" = \"CreatedAt\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Position",
                table: "Tasks");
        }
    }
}
