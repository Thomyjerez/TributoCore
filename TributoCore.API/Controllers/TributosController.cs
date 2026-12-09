using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TributoCore.Domain.Entities;
using TributoCore.Infrastructure.Services;

namespace TributoCore.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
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
    [Authorize(Roles = "INSPECTOR")]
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
    [Authorize(Roles = "CONTRIBUYENTE,INSPECTOR")]
    public async Task<IActionResult> LiquidarIIBB([FromBody] LiquidarIIBBRequest req)
    {
        if (!TieneAccesoAlCuit(req.Cuit))
            return Forbid();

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
    [Authorize(Roles = "INSPECTOR")]
    public async Task<IActionResult> ProcesarMora([FromQuery] decimal tasaDiaria = 0.15m)
    {
        await _tributoService.RecalcularInteresesMoraAsync(tasaDiaria);
        return Ok(new { mensaje = $"Intereses actualizados al {tasaDiaria}% diario." });
    }

    [HttpGet("estado-cuenta/{cuit}")]
    [Authorize(Roles = "CONTRIBUYENTE,INSPECTOR")]
    public async Task<IActionResult> ObtenerEstadoCuenta(string cuit)
    {
        if (!TieneAccesoAlCuit(cuit))
            return Forbid();

        var estado = await _tributoService.ConsultarEstadoCuentaAsync(cuit);
        if (estado is null) return NotFound(new { error = "Contribuyente no encontrado." });
        return Ok(estado);
    }

    [HttpGet("auditoria/{obligacionId:int}")]
    [Authorize(Roles = "INSPECTOR")]
    public async Task<IActionResult> ObtenerAuditoria(int obligacionId)
    {
        var historial = await _tributoService.ObtenerAuditoriaAsync(obligacionId);
        return Ok(historial);
    }

    [HttpPost("conciliar-lote")]
    [Authorize(Roles = "INSPECTOR")]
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

   [HttpPost("generar-vep/{obligacionId:int}")]
    [Authorize(Roles = "CONTRIBUYENTE,INSPECTOR")]
    public async Task<IActionResult> GenerarVep(int obligacionId, [FromQuery] string canalPago = "RED_LINK")
    {
        try
        {
            var cuitToken = User.FindFirst("cuit")?.Value;
            bool esInspector = User.IsInRole("INSPECTOR");

            var vep = await _tributoService.GenerarVepAsync(obligacionId, canalPago, cuitToken, esInspector);
            return Ok(vep);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("vep/{numeroVep}/xml")]
    [Authorize(Roles = "CONTRIBUYENTE,INSPECTOR")]
    [Produces("application/xml")]
    public async Task<IActionResult> DescargarVepXml(string numeroVep)
    {
        try
        {
            var cuitToken = User.FindFirst("cuit")?.Value;
            bool esInspector = User.IsInRole("INSPECTOR");

            var xml = await _tributoService.ExportarVepXmlAsync(numeroVep, cuitToken, esInspector);
            return Content(xml, "application/xml", Encoding.UTF8);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    private bool TieneAccesoAlCuit(string cuitSolicitado)
    {
        if (User.IsInRole("INSPECTOR")) return true;
        var cuitToken = User.FindFirst("cuit")?.Value;
        return cuitToken == cuitSolicitado;
    }
}