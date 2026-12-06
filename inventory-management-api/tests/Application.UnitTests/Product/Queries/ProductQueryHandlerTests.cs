using Inventory_Management.Application.Common.Interfaces;
using InventoryManagement.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;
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
    public async Task GetProducts_MapsEntitiesToDtos()
    {
        var product = CreateProduct();
        _productRepository.Setup(r => r.GetAllAsync()).ReturnsAsync(new[] { product });

        var result = await new GetProductsQueryHandler(_productRepository.Object, _stockRepository.Object, TestAccess.Administrator())
            .Handle(new GetProductsQuery(), CancellationToken.None);

        var dto = result.Should().ContainSingle().Subject;
        dto.Uid.Should().Be(product.Uid);
        dto.Name.Should().Be(product.Name);
        dto.CategoryUid.Should().Be(product.Category.Uid);
        dto.Price.Should().Be(product.Price);
        dto.StockQuantity.Should().Be(9);
        dto.Description.Should().Be(product.Description);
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

    [Test]
    public async Task GetProducts_StaffTotalsCountOnlyReadableWarehouses()
    {
        _productRepository.Setup(r => r.GetAllAsync()).ReturnsAsync(new[] { CreateProduct() });

        await new GetProductsQueryHandler(_productRepository.Object, _stockRepository.Object,
                TestAccess.Staff(5, (4, Inventory_Management.Domain.Enums.WarehousePermission.Read)))
            .Handle(new GetProductsQuery(), CancellationToken.None);

        _stockRepository.Verify(r => r.GetTotalsByProductAsync(
            It.Is<IReadOnlyCollection<int>?>(ids => ids != null && ids.SequenceEqual(new[] { 4 })), null, It.IsAny<CancellationToken>()), Times.Once);
    }
}
