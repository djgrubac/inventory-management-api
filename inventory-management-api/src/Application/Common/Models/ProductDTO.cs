using System.Linq.Expressions;


namespace Inventory_Management.Application.Common.Models;

public class ProductDTO
{
    public Guid Uid { get; set; }
    public string? Name { get; set; }
    public Guid CategoryUid { get; set; }
    public decimal? Price { get; set; }
    // Total over the caller's readable warehouses; null where not computed
    public int? StockQuantity { get; set; }
    public string? Description { get; set; }
    
    public static Expression<Func<Domain.Entities.Product, ProductDTO>> Projection
    {
        get
        {
            return entity => new ProductDTO()
            {
                Uid = entity.Uid,
                Name = entity.Name,
                CategoryUid = entity.Category.Uid,
                Price = entity.Price,
                StockQuantity = null,
                Description = entity.Description
            };
        }
    }
}
