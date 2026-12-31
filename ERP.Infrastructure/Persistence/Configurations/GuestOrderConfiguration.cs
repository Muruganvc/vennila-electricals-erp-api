namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class GuestOrderConfiguration : IEntityTypeConfiguration<GuestOrder>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="GuestOrder"/> entity.</summary>
    public void Configure(EntityTypeBuilder<GuestOrder> builder)
    {
        builder.ToTable("guest_orders");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
    }
}
