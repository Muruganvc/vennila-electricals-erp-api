using ERP.Application.Abstractions.Auditing;
using ERP.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Persistence;

public sealed class InventraDbContext(
    DbContextOptions<InventraDbContext> options,
    ICurrentUserService currentUser)
    : GenericDbContext<InventraDbContext>(options, currentUser)
{
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Subcategory> Subcategories => Set<Subcategory>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<BrandCategory> BrandCategories => Set<BrandCategory>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<TaxRate> TaxRates => Set<TaxRate>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<AttendanceSettings> AttendanceSettings => Set<AttendanceSettings>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<PermissionRequest> PermissionRequests => Set<PermissionRequest>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<StockLocation> StockLocations => Set<StockLocation>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();
    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();
    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines => Set<PurchaseInvoiceLine>();
    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();
    public DbSet<SalesInvoiceLine> SalesInvoiceLines => Set<SalesInvoiceLine>();
    public DbSet<GuestOrder> GuestOrders => Set<GuestOrder>();
    public DbSet<GuestOrderLine> GuestOrderLines => Set<GuestOrderLine>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<PurchaseReturnLine> PurchaseReturnLines => Set<PurchaseReturnLine>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<SalesReturnLine> SalesReturnLines => Set<SalesReturnLine>();
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<SupplierPaymentAllocation> SupplierPaymentAllocations => Set<SupplierPaymentAllocation>();
    public DbSet<CustomerPayment> CustomerPayments => Set<CustomerPayment>();
    public DbSet<CustomerPaymentAllocation> CustomerPaymentAllocations => Set<CustomerPaymentAllocation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<DatabaseBackupHistory> DatabaseBackupHistories => Set<DatabaseBackupHistory>();
    public DbSet<PasswordResetRequest> PasswordResetRequests => Set<PasswordResetRequest>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InvoiceNumberSequence> InvoiceNumberSequences => Set<InvoiceNumberSequence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<BrandCategory>()
            .ToTable("brand_categories")
            .HasKey(x => new { x.BrandId, x.CategoryId });
        ConfigureForeignKeys(modelBuilder);
        ConfigureConventions(modelBuilder);
        ConfigureStringLengths(modelBuilder);
        ConfigureIndexes(modelBuilder);
        ConfigureChecks(modelBuilder);
    }

    private static void ConfigureForeignKeys(ModelBuilder modelBuilder)
    {
        var targets = new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["CreatedBy"] = typeof(AppUser), ["ModifiedBy"] = typeof(AppUser), ["UserId"] = typeof(AppUser),
            ["RoleId"] = typeof(Role), ["PermissionId"] = typeof(Permission), ["ReplacedByTokenId"] = typeof(RefreshToken),
            ["CategoryId"] = typeof(Category), ["SubcategoryId"] = typeof(Subcategory), ["BrandId"] = typeof(Brand),
            ["UnitId"] = typeof(Unit), ["TaxRateId"] = typeof(TaxRate), ["ProductId"] = typeof(Product),
            ["ProductImageId"] = typeof(ProductImage), ["StockLocationId"] = typeof(StockLocation),
            ["FromLocationId"] = typeof(StockLocation), ["ToLocationId"] = typeof(StockLocation),
            ["StockTransferId"] = typeof(StockTransfer), ["SupplierId"] = typeof(Supplier),
            ["CustomerId"] = typeof(Customer), ["ReviewedBy"] = typeof(AppUser),
            ["PurchaseInvoiceId"] = typeof(PurchaseInvoice),
            ["EmployeeId"] = typeof(Employee), ["LeaveTypeId"] = typeof(LeaveType),
            ["PurchaseInvoiceLineId"] = typeof(PurchaseInvoiceLine), ["SalesInvoiceId"] = typeof(SalesInvoice),
            ["SalesInvoiceLineId"] = typeof(SalesInvoiceLine), ["GuestOrderId"] = typeof(GuestOrder),
            ["PurchaseReturnId"] = typeof(PurchaseReturn),
            ["SalesReturnId"] = typeof(SalesReturn), ["SupplierPaymentId"] = typeof(SupplierPayment),
            ["CustomerPaymentId"] = typeof(CustomerPayment)
        };

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToArray())
        {
            var builder = modelBuilder.Entity(entityType.ClrType);
            foreach (var property in entityType.GetProperties().ToArray())
            {
                if (targets.TryGetValue(property.Name, out var principalType))
                {
                    builder.HasOne(principalType, null)
                        .WithMany()
                        .HasForeignKey(property.Name)
                        .OnDelete(DeleteBehavior.Restrict);
                }
            }
        }
    }

    private static void ConfigureConventions(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToArray())
        {
            var builder = modelBuilder.Entity(entityType.ClrType);
            foreach (var property in entityType.GetProperties().ToArray())
            {
                property.SetColumnName(ToSnakeCase(property.Name));
                if (property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?))
                {
                    var precision = property.Name.Contains("Percentage", StringComparison.OrdinalIgnoreCase)
                        ? (Precision: 5, Scale: 2)
                        : (Precision: 19, Scale: 4);
                    builder.Property(property.Name).HasPrecision(precision.Precision, precision.Scale);
                }

                if (property.Name == "Id" && property.ClrType == typeof(long))
                    builder.Property(property.Name).ValueGeneratedOnAdd();
                if (property.Name is "CreatedAt" or "AssignedAt" or "OccurredAt")
                    builder.Property(property.Name).HasDefaultValueSql("now()");
                if (property.Name == "UpdatedAt" && !property.IsNullable)
                    builder.Property(property.Name).HasDefaultValueSql("now()");
                if (property.Name == "Version")
                    builder.Property(property.Name).HasDefaultValue(1L).IsConcurrencyToken();
                if (property.Name == "IsActive")
                    builder.Property(property.Name).HasDefaultValue(true);
                if (property.Name == "MustChangePassword")
                    builder.Property(property.Name).HasDefaultValue(false);
            }
        }

        modelBuilder.Entity<AuditLog>().Property(x => x.Id).UseIdentityAlwaysColumn();
        modelBuilder.Entity<DatabaseBackupHistory>().Property(x => x.Id).UseIdentityAlwaysColumn();
        modelBuilder.Entity<PasswordResetRequest>().Property(x => x.Id).UseIdentityAlwaysColumn();
        modelBuilder.Entity<CompanyProfile>().Property(x => x.IsSingleton).HasDefaultValue(true);
        modelBuilder.Entity<CompanyProfile>().Property(x => x.InvoicePrefix).HasDefaultValue("INV");
        modelBuilder.Entity<CompanyProfile>().Property(x => x.ReceiptWidthMm).HasDefaultValue((short)80);
        modelBuilder.Entity<CompanyProfile>().Property(x => x.CurrencyCode).HasDefaultValue("INR").IsFixedLength();
        modelBuilder.Entity<Role>().Property(x => x.RoleLevel).HasDefaultValue((short)10);
        modelBuilder.Entity<Role>().Property(x => x.IsSystem).HasDefaultValue(false);
        modelBuilder.Entity<Product>().Property(x => x.GstPercentage).HasDefaultValue(0m);
        modelBuilder.Entity<Product>().Property(x => x.OpeningStock).HasDefaultValue(0m);
        modelBuilder.Entity<Product>().Property(x => x.MinimumStock).HasDefaultValue(0m);
        modelBuilder.Entity<StockBalance>().Property(x => x.Quantity).HasDefaultValue(0m);
        modelBuilder.Entity<StockTransfer>().Property(x => x.Status).HasDefaultValue("Posted");
        modelBuilder.Entity<PurchaseInvoice>().Property(x => x.Status).HasDefaultValue("Posted");
        modelBuilder.Entity<SalesInvoice>().Property(x => x.Status).HasDefaultValue("Posted");
        modelBuilder.Entity<PurchaseInvoice>().Property(x => x.DiscountAmount).HasDefaultValue(0m);
        modelBuilder.Entity<PurchaseInvoice>().Property(x => x.TaxAmount).HasDefaultValue(0m);
        modelBuilder.Entity<SalesInvoice>().Property(x => x.DiscountAmount).HasDefaultValue(0m);
        modelBuilder.Entity<SalesInvoice>().Property(x => x.TaxAmount).HasDefaultValue(0m);
        modelBuilder.Entity<PurchaseInvoiceLine>().Property(x => x.DiscountPercentage).HasDefaultValue(0m);
        modelBuilder.Entity<PurchaseInvoiceLine>().Property(x => x.DiscountAmount).HasDefaultValue(0m);
        modelBuilder.Entity<SalesInvoiceLine>().Property(x => x.DiscountPercentage).HasDefaultValue(0m);
        modelBuilder.Entity<SalesInvoiceLine>().Property(x => x.DiscountAmount).HasDefaultValue(0m);
        modelBuilder.Entity<PurchaseReturnLine>().Property(x => x.TaxAmount).HasDefaultValue(0m);
        modelBuilder.Entity<SalesReturnLine>().Property(x => x.TaxAmount).HasDefaultValue(0m);
        modelBuilder.Entity<OutboxMessage>().Property(x => x.AttemptCount).HasDefaultValue(0);
        modelBuilder.Entity<AppUser>().HasIndex(x => x.UserName).IsUnique();
        modelBuilder.Entity<AppUser>().HasIndex(x => x.Email).IsUnique();
        modelBuilder.Entity<Role>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Role>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<Permission>().HasIndex(x => x.PermissionKey).IsUnique();
        modelBuilder.Entity<CompanyProfile>().HasIndex(x => x.IsSingleton).IsUnique();
        modelBuilder.Entity<AppSetting>().HasIndex(x => x.SettingKey).IsUnique();
        modelBuilder.Entity<Category>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Subcategory>().HasIndex(x => new { x.CategoryId, x.Name }).IsUnique();
        modelBuilder.Entity<Brand>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<Unit>().HasIndex(x => x.Name).IsUnique();
        modelBuilder.Entity<Unit>().HasIndex(x => x.Abbreviation).IsUnique();
        modelBuilder.Entity<Supplier>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Customer>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<Employee>().HasIndex(x => x.EmployeeCode).IsUnique();
        modelBuilder.Entity<Employee>().HasIndex(x => x.UserId).IsUnique().HasFilter("user_id IS NOT NULL");
        modelBuilder.Entity<LeaveType>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<AttendanceRecord>().HasIndex(x => new { x.EmployeeId, x.WorkDate }).IsUnique();
        modelBuilder.Entity<AttendanceRecord>().HasIndex(x => new { x.WorkDate, x.EmployeeId });
        modelBuilder.Entity<LeaveRequest>().HasIndex(x => new { x.EmployeeId, x.StartDate, x.EndDate });
        modelBuilder.Entity<LeaveRequest>().HasIndex(x => new { x.Status, x.StartDate });
        modelBuilder.Entity<PermissionRequest>().HasIndex(x => new { x.EmployeeId, x.StartsAt });
        modelBuilder.Entity<PermissionRequest>().HasIndex(x => new { x.Status, x.StartsAt });
        modelBuilder.Entity<Product>().HasIndex(x => x.ProductCode).IsUnique();
        modelBuilder.Entity<Product>().HasIndex(x => x.Barcode).IsUnique().HasFilter("barcode IS NOT NULL");
        modelBuilder.Entity<ProductImage>().HasIndex(x => x.ProductId).IsUnique().HasFilter("is_primary");
        modelBuilder.Entity<StockLocation>().HasIndex(x => x.Code).IsUnique();
        modelBuilder.Entity<StockTransfer>().HasIndex(x => x.TransferNumber).IsUnique();
        modelBuilder.Entity<PurchaseInvoice>().HasIndex(x => x.InvoiceNumber).IsUnique();
        modelBuilder.Entity<PurchaseInvoice>().HasIndex(x => new { x.SupplierId, x.SupplierInvoiceNumber }).IsUnique();
        modelBuilder.Entity<PurchaseInvoiceLine>().HasIndex(x => new { x.PurchaseInvoiceId, x.LineNumber }).IsUnique();
        modelBuilder.Entity<SalesInvoice>().HasIndex(x => x.InvoiceNumber).IsUnique();
        modelBuilder.Entity<SalesInvoiceLine>().HasIndex(x => new { x.SalesInvoiceId, x.LineNumber }).IsUnique();
        modelBuilder.Entity<PurchaseReturn>().HasIndex(x => x.ReturnNumber).IsUnique();
        modelBuilder.Entity<SalesReturn>().HasIndex(x => x.ReturnNumber).IsUnique();
        modelBuilder.Entity<SupplierPayment>().HasIndex(x => x.PaymentNumber).IsUnique();
        modelBuilder.Entity<CustomerPayment>().HasIndex(x => x.PaymentNumber).IsUnique();
    }

    private static void ConfigureIndexes(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserRole>().HasIndex(x => new { x.RoleId, x.UserId });
        modelBuilder.Entity<RolePermission>().HasIndex(x => new { x.PermissionId, x.RoleId });
        modelBuilder.Entity<BrandCategory>().HasIndex(x => new { x.CategoryId, x.BrandId });
        modelBuilder.Entity<RefreshToken>().HasIndex(x => new { x.UserId, x.ExpiresAt });
        modelBuilder.Entity<RefreshToken>().HasIndex(x => x.TokenHash).IsUnique();
        modelBuilder.Entity<Product>().HasIndex(x => new { x.CategoryId, x.BrandId, x.IsActive });
        modelBuilder.Entity<StockBalance>().HasIndex(x => new { x.StockLocationId, x.ProductId });
        modelBuilder.Entity<StockMovement>().HasIndex(x => new { x.ProductId, x.OccurredAt });
        modelBuilder.Entity<StockMovement>().HasIndex(x => new { x.StockLocationId, x.OccurredAt });
        modelBuilder.Entity<StockMovement>().HasIndex(x => new { x.OccurredAt, x.Id }).IsDescending(true, true);
        modelBuilder.Entity<StockMovement>().HasIndex(x => new { x.ReferenceType, x.ReferenceId }).HasFilter("reference_id IS NOT NULL");
        modelBuilder.Entity<StockTransfer>().HasIndex(x => new { x.TransferDate, x.Status });
        modelBuilder.Entity<PurchaseInvoice>().HasIndex(x => new { x.InvoiceDate, x.SupplierId });
        modelBuilder.Entity<SalesInvoice>().HasIndex(x => new { x.InvoiceDate, x.CustomerId });
        modelBuilder.Entity<SalesInvoiceLine>().HasIndex(x => new { x.ProductId, x.SalesInvoiceId });
        modelBuilder.Entity<SalesReturn>().HasIndex(x => new { x.ReturnDate, x.Id }).IsDescending(true, true);
        modelBuilder.Entity<PurchaseReturn>().HasIndex(x => new { x.ReturnDate, x.Id }).IsDescending(true, true);
        modelBuilder.Entity<CustomerPayment>().HasIndex(x => new { x.PaidAt, x.Id }).IsDescending(true, true);
        modelBuilder.Entity<SupplierPayment>().HasIndex(x => new { x.PaidAt, x.Id }).IsDescending(true, true);
        modelBuilder.Entity<GuestOrder>().HasIndex(x => x.OrderNumber).IsUnique();
        modelBuilder.Entity<GuestOrder>().HasIndex(x => new { x.Status, x.CreatedAt });
        modelBuilder.Entity<GuestOrderLine>().HasIndex(x => new { x.GuestOrderId, x.LineNumber }).IsUnique();
        modelBuilder.Entity<PurchaseInvoiceLine>().HasIndex(x => new { x.ProductId, x.PurchaseInvoiceId });
        modelBuilder.Entity<SupplierPaymentAllocation>().HasIndex(x => x.PurchaseInvoiceId);
        modelBuilder.Entity<CustomerPaymentAllocation>().HasIndex(x => x.SalesInvoiceId);
        modelBuilder.Entity<AuditLog>().HasIndex(x => new { x.EntityType, x.EntityId, x.OccurredAt });
        modelBuilder.Entity<DatabaseBackupHistory>().HasIndex(x => x.OccurredAt);
        modelBuilder.Entity<PasswordResetRequest>().HasIndex(x => new { x.Status, x.RequestedAt });
        modelBuilder.Entity<OutboxMessage>().HasIndex(x => new { x.NextAttemptAt, x.OccurredAt }).HasFilter("processed_at IS NULL");
    }

    private static void ConfigureStringLengths(ModelBuilder modelBuilder)
    {
        var lengths = new Dictionary<Type, Dictionary<string, int>>
        {
            [typeof(AppUser)] = new() { ["UserName"] = 64, ["DisplayName"] = 160, ["Email"] = 320, ["PasswordHash"] = 512 },
            [typeof(Role)] = new() { ["Code"] = 40, ["Name"] = 100, ["Description"] = 500 },
            [typeof(Permission)] = new() { ["PermissionKey"] = 160, ["Name"] = 160, ["Category"] = 100, ["Description"] = 500 },
            [typeof(Employee)] = new() { ["EmployeeCode"] = 40, ["Name"] = 200, ["Email"] = 320, ["Phone"] = 32, ["Department"] = 120, ["Designation"] = 120 },
            [typeof(LeaveType)] = new() { ["Code"] = 40, ["Name"] = 100 },
            [typeof(AttendanceSettings)] = new() { ["TimeZoneId"] = 100, ["WorkingDays"] = 200 },
            [typeof(AttendanceRecord)] = new() { ["Status"] = 24, ["Note"] = 1000, ["Source"] = 24 },
            [typeof(LeaveRequest)] = new() { ["HalfDayPart"] = 16, ["Reason"] = 1000, ["Status"] = 24, ["ReviewNote"] = 1000 },
            [typeof(PermissionRequest)] = new() { ["Reason"] = 1000, ["Status"] = 24, ["ReviewNote"] = 1000 },
            [typeof(RefreshToken)] = new() { ["CreatedByIp"] = 64 },
            [typeof(CompanyProfile)] = new() { ["LegalName"] = 200, ["BusinessName"] = 200, ["Gstin"] = 15, ["Phone"] = 32, ["Email"] = 320, ["Address"] = 1000, ["InvoicePrefix"] = 20, ["CurrencyCode"] = 3 },
            [typeof(AppSetting)] = new() { ["SettingKey"] = 160, ["Description"] = 1000 },
            [typeof(DatabaseBackupHistory)] = new() { ["FileName"] = 260, ["IpAddress"] = 64 },
            [typeof(PasswordResetRequest)] = new() { ["Status"] = 24 },
            [typeof(Category)] = new() { ["Code"] = 32, ["Name"] = 100, ["Description"] = 1000 },
            [typeof(Subcategory)] = new() { ["Name"] = 100, ["Description"] = 1000 },
            [typeof(Brand)] = new() { ["Name"] = 160, ["CompanyName"] = 200, ["ContactNumber"] = 32 },
            [typeof(Unit)] = new() { ["Name"] = 80, ["Abbreviation"] = 8 },
            [typeof(TaxRate)] = new() { ["Name"] = 100, ["HsnCode"] = 16 },
            [typeof(Supplier)] = new() { ["Code"] = 40, ["Name"] = 200, ["Phone"] = 32, ["Email"] = 320, ["Gstin"] = 15, ["Address"] = 1000 },
            [typeof(Customer)] = new() { ["Code"] = 40, ["Name"] = 200, ["Phone"] = 32, ["Email"] = 320, ["Gstin"] = 15, ["Address"] = 1000 },
            [typeof(Product)] = new() { ["ProductCode"] = 40, ["Barcode"] = 100, ["ProductName"] = 200, ["HsnCode"] = 16, ["Description"] = 2000, ["RackLocation"] = 100 },
            [typeof(ProductImage)] = new() { ["StorageKey"] = 500, ["ContentType"] = 100, ["FileName"] = 260 },
            [typeof(StockLocation)] = new() { ["Code"] = 40, ["Name"] = 160, ["Address"] = 1000 },
            [typeof(StockMovement)] = new() { ["MovementType"] = 24, ["ReferenceType"] = 32, ["ReferenceNumber"] = 80, ["Note"] = 1000 },
            [typeof(StockTransfer)] = new() { ["TransferNumber"] = 40, ["Status"] = 16, ["Note"] = 1000 },
            [typeof(PurchaseInvoice)] = new() { ["InvoiceNumber"] = 40, ["SupplierInvoiceNumber"] = 80, ["Status"] = 16, ["Notes"] = 2000 },
            [typeof(PurchaseInvoiceLine)] = new() { ["ProductCodeSnapshot"] = 40, ["ProductNameSnapshot"] = 200, ["HsnCodeSnapshot"] = 16 },
            [typeof(SalesInvoice)] = new() { ["InvoiceNumber"] = 40, ["Status"] = 16, ["Notes"] = 2000 },
            [typeof(SalesInvoiceLine)] = new() { ["ProductCodeSnapshot"] = 40, ["ProductNameSnapshot"] = 200, ["QuantityUnitSnapshot"] = 16, ["HsnCodeSnapshot"] = 16 },
            [typeof(GuestOrder)] = new() { ["OrderNumber"] = 40, ["CustomerName"] = 200, ["CustomerPhone"] = 32, ["Status"] = 16 },
            [typeof(GuestOrderLine)] = new() { ["ProductCodeSnapshot"] = 40, ["ProductNameSnapshot"] = 200 },
            [typeof(PurchaseReturn)] = new() { ["ReturnNumber"] = 40, ["Reason"] = 1000 },
            [typeof(PurchaseReturnLine)] = new() { ["Reason"] = 1000 },
            [typeof(SalesReturn)] = new() { ["ReturnNumber"] = 40, ["Reason"] = 1000 },
            [typeof(SalesReturnLine)] = new() { ["Reason"] = 1000 },
            [typeof(SupplierPayment)] = new() { ["PaymentNumber"] = 40, ["PaymentMethod"] = 20, ["ReferenceNumber"] = 100, ["Notes"] = 1000 },
            [typeof(CustomerPayment)] = new() { ["PaymentNumber"] = 40, ["PaymentMethod"] = 20, ["ReferenceNumber"] = 100, ["Notes"] = 1000 },
            [typeof(AuditLog)] = new() { ["Action"] = 100, ["EntityType"] = 160, ["EntityId"] = 80, ["IpAddress"] = 64 },
            [typeof(OutboxMessage)] = new() { ["MessageType"] = 300, ["Error"] = 2000 },
            [typeof(InvoiceNumberSequence)] = new() { ["DocumentType"] = 24, ["FiscalYear"] = 9, ["Prefix"] = 20 }
        };

        foreach (var (entityType, properties) in lengths)
            foreach (var (propertyName, maxLength) in properties)
                modelBuilder.Entity(entityType).Property(propertyName).HasMaxLength(maxLength);
    }

    private static void ConfigureChecks(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Role>().ToTable("roles", table => table.HasCheckConstraint("ck_roles_role_level", "role_level BETWEEN 1 AND 100"));
        modelBuilder.Entity<CompanyProfile>().ToTable("company_profiles", table =>
        {
            table.HasCheckConstraint("ck_company_profiles_singleton", "is_singleton");
            table.HasCheckConstraint("ck_company_profiles_receipt_width_mm", "receipt_width_mm BETWEEN 40 AND 120");
        });
        modelBuilder.Entity<Unit>().ToTable("units", table => table.HasCheckConstraint("ck_units_decimal_places", "decimal_places BETWEEN 0 AND 4"));
        modelBuilder.Entity<TaxRate>().ToTable("tax_rates", table =>
        {
            table.HasCheckConstraint("ck_tax_rates_percentage", "percentage BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_tax_rates_effective_dates", "effective_to IS NULL OR effective_to >= effective_from");
        });
        modelBuilder.Entity<Product>().ToTable("products", table =>
        {
            table.HasCheckConstraint("ck_products_gst_percentage", "gst_percentage BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_products_mrp", "mrp >= 0");
            table.HasCheckConstraint("ck_products_purchase_price", "purchase_price >= 0");
            table.HasCheckConstraint("ck_products_selling_price", "selling_price >= 0");
            table.HasCheckConstraint("ck_products_wholesale_price", "wholesale_price IS NULL OR wholesale_price >= 0");
            table.HasCheckConstraint("ck_products_opening_stock", "opening_stock >= 0");
            table.HasCheckConstraint("ck_products_minimum_stock", "minimum_stock >= 0");
            table.HasCheckConstraint("ck_products_maximum_stock", "maximum_stock IS NULL OR maximum_stock >= minimum_stock");
        });
        modelBuilder.Entity<StockMovement>().ToTable("stock_movements", table =>
        {
            table.HasCheckConstraint("ck_stock_movements_type", "movement_type IN ('Opening','Purchase','Sale','Adjustment','TransferIn','TransferOut','SalesReturn','PurchaseReturn')");
            table.HasCheckConstraint("ck_stock_movements_quantity_in", "quantity_in >= 0");
            table.HasCheckConstraint("ck_stock_movements_quantity_out", "quantity_out >= 0");
            table.HasCheckConstraint("ck_stock_movements_balance_after", "balance_after >= 0");
            table.HasCheckConstraint("ck_stock_movements_direction", "(quantity_in > 0 AND quantity_out = 0) OR (quantity_out > 0 AND quantity_in = 0)");
        });
        modelBuilder.Entity<StockTransfer>().ToTable("stock_transfers", table =>
        {
            table.HasCheckConstraint("ck_stock_transfers_status", "status IN ('Draft','Posted','Voided')");
            table.HasCheckConstraint("ck_stock_transfers_locations", "from_location_id <> to_location_id");
        });
        modelBuilder.Entity<StockBalance>().ToTable("stock_balances", table => table.HasCheckConstraint("ck_stock_balances_quantity", "quantity >= 0"));
        modelBuilder.Entity<AttendanceRecord>().ToTable("attendance_records", table =>
        {
            table.HasCheckConstraint("ck_attendance_records_status", "status IN ('Present','Absent','Leave','Half day')");
            table.HasCheckConstraint("ck_attendance_records_source", "source IN ('Self','Manual')");
            table.HasCheckConstraint("ck_attendance_records_times", "check_out_at IS NULL OR check_in_at IS NOT NULL AND check_out_at >= check_in_at");
        });
        modelBuilder.Entity<LeaveRequest>().ToTable("leave_requests", table =>
        {
            table.HasCheckConstraint("ck_leave_requests_status", "status IN ('Pending','Approved','Rejected','Cancelled')");
            table.HasCheckConstraint("ck_leave_requests_dates", "end_date >= start_date");
            table.HasCheckConstraint("ck_leave_requests_half_day", "(is_half_day AND start_date = end_date AND half_day_part IN ('Morning','Afternoon')) OR (NOT is_half_day AND half_day_part IS NULL)");
        });
        modelBuilder.Entity<PermissionRequest>().ToTable("permission_requests", table =>
        {
            table.HasCheckConstraint("ck_permission_requests_status", "status IN ('Pending','Approved','Rejected','Cancelled')");
            table.HasCheckConstraint("ck_permission_requests_dates", "ends_at > starts_at");
        });
        modelBuilder.Entity<StockTransferLine>().ToTable("stock_transfer_lines", table => table.HasCheckConstraint("ck_stock_transfer_lines_quantity", "quantity > 0"));
        modelBuilder.Entity<PurchaseInvoice>().ToTable("purchase_invoices", table => table.HasCheckConstraint("ck_purchase_invoices_status", "status IN ('Draft','Posted','Voided')"));
        modelBuilder.Entity<SalesInvoice>().ToTable("sales_invoices", table => table.HasCheckConstraint("ck_sales_invoices_status", "status IN ('Draft','Posted','Voided')"));
        modelBuilder.Entity<OutboxMessage>().ToTable("outbox_messages", table => table.HasCheckConstraint("ck_outbox_messages_attempt_count", "attempt_count >= 0"));
        modelBuilder.Entity<InvoiceNumberSequence>().ToTable("invoice_number_sequences", table =>
        {
            table.HasCheckConstraint("ck_invoice_number_sequences_document_type", "document_type IN ('Sales','Purchase','SalesReturn','PurchaseReturn','CustomerPayment','SupplierPayment')");
            table.HasCheckConstraint("ck_invoice_number_sequences_next_number", "next_number > 0");
        });
        modelBuilder.Entity<ProductImage>().ToTable("product_images", table => table.HasCheckConstraint("ck_product_images_file_size_bytes", "file_size_bytes > 0"));
        modelBuilder.Entity<PurchaseInvoice>().ToTable("purchase_invoices", table =>
        {
            table.HasCheckConstraint("ck_purchase_invoices_subtotal", "subtotal >= 0");
            table.HasCheckConstraint("ck_purchase_invoices_discount", "discount_amount >= 0");
            table.HasCheckConstraint("ck_purchase_invoices_tax", "tax_amount >= 0");
            table.HasCheckConstraint("ck_purchase_invoices_total", "total_amount >= 0");
            table.HasCheckConstraint("ck_purchase_invoices_status", "status IN ('Draft','Posted','Voided')");
        });
        modelBuilder.Entity<SalesInvoice>().ToTable("sales_invoices", table =>
        {
            table.HasCheckConstraint("ck_sales_invoices_subtotal", "subtotal >= 0");
            table.HasCheckConstraint("ck_sales_invoices_discount", "discount_amount >= 0");
            table.HasCheckConstraint("ck_sales_invoices_tax", "tax_amount >= 0");
            table.HasCheckConstraint("ck_sales_invoices_total", "total_amount >= 0");
            table.HasCheckConstraint("ck_sales_invoices_status", "status IN ('Draft','Posted','Voided')");
        });
        modelBuilder.Entity<PurchaseInvoiceLine>().ToTable("purchase_invoice_lines", table =>
        {
            table.HasCheckConstraint("ck_purchase_invoice_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_purchase_invoice_lines_purchase_rate", "purchase_rate >= 0");
            table.HasCheckConstraint("ck_purchase_invoice_lines_discount_percentage", "discount_percentage BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_purchase_invoice_lines_discount_amount", "discount_amount >= 0");
            table.HasCheckConstraint("ck_purchase_invoice_lines_gst_percentage", "gst_percentage BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_purchase_invoice_lines_tax_amount", "tax_amount >= 0");
            table.HasCheckConstraint("ck_purchase_invoice_lines_line_total", "line_total >= 0");
        });
        modelBuilder.Entity<SalesInvoiceLine>().ToTable("sales_invoice_lines", table =>
        {
            table.HasCheckConstraint("ck_sales_invoice_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_sales_invoice_lines_selling_price", "selling_price >= 0");
            table.HasCheckConstraint("ck_sales_invoice_lines_discount_percentage", "discount_percentage BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_sales_invoice_lines_discount_amount", "discount_amount >= 0");
            table.HasCheckConstraint("ck_sales_invoice_lines_gst_percentage", "gst_percentage BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_sales_invoice_lines_tax_amount", "tax_amount >= 0");
            table.HasCheckConstraint("ck_sales_invoice_lines_line_total", "line_total >= 0");
        });
        modelBuilder.Entity<GuestOrder>().ToTable("guest_orders", table =>
        {
            table.HasCheckConstraint("ck_guest_orders_status", "status IN ('Pending','Reviewed')");
            table.HasCheckConstraint("ck_guest_orders_subtotal", "subtotal >= 0");
            table.HasCheckConstraint("ck_guest_orders_tax_amount", "tax_amount >= 0");
            table.HasCheckConstraint("ck_guest_orders_total_amount", "total_amount >= 0");
        });
        modelBuilder.Entity<GuestOrderLine>().ToTable("guest_order_lines", table =>
        {
            table.HasCheckConstraint("ck_guest_order_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_guest_order_lines_selling_price", "selling_price >= 0");
            table.HasCheckConstraint("ck_guest_order_lines_gst_percentage", "gst_percentage BETWEEN 0 AND 100");
            table.HasCheckConstraint("ck_guest_order_lines_tax_amount", "tax_amount >= 0");
            table.HasCheckConstraint("ck_guest_order_lines_line_total", "line_total >= 0");
        });
        modelBuilder.Entity<PurchaseReturn>().ToTable("purchase_returns", table => table.HasCheckConstraint("ck_purchase_returns_total", "total_amount >= 0"));
        modelBuilder.Entity<SalesReturn>().ToTable("sales_returns", table => table.HasCheckConstraint("ck_sales_returns_total", "total_amount >= 0"));
        modelBuilder.Entity<PurchaseReturnLine>().ToTable("purchase_return_lines", table =>
        {
            table.HasCheckConstraint("ck_purchase_return_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_purchase_return_lines_unit_rate", "unit_rate >= 0");
            table.HasCheckConstraint("ck_purchase_return_lines_tax_amount", "tax_amount >= 0");
            table.HasCheckConstraint("ck_purchase_return_lines_line_total", "line_total >= 0");
        });
        modelBuilder.Entity<SalesReturnLine>().ToTable("sales_return_lines", table =>
        {
            table.HasCheckConstraint("ck_sales_return_lines_quantity", "quantity > 0");
            table.HasCheckConstraint("ck_sales_return_lines_unit_rate", "unit_rate >= 0");
            table.HasCheckConstraint("ck_sales_return_lines_tax_amount", "tax_amount >= 0");
            table.HasCheckConstraint("ck_sales_return_lines_line_total", "line_total >= 0");
        });
        modelBuilder.Entity<SupplierPaymentAllocation>().ToTable("supplier_payment_allocations", table => table.HasCheckConstraint("ck_supplier_payment_allocations_amount", "amount > 0"));
        modelBuilder.Entity<CustomerPaymentAllocation>().ToTable("customer_payment_allocations", table => table.HasCheckConstraint("ck_customer_payment_allocations_amount", "amount > 0"));
        modelBuilder.Entity<SupplierPayment>().ToTable("supplier_payments", table =>
        {
            table.HasCheckConstraint("ck_supplier_payments_amount", "amount > 0");
            table.HasCheckConstraint("ck_supplier_payments_method", "payment_method IN ('Cash','UPI','Card','Bank Transfer','Credit')");
        });
        modelBuilder.Entity<CustomerPayment>().ToTable("customer_payments", table =>
        {
            table.HasCheckConstraint("ck_customer_payments_amount", "amount > 0");
            table.HasCheckConstraint("ck_customer_payments_method", "payment_method IN ('Cash','UPI','Card','Bank Transfer','Credit')");
        });
    }

    private static string ToSnakeCase(string value)
    {
        var result = new System.Text.StringBuilder(value.Length + 8);
        for (var i = 0; i < value.Length; i++)
        {
            var character = value[i];
            if (char.IsUpper(character) && i > 0 &&
                (char.IsLower(value[i - 1]) || (i + 1 < value.Length && char.IsLower(value[i + 1]))))
                result.Append('_');
            result.Append(char.ToLowerInvariant(character));
        }
        return result.ToString();
    }
}
