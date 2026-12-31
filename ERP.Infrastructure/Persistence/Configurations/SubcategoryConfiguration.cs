namespace ERP.Infrastructure.Persistence.Configurations;

public sealed class SubcategoryConfiguration : IEntityTypeConfiguration<Subcategory>
{
    /// <summary>Configures EF Core persistence mapping for the <see cref="Subcategory"/> entity.</summary>
    public void Configure(EntityTypeBuilder<Subcategory> builder)
    {
        builder.ToTable("subcategories");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
    }
}
