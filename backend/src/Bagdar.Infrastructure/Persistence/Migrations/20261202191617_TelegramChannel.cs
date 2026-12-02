using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Bagdar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TelegramChannel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "telegram_id",
                table: "customers",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "telegram_username",
                table: "customers",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "encrypted_token",
                table: "channel_accounts",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "webhook_secret_hash",
                table: "channel_accounts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "data_protection_keys",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    friendly_name = table.Column<string>(type: "text", nullable: true),
                    xml = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_data_protection_keys", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_customers_business_id_telegram_id",
                table: "customers",
                columns: new[] { "business_id", "telegram_id" },
                unique: true,
                filter: "telegram_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_channel_accounts_webhook_secret_hash",
                table: "channel_accounts",
                column: "webhook_secret_hash",
                unique: true,
                filter: "webhook_secret_hash IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "data_protection_keys");

            migrationBuilder.DropIndex(
                name: "ix_customers_business_id_telegram_id",
                table: "customers");

            migrationBuilder.DropIndex(
                name: "ix_channel_accounts_webhook_secret_hash",
                table: "channel_accounts");

            migrationBuilder.DropColumn(
                name: "telegram_id",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "telegram_username",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "encrypted_token",
                table: "channel_accounts");

            migrationBuilder.DropColumn(
                name: "webhook_secret_hash",
                table: "channel_accounts");
        }
    }
}
