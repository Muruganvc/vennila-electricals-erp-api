namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class CustomerPaymentAllocationConfiguration : IEntityTypeConfiguration<CustomerPaymentAllocation>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="CustomerPaymentAllocation"/> entity.</summary>
    public void Configure(EntityTypeBuilder<CustomerPaymentAllocation> builder)
    {
        builder.ToTable("customer_payment_allocations");
        builder.HasKey(x => new { x.CustomerPaymentId, x.SalesInvoiceId });
    }
}
