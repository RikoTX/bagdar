using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bagdar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlaybooksAndLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ai_spend_limit_monthly",
                table: "businesses");

            migrationBuilder.DropColumn(
                name: "messages_spend_limit_monthly",
                table: "businesses");

            migrationBuilder.AddColumn<int>(
                name: "ai_requests_limit_monthly",
                table: "businesses",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "limit_reached_notified_for",
                table: "businesses",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "paid_messages_limit_monthly",
                table: "businesses",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "playbooks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    items = table.Column<List<string>>(type: "text[]", nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    proposed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activated_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_playbooks", x => x.id);
                    table.ForeignKey(
                        name: "fk_playbooks_businesses_business_id",
                        column: x => x.business_id,
                        principalTable: "businesses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_playbooks_business_id",
                table: "playbooks",
                column: "business_id");

            migrationBuilder.CreateIndex(
                name: "ix_playbooks_business_id_type_version",
                table: "playbooks",
                columns: new[] { "business_id", "type", "version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "playbooks");

            migrationBuilder.DropColumn(
                name: "ai_requests_limit_monthly",
                table: "businesses");

            migrationBuilder.DropColumn(
                name: "limit_reached_notified_for",
                table: "businesses");

            migrationBuilder.DropColumn(
                name: "paid_messages_limit_monthly",
                table: "businesses");

            migrationBuilder.AddColumn<long>(
                name: "ai_spend_limit_monthly",
                table: "businesses",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "messages_spend_limit_monthly",
                table: "businesses",
                type: "bigint",
                nullable: true);
        }
    }
}
