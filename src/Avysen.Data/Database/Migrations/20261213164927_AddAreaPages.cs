using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avysen.Data.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddAreaPages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AreaPages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    AreaId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<long>(type: "INTEGER", nullable: false),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false),
                    IsArchived = table.Column<bool>(type: "INTEGER", nullable: false),
                    DeletedAt = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AreaPages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AreaPages_Areas_AreaId",
                        column: x => x.AreaId,
                        principalTable: "Areas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AreaPages_Pages_PageId",
                        column: x => x.PageId,
                        principalTable: "Pages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AreaPages_AreaId_PageId",
                table: "AreaPages",
                columns: new[] { "AreaId", "PageId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AreaPages_PageId",
                table: "AreaPages",
                column: "PageId");

            // Each page's Area becomes an entry (decision 0026). A page whose parent was in the same Area comes into it
            // through its parent; any other page with an Area is added to it. Archived and deleted pages and Areas move
            // the same way, so restoring them finds their pages as they were. Each entry's ID is a UUID v7 made from the
            // time of migrating and random bits, and its created and updated times are that time.
            migrationBuilder.Sql("""
                INSERT INTO "AreaPages" ("Id", "AreaId", "PageId", "Kind", "CreatedAt", "UpdatedAt", "Revision", "IsArchived", "DeletedAt")
                SELECT
                    printf('%08X-%04X-%04X-%04X-%012X',
                        "Now"."Milliseconds" >> 16, "Now"."Milliseconds" & 65535,
                        28672 | (random() & 4095), 32768 | (random() & 16383), random() & 281474976710655),
                    "Page"."AreaId", "Page"."Id", 0, "Now"."Ticks", "Now"."Ticks", 1, 0, NULL
                FROM "Pages" AS "Page"
                LEFT JOIN "Pages" AS "Parent" ON "Parent"."Id" = "Page"."ParentId"
                CROSS JOIN (
                    -- Milliseconds since 1970 for the ID, and the same instant in ticks since 0001 for the times (decision 0008).
                    SELECT "Milliseconds", ("Milliseconds" + 62135596800000) * 10000 AS "Ticks"
                    FROM (SELECT CAST(round((julianday('now') - 2440587.5) * 86400000) AS INTEGER) AS "Milliseconds")
                ) AS "Now"
                WHERE "Page"."AreaId" IS NOT NULL AND ("Parent"."Id" IS NULL OR "Parent"."AreaId" IS NOT "Page"."AreaId");
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Pages_Areas_AreaId",
                table: "Pages");

            migrationBuilder.DropIndex(
                name: "IX_Pages_AreaId",
                table: "Pages");

            migrationBuilder.DropColumn(
                name: "AreaId",
                table: "Pages");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AreaId",
                table: "Pages",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Pages_AreaId",
                table: "Pages",
                column: "AreaId");

            migrationBuilder.AddForeignKey(
                name: "FK_Pages_Areas_AreaId",
                table: "Pages",
                column: "AreaId",
                principalTable: "Areas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // A page takes back an Area it was added to. Pages that came into one through a page above them take none.
            migrationBuilder.Sql("""
                UPDATE "Pages" SET "AreaId" = (
                    SELECT min("AreaId") FROM "AreaPages" WHERE "AreaPages"."PageId" = "Pages"."Id" AND "AreaPages"."Kind" = 0);
                """);

            migrationBuilder.DropTable(
                name: "AreaPages");
        }
    }
}
