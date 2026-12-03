using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bagdar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CrisisCenter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "incident_id",
                table: "action_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "template",
                table: "action_requests",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "incidents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    suggested_level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    suggested_level_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    level_approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    level_approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fault_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    what = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    when_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    where = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    who_affected = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    evidence = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    actions_taken = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    remedy = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    measures = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    contact = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    next_update_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    data_breach = table.Column<bool>(type: "boolean", nullable: false),
                    authority_notify_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    authority_notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    proposed_by_agent = table.Column<bool>(type: "boolean", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incidents", x => x.id);
                    table.ForeignKey(
                        name: "fk_incidents_businesses_business_id",
                        column: x => x.business_id,
                        principalTable: "businesses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "incident_steps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    responsible_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incident_steps", x => x.id);
                    table.ForeignKey(
                        name: "fk_incident_steps_businesses_business_id",
                        column: x => x.business_id,
                        principalTable: "businesses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_incident_steps_incidents_incident_id",
                        column: x => x.incident_id,
                        principalTable: "incidents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_action_requests_incident_id",
                table: "action_requests",
                column: "incident_id");

            migrationBuilder.CreateIndex(
                name: "ix_incident_steps_business_id",
                table: "incident_steps",
                column: "business_id");

            migrationBuilder.CreateIndex(
                name: "ix_incident_steps_incident_id_number",
                table: "incident_steps",
                columns: new[] { "incident_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_incidents_business_id",
                table: "incidents",
                column: "business_id");

            migrationBuilder.CreateIndex(
                name: "ix_incidents_business_id_status_created_at",
                table: "incidents",
                columns: new[] { "business_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_conversation_id",
                table: "incidents",
                column: "conversation_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incident_steps");

            migrationBuilder.DropTable(
                name: "incidents");

            migrationBuilder.DropIndex(
                name: "ix_action_requests_incident_id",
                table: "action_requests");

            migrationBuilder.DropColumn(
                name: "incident_id",
                table: "action_requests");

            migrationBuilder.DropColumn(
                name: "template",
                table: "action_requests");
        }
    }
}
