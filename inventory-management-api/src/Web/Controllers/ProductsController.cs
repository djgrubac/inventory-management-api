using Inventory_Management.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Product.Commands.Create;
using Microsoft.Extensions.DependencyInjection.Product.Commands.Delete;
using Microsoft.Extensions.DependencyInjection.Product.Commands.Update;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetSingle;
using Swashbuckle.AspNetCore.Annotations;

namespace Microsoft.Extensions.DependencyInjection.Controllers;
[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = $"{Roles.Administrator},{Roles.Manager},{Roles.Staff}")]
public class ProductsController: ControllerBase
{
    private readonly IMediator _mediator;

    public ProductsController(IMediator mediator)
    {
        _mediator = mediator;
    }
    
    [HttpGet]
    [SwaggerOperation(Summary = "Get products", Description = "A page of products, filtered by search, category and stock total.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<GetProductsResult>> GetProducts([FromQuery] GetProductsQuery query)
    {
        return Ok(await _mediator.Send(query));
    }

    [HttpGet("{uid}")]
    [SwaggerOperation(Summary = "Get product by Uid", Description = "Retrieve the details of a specific product by Uid.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetProductById(Guid uid)
    {
        var product = await _mediator.Send(new GetProductByUidQuery(uid));
        return product == null ? NotFound() : Ok(product);
    }

    [HttpPost]
    [Authorize(Roles = $"{Roles.Administrator},{Roles.Manager}")]
    [SwaggerOperation(Summary = "Add product", Description = "Create a new product.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Create([FromBody] ProductCreateCommand command)
    {
        var product = await _mediator.Send(command);
        return Ok(product);
    }

    [HttpPut("{uid:guid}")]
    [Authorize(Roles = $"{Roles.Administrator},{Roles.Manager}")]
    [SwaggerOperation(Summary = "Update product", Description = "Update an existing product by Uid.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Update(Guid uid, [FromBody] ProductUpdateCommand command)
    {
        if (uid != command.Uid)
        {
            return BadRequest("The product Uid in the URL does not match the Uid in the body.");
        }
        
        await _mediator.Send(command);
        
        return NoContent();
    }
    
    [HttpDelete("{uid:guid}")]
    [Authorize(Roles = Roles.Administrator)]
    [SwaggerOperation(Summary = "Remove product", Description = "Delete a product. Refused with 400 if the product appears on an order or has stock history.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Delete(Guid uid)
    {
        var command = new ProductDeleteCommand(uid);
        
        await _mediator.Send(command);
        
        return NoContent();
    }

}
