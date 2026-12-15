using Inventory_Management.Application.Common.Models;
using Inventory_Management.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Commands;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetCollection;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetMovements;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetSummary;
using Swashbuckle.AspNetCore.Annotations;


namespace Microsoft.Extensions.DependencyInjection.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = $"{Roles.Administrator},{Roles.Manager},{Roles.Staff}")]
public class StocksController : ControllerBase
{
    private readonly IMediator _mediator;

    public StocksController(IMediator mediator)
    {
        _mediator = mediator;
    }
    
    [HttpGet("{warehouseUid:guid}/{productUid:guid}")]    
    [SwaggerOperation(Summary = "Get stock by Uid", Description = "Retrieve the details of a specific stock by Uid.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<StockDTO>> GetStockByUid(Guid warehouseUid, Guid productUid)
    {
        var result = await _mediator.Send(new GetStockByUidQuery(warehouseUid, productUid));

        if (result == null)
            return NotFound();

        return Ok(result);
    }
    
    [HttpGet]    
    [SwaggerOperation(Summary = "Get all stocks", Description = "Retrieve a list of all stocks.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<GetsStocksResult>> Get([FromQuery] GetStocksQuery query)
    {
        var result = await _mediator.Send(query);
        return Ok(result);
    }
    
    // GET /api/stocks/summary?warehouseUid=...
    [HttpGet("summary")]
    [SwaggerOperation(Summary = "Stock quantity and value per warehouse",
        Description = "One row per warehouse the caller can read (or only the filtered one), ordered by name; a warehouse without stock shows 0. Value is quantity times the product's current price.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<List<WarehouseStockSummaryDTO>>> GetSummary([FromQuery] GetStockSummaryQuery query)
    {
        var result = await _mediator.Send(query);
        return Ok(result);
    }

    // GET /api/stocks/movements?productUid=...  or  ?sort=newest (every product)
    [HttpGet("movements")]
    [SwaggerOperation(Summary = "Get stock movements (item card, or every product's latest)",
        Description = "With a product: that product's movements with a running balance (the item card). Without one: every product's movements, and the balances (opening, closing, running) and productUid/productName are null. 'sort' is oldest (default) or newest. Without a warehouse it covers every warehouse the caller can read. 'from' is inclusive and 'to' exclusive; the result carries the balance just before each. A type filter hides rows but the running balance still counts them.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<GetStockMovementsResult>> GetMovements([FromQuery] GetStockMovementsQuery query)
    {
        var result = await _mediator.Send(query);
        return Ok(result);
    }

    // PUT /api/stocks/adjust
    [HttpPut("adjust")]
    [SwaggerOperation(Summary = "Adjust stock to a counted quantity",
        Description = "Records the difference between the counted quantity and the current stock as an adjustment, with a reason (a note is required for Other). Refused with 400 when the quantity is unchanged.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> AdjustStockQuantity([FromBody] AdjustStockCommand command)
    {
        await _mediator.Send(command);
        return NoContent();
    }
}
