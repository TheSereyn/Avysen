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

            // Each page's Area becomes entries that keep it in exactly that Area and no other (decision 0026). A page
            // whose parent had the same Area, or none like its parent, needs no entry: it comes through its parent as
            // before. Any other page is added to its own Area, if it has one, and hidden in its parent's, if that has
            // one. Archived and deleted pages and Areas move the same way, so restoring them finds their pages as they
            // were. Each entry's ID is a UUID v7 made from the time of migrating and random bits, and its created and
            // updated times are that time.
            migrationBuilder.Sql("""
                WITH "Now" AS (
                    -- Milliseconds since 1970 for the ID, and the same instant in ticks since 0001 for the times (decision 0008).
                    SELECT "Milliseconds", ("Milliseconds" + 62135596800000) * 10000 AS "Ticks"
                    FROM (SELECT CAST(round((julianday('now') - 2440587.5) * 86400000) AS INTEGER) AS "Milliseconds")
                ),
                "Moved" AS (
                    SELECT "Page"."AreaId" AS "AreaId", "Page"."Id" AS "PageId", 0 AS "Kind"
                    FROM "Pages" AS "Page" LEFT JOIN "Pages" AS "Parent" ON "Parent"."Id" = "Page"."ParentId"
                    WHERE "Page"."AreaId" IS NOT NULL AND "Parent"."AreaId" IS NOT "Page"."AreaId"
                    UNION ALL
                    SELECT "Parent"."AreaId", "Page"."Id", 1
                    FROM "Pages" AS "Page" JOIN "Pages" AS "Parent" ON "Parent"."Id" = "Page"."ParentId"
                    WHERE "Parent"."AreaId" IS NOT NULL AND "Parent"."AreaId" IS NOT "Page"."AreaId"
                )
                INSERT INTO "AreaPages" ("Id", "AreaId", "PageId", "Kind", "CreatedAt", "UpdatedAt", "Revision", "IsArchived", "DeletedAt")
                SELECT
                    printf('%08X-%04X-%04X-%04X-%012X',
                        "Now"."Milliseconds" >> 16, "Now"."Milliseconds" & 65535,
                        28672 | (random() & 4095), 32768 | (random() & 16383), random() & 281474976710655),
                    "Moved"."AreaId", "Moved"."PageId", "Moved"."Kind", "Now"."Ticks", "Now"."Ticks", 1, 0, NULL
                FROM "Moved" CROSS JOIN "Now";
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
