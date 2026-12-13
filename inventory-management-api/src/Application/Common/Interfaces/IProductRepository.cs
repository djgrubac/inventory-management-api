using Inventory_Management.Domain.Entities;
using InventoryManagement.Core.Interfaces;

namespace Inventory_Management.Application.Common.Interfaces;

public interface IProductRepository : IBaseRepository<Product>
{
    // Untracked, for list queries that filter, sort and page in the database.
    IQueryable<Product> Query();
}
