using Inventory_Management.Application.Common.Interfaces;
using InventoryManagement.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetSingle;
using Entities = Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.UnitTests.Product.Queries;

public class ProductQueryHandlerTests
{
    private Mock<IBaseRepository<Entities.Product>> _productRepository = null!;
    private Mock<IStockRepository> _stockRepository = null!;

    [SetUp]
    public void Setup()
    {
        _productRepository = new Mock<IBaseRepository<Entities.Product>>();
        _stockRepository = new Mock<IStockRepository>();
        _stockRepository
            .Setup(r => r.GetTotalsByProductAsync(It.IsAny<IReadOnlyCollection<int>?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, int> { [1] = 9 });
    }

    [Test]
    public async Task GetProductByUid_ProductExists_ReturnsDto()
    {
        var product = CreateProduct();
        _productRepository.Setup(r => r.GetByUidAsync(product.Uid)).ReturnsAsync(product);

        var dto = await new GetProductByUidQueryHandler(_productRepository.Object, _stockRepository.Object, TestAccess.Administrator())
            .Handle(new GetProductByUidQuery(product.Uid), CancellationToken.None);

        dto.Should().NotBeNull();
        dto!.Uid.Should().Be(product.Uid);
        dto.CategoryUid.Should().Be(product.Category.Uid);
        dto.StockQuantity.Should().Be(9);
        _stockRepository.Verify(r => r.GetTotalsByProductAsync(null, product.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task GetProductByUid_ProductMissing_ReturnsNull()
    {
        var dto = await new GetProductByUidQueryHandler(_productRepository.Object, _stockRepository.Object, TestAccess.Administrator())
            .Handle(new GetProductByUidQuery(Guid.NewGuid()), CancellationToken.None);

        dto.Should().BeNull();
    }

    private static Entities.Product CreateProduct() => new()
    {
        Id = 1,
        Name = "Hammer",
        Price = 12.5m,
        Description = "Steel",
        Category = new Entities.Category { Id = 2, Caption = "Tools" }
    };
}
