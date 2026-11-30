using Microsoft.AspNetCore.Mvc;
using TributoCore.Domain.Entities;
using TributoCore.Infrastructure.Services;

namespace TributoCore.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TributosController : ControllerBase
{
    private readonly TributoService _tributoService;

    public TributosController(TributoService tributoService)
    {
        _tributoService = tributoService;
    }

    public record CrearContribuyenteRequest(string Cuit, string RazonSocial, string CondicionIva, decimal AlicuotaIIBB);
    public record LiquidarIIBBRequest(string Cuit, string Periodo, decimal BaseImponible, DateTime FechaVencimiento);

    [HttpPost("contribuyentes")]
    public async Task<IActionResult> CrearContribuyente([FromBody] CrearContribuyenteRequest req)
    {
        var nuevo = new Contribuyente
        {
            Cuit = req.Cuit,
            RazonSocial = req.RazonSocial,
            CondicionIva = req.CondicionIva,
            AlicuotaIIBB = req.AlicuotaIIBB
        };

        var creado = await _tributoService.RegistrarContribuyenteAsync(nuevo);
        return CreatedAtAction(nameof(ObtenerEstadoCuenta), new { cuit = creado.Cuit }, creado);
    }

    [HttpPost("liquidar-iibb")]
    public async Task<IActionResult> LiquidarIIBB([FromBody] LiquidarIIBBRequest req)
    {
        try
        {
            var obligacion = await _tributoService.LiquidarIngresosBrutosAsync(
                req.Cuit, req.Periodo, req.BaseImponible, req.FechaVencimiento);
            return Ok(obligacion);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("procesar-mora")]
    public async Task<IActionResult> ProcesarMora([FromQuery] decimal tasaDiaria = 0.15m)
    {
        await _tributoService.RecalcularInteresesMoraAsync(tasaDiaria);
        return Ok(new { mensaje = $"Intereses actualizados al {tasaDiaria}% diario." });
    }

    [HttpGet("estado-cuenta/{cuit}")]
    public async Task<IActionResult> ObtenerEstadoCuenta(string cuit)
    {
        var estado = await _tributoService.ConsultarEstadoCuentaAsync(cuit);
        if (estado is null) return NotFound(new { error = "Contribuyente no encontrado." });
        return Ok(estado);
    }

    [HttpGet("auditoria/{obligacionId:int}")]
    public async Task<IActionResult> ObtenerAuditoria(int obligacionId)
    {
        var historial = await _tributoService.ObtenerAuditoriaAsync(obligacionId);
        return Ok(historial);
    }

    [HttpPost("conciliar-lote")]
    public async Task<IActionResult> ConciliarLote(IFormFile archivo, [FromQuery] string codigoLote)
    {
        if (archivo is null || archivo.Length == 0)
            return BadRequest(new { error = "Debe adjuntar un archivo de rendición válido (.txt o .csv)." });

        if (string.IsNullOrWhiteSpace(codigoLote))
            return BadRequest(new { error = "Debe especificar un código de lote único." });

        try
        {
            await using var stream = archivo.OpenReadStream();
            var resultado = await _tributoService.ProcesarLoteRendicionAsync(stream, codigoLote.Trim());
            return Ok(resultado);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }
}