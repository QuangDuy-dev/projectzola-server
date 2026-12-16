using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MySocialApp.Domain.Entities;

namespace MySocialApp.Infrastructure.Data.Configurations;

public class VoucherConfiguration : IEntityTypeConfiguration<Voucher>
{
    public void Configure(EntityTypeBuilder<Voucher> builder)
    {
        builder.HasKey(v => v.Id);

        builder.Property(v => v.Code)
            .IsRequired()
            .HasMaxLength(40);

        builder.HasIndex(v => v.Code)
            .IsUnique();

        builder.Property(v => v.Description)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(v => v.DiscountType)
            .IsRequired()
            .HasMaxLength(16);

        builder.Property(v => v.DiscountValue).HasPrecision(18, 2);
        builder.Property(v => v.MaxDiscountAmount).HasPrecision(18, 2);
        builder.Property(v => v.MinOrderAmount).HasPrecision(18, 2);
    }
}
