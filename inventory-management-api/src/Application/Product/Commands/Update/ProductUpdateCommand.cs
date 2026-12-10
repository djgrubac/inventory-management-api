namespace Microsoft.Extensions.DependencyInjection.Product.Commands.Update;

public class ProductUpdateCommand: IRequest
{
    public Guid Uid { get; set; }
    public string? Name { get; set; }
    public Guid CategoryUid { get; set; }
    public decimal Price { get; set; }
    public string? Description { get; set; }

    public ProductUpdateCommand(Guid uid, string name, Guid categoryUid, decimal price, string description)
    {
        Uid = uid;
        Name = name;
        CategoryUid = categoryUid;
        Price = price;
        Description = description;
    }
}
