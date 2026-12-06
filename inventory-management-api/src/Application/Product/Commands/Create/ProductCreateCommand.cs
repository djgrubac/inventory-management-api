namespace Microsoft.Extensions.DependencyInjection.Product.Commands.Create;

public class ProductCreateCommand: IRequest<ProductCreateResponse>
{
    public string? Name { get; set; }
    public Guid CategoryUid { get; set; }
    public decimal Price { get; set; }
    public string? Description { get; set; }

    public ProductCreateCommand(string name, Guid categoryUid, decimal price, string? description)
    {
        Name = name;
        Price = price;
        CategoryUid = categoryUid;
        Description = description;
    }
}
