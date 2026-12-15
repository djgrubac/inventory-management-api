using System.Reflection;
using Inventory_Management.Application.Common.Interfaces;
using RoleNames = Inventory_Management.Domain.Constants.Roles;
using Inventory_Management.Domain.Common;
using Inventory_Management.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management.Infrastructure.Data;

public class ApplicationDbContext : DbContext, IApplicationDbContext
{
    public DbSet<Product> Products { get; set; }
    public DbSet<Category> Categories { get; set; }
    public DbSet<Warehouse> Warehouses { get; set; }
    public DbSet<Stock> Stocks { get; set; }
    public DbSet<StockMovement> StockMovements { get; set; }
    public DbSet<Order> Orders { get; set; }
    public DbSet<OrderItem> OrderItems { get; set; }
    public DbSet<AppUser> AppUsers { get; set; }
    public DbSet<AppRole> AppRoles { get; set; }
    public DbSet<UserWarehousePermission> UserWarehousePermissions { get; set; }
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) {}

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        BumpChangedOrderVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        BumpChangedOrderVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // Every save that changes an order or its lines makes a new version of the order. Version is a
    // concurrency token, so a request working from an older read fails to save instead of overwriting
    // a change made meanwhile, such as cancelling or editing an order another request just completed.
    private void BumpChangedOrderVersions()
    {
        ChangeTracker.DetectChanges();
        var ordersWithChangedLines = ChangeTracker.Entries<OrderItem>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => e.Entity.OrderId)
            .ToHashSet();

        foreach (var entry in ChangeTracker.Entries<Order>())
        {
            if (entry.State == EntityState.Modified ||
                (entry.State == EntityState.Unchanged && ordersWithChangedLines.Contains(entry.Entity.Id)))
                entry.Entity.Version++;
        }
    }
    
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Configure all string properties to use citext (case-insensitive) by default
        configurationBuilder.Properties<string>().HaveColumnType("citext");
        
        base.ConfigureConventions(configurationBuilder);
    }
    
    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Configure schema and case-sensitivity for PostgreSQL
        // builder.HasDefaultSchema("public");
        // builder.HasAnnotation("Relational:HistoryTableName", "__Efmigrationshistory");
        // builder.HasAnnotation("Relational:HistoryTableSchema", "public");

        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        builder.Entity<Product>(entity =>
        {
            entity.HasKey(p => p.Id);

            entity.HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // Order lines are history: a product that has been ordered must not be deleted.
        builder.Entity<OrderItem>()
            .HasOne(i => i.Product)
            .WithMany()
            .HasForeignKey(i => i.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Stock>(entity =>
        {
            // One stock row per warehouse and product. StockLedger retries when two first postings
            // for the same pair both insert a row; see StockLedger.IsStockCollision.
            entity.HasIndex(s => new { s.WarehouseId, s.ProductId }).IsUnique();

            // Stock rows are current state, not history, so empty ones may cascade with the product.
            // ProductDeleteCommandHandler refuses the delete while any warehouse still holds stock.
            entity.HasOne(s => s.Product)
                .WithMany()
                .HasForeignKey(s => s.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Order>(entity =>
        {
            // A transfer's destination: a warehouse with orders pointing at it can't be deleted.
            entity.HasOne(o => o.DestinationWarehouse)
                .WithMany()
                .HasForeignKey(o => o.DestinationWarehouseId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(o => o.Version).IsConcurrencyToken();
            // The orders list pages newest first, with Id breaking ties (GetOrdersQueryHandler).
            entity.HasIndex(o => new { o.Created, o.Id }).IsDescending();
        });

        builder.Entity<StockMovement>(entity =>
        {
            entity.ToTable("StockMovements");
            entity.Property(m => m.Type).HasConversion<string>();
            entity.Property(m => m.Reason).HasConversion<string>();
            // One sequence per product and warehouse: a second change that read the same
            // LastMovementSequence fails here instead of being saved on top of the first.
            entity.HasIndex(m => new { m.ProductId, m.WarehouseId, m.Sequence }).IsUnique();
            // The item card reads one product's movements in time order.
            entity.HasIndex(m => new { m.ProductId, m.OccurredAt });
            // The dashboard reads the newest movements across every product (GetStockMovementsQueryHandler).
            entity.HasIndex(m => new { m.OccurredAt, m.Id }).IsDescending();

            // Movements are history: they're never deleted, so nothing they point to can be deleted either.
            entity.HasOne(m => m.Product).WithMany().HasForeignKey(m => m.ProductId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(m => m.Warehouse).WithMany().HasForeignKey(m => m.WarehouseId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(m => m.Order).WithMany().HasForeignKey(m => m.OrderId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Category>(entity =>
        {
            entity.ToTable("Categories");
            entity.HasKey(pc => pc.Id);
            entity.Property(pc => pc.Caption).IsRequired();
        });

        builder.Entity<AppRole>(entity =>
        {
            entity.ToTable("Roles");
            entity.HasIndex(r => r.Name).IsUnique();
            // Fixed ids and Uids: HasData needs the same values on every model build.
            entity.HasData(
                new AppRole { Id = 1, Uid = new Guid("6f1c0b6e-3a51-4b8e-9a63-2a7d8f0e1a01"), Name = RoleNames.Administrator },
                new AppRole { Id = 2, Uid = new Guid("6f1c0b6e-3a51-4b8e-9a63-2a7d8f0e1a02"), Name = RoleNames.Manager },
                new AppRole { Id = 3, Uid = new Guid("6f1c0b6e-3a51-4b8e-9a63-2a7d8f0e1a03"), Name = RoleNames.Staff });
        });

        builder.Entity<AppUser>(entity =>
        {
            entity.ToTable("Users");
            entity.HasIndex(u => u.Auth0UserId).IsUnique();
            // The users list pages newest first, with Id breaking ties (GetUsersQueryHandler).
            entity.HasIndex(u => new { u.Created, u.Id }).IsDescending();
            entity.HasOne(u => u.Role)
                .WithMany()
                .HasForeignKey(u => u.RoleId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<UserWarehousePermission>(entity =>
        {
            entity.HasIndex(p => new { p.UserId, p.WarehouseId }).IsUnique();
            entity.Property(p => p.Permission).HasConversion<string>();
            entity.HasOne(p => p.User)
                .WithMany(u => u.WarehousePermissions)
                .HasForeignKey(p => p.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            // Permissions are current state, so they go away with the warehouse.
            entity.HasOne(p => p.Warehouse)
                .WithMany()
                .HasForeignKey(p => p.WarehouseId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // The API finds every entity by its Uid, never by Id, so each table gets a unique index on it.
        foreach (var entityType in builder.Model.GetEntityTypes()
                     .Where(t => t.BaseType == null && typeof(BaseEntity).IsAssignableFrom(t.ClrType)))
        {
            builder.Entity(entityType.ClrType).HasIndex(nameof(BaseEntity.Uid)).IsUnique();
        }
    }
}
