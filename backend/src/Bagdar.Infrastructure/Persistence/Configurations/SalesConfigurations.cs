using Bagdar.Domain.Businesses;
using Bagdar.Domain.Sales;
using Bagdar.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bagdar.Infrastructure.Persistence.Configurations;

internal sealed class SalesDatasetConfiguration : IEntityTypeConfiguration<SalesDataset>
{
    public void Configure(EntityTypeBuilder<SalesDataset> builder)
    {
        builder.ToTable("datasets", t =>
        {
            t.HasCheckConstraint("ck_datasets_row_count", "row_count >= 0");
            t.HasCheckConstraint("ck_datasets_skipped_count", "skipped_count >= 0");
        });
        builder.Property(d => d.FileName).HasMaxLength(255);
        builder.Property(d => d.ColumnsJson).HasColumnName("columns").HasColumnType("jsonb");
        builder.HasIndex(d => new { d.BusinessId, d.CreatedAt });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(d => d.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SaleRecordConfiguration : IEntityTypeConfiguration<SaleRecord>
{
    public void Configure(EntityTypeBuilder<SaleRecord> builder)
    {
        builder.ToTable("sale_records", t =>
        {
            t.HasCheckConstraint("ck_sale_records_amount", "amount >= 0");
            t.HasCheckConstraint("ck_sale_records_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_sale_records_cost", "cost IS NULL OR cost >= 0");
        });
        builder.Property(s => s.OrderKey).HasMaxLength(300);
        builder.Property(s => s.OrderNumber).HasMaxLength(100);
        builder.Property(s => s.Customer).HasMaxLength(200);
        builder.Property(s => s.CustomerKey).HasMaxLength(200);
        builder.Property(s => s.ProductName).HasMaxLength(200);
        builder.Property(s => s.Variant).HasMaxLength(200);
        builder.Property(s => s.Channel).HasMaxLength(100);
        builder.Property(s => s.Quantity).HasPrecision(12, 3);

        builder.HasIndex(s => new { s.BusinessId, s.SoldOn });
        builder.HasIndex(s => s.DatasetId);
        builder.HasOne<SalesDataset>().WithMany().HasForeignKey(s => s.DatasetId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(s => s.ProductId).OnDelete(DeleteBehavior.SetNull);
    }
}
