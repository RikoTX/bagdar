using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bagdar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AgentOff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "agent_off",
                table: "businesses",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "agent_off",
                table: "businesses");
        }
    }
}
