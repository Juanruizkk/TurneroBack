using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TurneroApp.Domain.Entities;

namespace TurneroApp.Infrastructure.Data.Configurations;

public class ClaveIntegracionConfiguration : IEntityTypeConfiguration<ClaveIntegracion>
{
    public void Configure(EntityTypeBuilder<ClaveIntegracion> builder)
    {
        builder.ToTable("clave_integracion");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Proveedor).IsRequired().HasMaxLength(30);
        builder.Property(e => e.ClaveHash).IsRequired().HasMaxLength(64);
        builder.Property(e => e.Ultimos4).IsRequired().HasMaxLength(4);
        builder.Property(e => e.FechaCreacionUtc).HasColumnType("timestamptz").IsRequired();
        builder.Property(e => e.UltimoUsoUtc).HasColumnType("timestamptz");
        builder.Property(e => e.RevocadaUtc).HasColumnType("timestamptz");

        builder.HasOne(e => e.Sucursal).WithMany().HasForeignKey(e => e.SucursalId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(e => e.ClaveHash).IsUnique();
        // Una sola clave activa por sucursal y proveedor
        builder.HasIndex(e => new { e.SucursalId, e.Proveedor })
            .IsUnique()
            .HasFilter("\"RevocadaUtc\" IS NULL");
    }
}
