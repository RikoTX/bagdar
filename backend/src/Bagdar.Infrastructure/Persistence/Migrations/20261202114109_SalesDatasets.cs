using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bagdar.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SalesDatasets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "datasets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    uploaded_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_count = table.Column<int>(type: "integer", nullable: false),
                    skipped_count = table.Column<int>(type: "integer", nullable: false),
                    period_start = table.Column<DateOnly>(type: "date", nullable: true),
                    period_end = table.Column<DateOnly>(type: "date", nullable: true),
                    columns = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_datasets", x => x.id);
                    table.CheckConstraint("ck_datasets_row_count", "row_count >= 0");
                    table.CheckConstraint("ck_datasets_skipped_count", "skipped_count >= 0");
                    table.ForeignKey(
                        name: "fk_datasets_businesses_business_id",
                        column: x => x.business_id,
                        principalTable: "businesses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_datasets_users_uploaded_by_user_id",
                        column: x => x.uploaded_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sale_records",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dataset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_number = table.Column<int>(type: "integer", nullable: false),
                    sold_on = table.Column<DateOnly>(type: "date", nullable: false),
                    order_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    order_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    customer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    customer_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    product_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    variant = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    cost = table.Column<long>(type: "bigint", nullable: true),
                    channel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    business_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sale_records", x => x.id);
                    table.CheckConstraint("ck_sale_records_amount", "amount >= 0");
                    table.CheckConstraint("ck_sale_records_cost", "cost IS NULL OR cost >= 0");
                    table.CheckConstraint("ck_sale_records_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_sale_records_businesses_business_id",
                        column: x => x.business_id,
                        principalTable: "businesses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_sale_records_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_sale_records_sales_datasets_dataset_id",
                        column: x => x.dataset_id,
                        principalTable: "datasets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_datasets_business_id",
                table: "datasets",
                column: "business_id");

            migrationBuilder.CreateIndex(
                name: "ix_datasets_business_id_created_at",
                table: "datasets",
                columns: new[] { "business_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_datasets_uploaded_by_user_id",
                table: "datasets",
                column: "uploaded_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_sale_records_business_id",
                table: "sale_records",
                column: "business_id");

            migrationBuilder.CreateIndex(
                name: "ix_sale_records_business_id_sold_on",
                table: "sale_records",
                columns: new[] { "business_id", "sold_on" });

            migrationBuilder.CreateIndex(
                name: "ix_sale_records_dataset_id",
                table: "sale_records",
                column: "dataset_id");

            migrationBuilder.CreateIndex(
                name: "ix_sale_records_product_id",
                table: "sale_records",
                column: "product_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sale_records");

            migrationBuilder.DropTable(
                name: "datasets");
        }
    }
}
