namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class PurchaseInvoiceLineConfiguration : IEntityTypeConfiguration<PurchaseInvoiceLine>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="PurchaseInvoiceLine"/> entity.</summary>
    public void Configure(EntityTypeBuilder<PurchaseInvoiceLine> builder)
    {
        builder.ToTable("purchase_invoice_lines");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
    }
}
