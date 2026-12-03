using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bagdar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LeadSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "post_id",
                table: "leads",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "source_set_manually",
                table: "leads",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "ix_leads_post_id",
                table: "leads",
                column: "post_id");

            migrationBuilder.AddForeignKey(
                name: "fk_leads_posts_post_id",
                table: "leads",
                column: "post_id",
                principalTable: "posts",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_leads_posts_post_id",
                table: "leads");

            migrationBuilder.DropIndex(
                name: "ix_leads_post_id",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "post_id",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "source_set_manually",
                table: "leads");
        }
    }
}
