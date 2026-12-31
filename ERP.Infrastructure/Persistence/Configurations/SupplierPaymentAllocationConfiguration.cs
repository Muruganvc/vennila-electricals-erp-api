namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class SupplierPaymentAllocationConfiguration : IEntityTypeConfiguration<SupplierPaymentAllocation>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="SupplierPaymentAllocation"/> entity.</summary>
    public void Configure(EntityTypeBuilder<SupplierPaymentAllocation> builder)
    {
        builder.ToTable("supplier_payment_allocations");
        builder.HasKey(x => new { x.SupplierPaymentId, x.PurchaseInvoiceId });
    }
}
