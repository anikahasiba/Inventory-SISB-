using System.Net;
using Microsoft.AspNetCore.Mvc;
using SISB.Entities.Forecasting;
using SISB.Facade.Interface;

namespace SISB.Web.Service.Controllers
{
    [ApiController]
    [Route("api/demand-forecast")]
    public sealed class DemandForecastController : ControllerBase
    {
        private readonly IDemandForecastFacade _facade;
        private readonly ILogger<DemandForecastController> _logger;

        public DemandForecastController(IDemandForecastFacade facade, ILogger<DemandForecastController> logger)
        {
            _facade = facade;
            _logger = logger;
        }

        [HttpPost("products/{productId:int}")]
        [ProducesResponseType(typeof(DemandForecastRunResult), StatusCodes.Status200OK)]
        public async Task<ActionResult<DemandForecastRunResult>> GenerateForProduct(
            int productId, [FromQuery] int days = 7, CancellationToken cancellationToken = default)
        {
            try
            {
                return Ok(await _facade.GenerateForProductAsync(productId, days, cancellationToken));
            }
            catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
            catch (ArgumentOutOfRangeException ex) { return BadRequest(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return BadRequest(new { message = ex.Message }); }
            catch (HttpRequestException ex) when (
                ex.StatusCode == HttpStatusCode.BadRequest || ex.StatusCode == HttpStatusCode.UnprocessableEntity)
            {
                return BadRequest(new { message = "The ML service rejected the request.", detail = ex.Message });
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "SISB ML request failed for ProductId {ProductId}", productId);
                return StatusCode(503, new { message = "ML service unavailable.", detail = ex.Message });
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "SISB ML request timed out for ProductId {ProductId}", productId);
                return StatusCode(503, new { message = "ML service timed out." });
            }
        }
    }
}
