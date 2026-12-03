using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bagdar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SellerHandoffHints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "handed_off_at",
                table: "conversations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "handoff_kind",
                table: "conversations",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "situation",
                table: "conversations",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "situation_product_id",
                table: "conversations",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "handed_off_at",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "handoff_kind",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "situation",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "situation_product_id",
                table: "conversations");
        }
    }
}
