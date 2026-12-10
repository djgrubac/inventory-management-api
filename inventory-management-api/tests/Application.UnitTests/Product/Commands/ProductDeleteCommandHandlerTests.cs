using Inventory_Management.Application.Common.Interfaces;
using InventoryManagement.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection.Product.Commands.Delete;
using ValidationException = Inventory_Management.Application.Common.Exceptions.ValidationException;
using Entities = Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.UnitTests.Product.Commands;

public class ProductDeleteCommandHandlerTests
{
    private Mock<IBaseRepository<Entities.Product>> _productRepository = null!;
    private Mock<IOrderItemRepository> _orderItemRepository = null!;
    private Mock<IStockMovementRepository> _movementRepository = null!;
    private ProductDeleteCommandHandler _handler = null!;

    [SetUp]
    public void Setup()
    {
        _productRepository = new Mock<IBaseRepository<Entities.Product>>();
        _orderItemRepository = new Mock<IOrderItemRepository>();
        _movementRepository = new Mock<IStockMovementRepository>();
        _handler = new ProductDeleteCommandHandler(
            _productRepository.Object,
            _orderItemRepository.Object,
            _movementRepository.Object);
    }

    [Test]
    public async Task NoOrdersNoHistory_Deletes()
    {
        var product = SetupProduct();

        await _handler.Handle(new ProductDeleteCommand(product.Uid), CancellationToken.None);

        _productRepository.Verify(r => r.DeleteAsync(product.Uid), Times.Once);
    }

    [Test]
    public async Task Handle_ProductMissing_ThrowsKeyNotFoundExceptionAndDoesNotDelete()
    {
        var act = () => _handler.Handle(new ProductDeleteCommand(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
        _productRepository.Verify(r => r.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public async Task ProductOnOrders_KeepsTheExistingOrdersMessage()
    {
        var product = SetupProduct();
        _orderItemRepository.Setup(r => r.AnyForProductAsync(product.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _movementRepository.Setup(r => r.AnyForProductAsync(product.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var act = () => _handler.Handle(new ProductDeleteCommand(product.Uid), CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors[nameof(ProductDeleteCommand.Uid)]
            .Should().Equal("Product cannot be deleted because it appears on one or more orders.");
        _productRepository.Verify(r => r.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    [Test]
    public async Task ProductWithStockHistory_ThrowsWithStockHistoryMessage()
    {
        var product = SetupProduct();
        _movementRepository.Setup(r => r.AnyForProductAsync(product.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var act = () => _handler.Handle(new ProductDeleteCommand(product.Uid), CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors[nameof(ProductDeleteCommand.Uid)]
            .Should().Equal("This product has stock history and can't be deleted.");
        _productRepository.Verify(r => r.DeleteAsync(It.IsAny<Guid>()), Times.Never);
    }

    private Entities.Product SetupProduct()
    {
        var product = new Entities.Product { Id = 1 };
        _productRepository.Setup(r => r.GetByUidAsync(product.Uid)).ReturnsAsync(product);
        return product;
    }
}
