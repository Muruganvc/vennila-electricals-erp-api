namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class CompanyProfileConfiguration : IEntityTypeConfiguration<CompanyProfile>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="CompanyProfile"/> entity.</summary>
    public void Configure(EntityTypeBuilder<CompanyProfile> builder)
    {
        builder.ToTable("company_profiles");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.IsSingleton).HasColumnName("is_singleton").HasDefaultValue(true);
        builder.Property(x => x.LegalName).HasColumnName("legal_name").IsRequired().HasMaxLength(200);
        builder.Property(x => x.BusinessName).HasColumnName("business_name").HasMaxLength(200);
        builder.Property(x => x.Gstin).HasColumnName("gstin").HasMaxLength(15);
        builder.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(32);
        builder.Property(x => x.Email).HasColumnName("email").HasMaxLength(320);
        builder.Property(x => x.Address).HasColumnName("address").HasMaxLength(1000);
        builder.Property(x => x.InvoicePrefix).HasColumnName("invoice_prefix").HasMaxLength(20).HasDefaultValue("INV");
        builder.Property(x => x.ReceiptWidthMm).HasColumnName("receipt_width_mm").HasDefaultValue((short)80);
        builder.Property(x => x.CurrencyCode).HasColumnName("currency_code").HasColumnType("char(3)").HasDefaultValue("INR");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("CURRENT_TIMESTAMP");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.Version).HasColumnName("version").HasDefaultValue(1L).IsConcurrencyToken();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.ModifiedBy).HasColumnName("modified_by");

        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_company_profiles_created_by");
        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ModifiedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_company_profiles_modified_by");
    }
}
