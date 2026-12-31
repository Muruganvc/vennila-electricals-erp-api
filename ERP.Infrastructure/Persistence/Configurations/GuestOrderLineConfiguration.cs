namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class GuestOrderLineConfiguration : IEntityTypeConfiguration<GuestOrderLine>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="GuestOrderLine"/> entity.</summary>
    public void Configure(EntityTypeBuilder<GuestOrderLine> builder)
    {
        builder.ToTable("guest_order_lines");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
    }
}
