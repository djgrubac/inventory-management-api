namespace Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;

public class GetProductsQuery : IRequest<GetProductsResult>
{
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 10;

    // Part of the name or description.
    public string? Search { get; set; }

    public Guid? CategoryUid { get; set; }

    // Only products whose stock total (over the caller's readable warehouses) is at or below this.
    public int? MaxStockQuantity { get; set; }
}
