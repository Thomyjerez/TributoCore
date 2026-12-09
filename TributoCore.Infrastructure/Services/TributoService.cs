using System.Data;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using Dapper;
using Microsoft.EntityFrameworkCore;
using TributoCore.Domain.Entities;
using TributoCore.Infrastructure.Persistence;

namespace TributoCore.Infrastructure.Services;

public record EstadoCuentaDto(
    int ContribuyenteId,
    string Cuit,
    string RazonSocial,
    long ObligacionesPendientes,
    decimal CapitalAdeudado,
    decimal InteresesAdeudados,
    decimal DeudaTotal
);

public record ErrorLineaLoteDto(
    int NumeroLinea,
    string ContenidoCrudo,
    string MotivoRechazo
);

public record ResultadoConciliacionDto(
    string CodigoLote,
    int TotalLineasLeidas,
    int PagosImputados,
    int LineasRechazadas,
    decimal TotalRecaudado,
    List<ErrorLineaLoteDto> DetalleRechazos
);

[XmlRoot("VolanteElectronicoPago")]
public class VepXmlDto
{
    [XmlAttribute("version")]
    public string Version { get; set; } = "1.0";

    [XmlElement("OrganismoRecaudador")]
    public string Organismo { get; set; } = "DGR-TRIBUTOCORE";

    [XmlElement("NumeroVep")]
    public string NumeroVep { get; set; } = string.Empty;

    [XmlElement("CanalRedPago")]
    public string CanalPago { get; set; } = string.Empty;

    [XmlElement("CuitContribuyente")]
    public string CuitContribuyente { get; set; } = string.Empty;

    [XmlElement("RazonSocial")]
    public string RazonSocial { get; set; } = string.Empty;

    [XmlElement("ObligacionId")]
    public int ObligacionId { get; set; }

    [XmlElement("Impuesto")]
    public string TipoImpuesto { get; set; } = string.Empty;

    [XmlElement("PeriodoFiscal")]
    public string Periodo { get; set; } = string.Empty;

    [XmlElement("Capital")]
    public decimal Capital { get; set; }

    [XmlElement("InteresesResarcitorios")]
    public decimal Intereses { get; set; }

    [XmlElement("ImporteTotalAPagar")]
    public decimal ImporteTotal { get; set; }

    [XmlElement("FechaEmisionUtc")]
    public string FechaEmision { get; set; } = string.Empty;

    [XmlElement("FechaVencimientoVepUtc")]
    public string FechaExpiracion { get; set; } = string.Empty;
}

public class TributoService
{
    private static readonly HashSet<string> CanalesPagoValidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "RED_LINK",
        "PAGOMISCUENTAS_BANELCO",
        "RAPIPAGO",
        "PAGOFACIL"
    };

    private readonly TributoDbContext _context;
    private readonly IDbConnection _dbConnection;

    public TributoService(TributoDbContext context, IDbConnection dbConnection)
    {
        _context = context;
        _dbConnection = dbConnection;
    }

    // 1. Alta de Contribuyente (EF Core)
    public async Task<Contribuyente> RegistrarContribuyenteAsync(Contribuyente contribuyente)
    {
        contribuyente.FechaAlta = DateTime.UtcNow;
        _context.Contribuyentes.Add(contribuyente);
        await _context.SaveChangesAsync();
        return contribuyente;
    }

    // 2. Motor de Cálculo: Liquidación de Declaración Jurada de IIBB (EF Core)
    public async Task<ObligacionTributaria> LiquidarIngresosBrutosAsync(
        string cuit, string periodo, decimal baseImponible, DateTime fechaVencimiento)
    {
        var contribuyente = await _context.Contribuyentes
            .FirstOrDefaultAsync(c => c.Cuit == cuit && c.Activo)
            ?? throw new InvalidOperationException($"No existe un contribuyente activo con CUIT {cuit}.");

        decimal impuestoDeterminado = Math.Round(
            baseImponible * (contribuyente.AlicuotaIIBB / 100m),
            2,
            MidpointRounding.AwayFromZero
        );

        var vencimientoUtc = fechaVencimiento.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(fechaVencimiento, DateTimeKind.Utc)
            : fechaVencimiento.ToUniversalTime();

        var obligacion = new ObligacionTributaria
        {
            ContribuyenteId = contribuyente.Id,
            TipoImpuesto = "IIBB",
            Periodo = periodo,
            FechaVencimiento = vencimientoUtc,
            CapitalOriginal = impuestoDeterminado,
            InteresAcumulado = 0m,
            Estado = "PENDIENTE"
        };

        _context.ObligacionesTributarias.Add(obligacion);
        await _context.SaveChangesAsync();
        return obligacion;
    }

    // 3. Ejecución de Stored Procedure de Mora Masiva (Dapper)
    public async Task RecalcularInteresesMoraAsync(decimal tasaDiariaPorcentaje)
    {
        await _dbConnection.ExecuteAsync(
            "CALL sp_actualizar_intereses_mora(@Tasa)",
            new { Tasa = tasaDiariaPorcentaje }
        );
    }

    // 4. Consulta rápida sobre Vista SQL (Dapper)
    public async Task<EstadoCuentaDto?> ConsultarEstadoCuentaAsync(string cuit)
    {
        const string sql = @"
            SELECT ""ContribuyenteId"", ""Cuit"", ""RazonSocial"", 
                   ""ObligacionesPendientes"", ""CapitalAdeudado"", 
                   ""InteresesAdeudados"", ""DeudaTotal""
            FROM vw_estado_cuenta
            WHERE ""Cuit"" = @Cuit;";

        return await _dbConnection.QueryFirstOrDefaultAsync<EstadoCuentaDto>(sql, new { Cuit = cuit });
    }

    // 5. Verificar registros generados por el Trigger de Auditoría (EF Core)
    public async Task<List<AuditoriaObligacion>> ObtenerAuditoriaAsync(int obligacionId)
    {
        return await _context.AuditoriasObligaciones
            .Where(a => a.ObligacionId == obligacionId)
            .OrderByDescending(a => a.FechaCambio)
            .ToListAsync();
    }

    // 6. Procesamiento Batch y Conciliación de Rendiciones (Transacción ACID)
    public async Task<ResultadoConciliacionDto> ProcesarLoteRendicionAsync(Stream archivoStream, string codigoLote)
    {
        bool loteExistente = await _context.MovimientosPagos
            .AnyAsync(m => m.CodigoLoteRendicion == codigoLote);

        if (loteExistente)
            throw new InvalidOperationException($"El lote '{codigoLote}' ya fue procesado anteriormente.");

        var rechazos = new List<ErrorLineaLoteDto>();
        int totalLeidas = 0;
        int imputados = 0;
        decimal totalRecaudado = 0m;

        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            using var reader = new StreamReader(archivoStream);
            int numeroLinea = 0;

            while (!reader.EndOfStream)
            {
                var linea = await reader.ReadLineAsync();
                numeroLinea++;

                if (string.IsNullOrWhiteSpace(linea)) continue;

                if (numeroLinea == 1 && linea.StartsWith("ObligacionId", StringComparison.OrdinalIgnoreCase))
                    continue;

                totalLeidas++;
                var columnas = linea.Split(';');

                if (columnas.Length != 4)
                {
                    rechazos.Add(new ErrorLineaLoteDto(numeroLinea, linea, "Formato inválido: se esperaban 4 columnas separadas por ';'."));
                    continue;
                }

                if (!int.TryParse(columnas[0].Trim(), out int obligacionId) ||
                    !DateTime.TryParse(columnas[1].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime fechaPagoUtc) ||
                    !decimal.TryParse(columnas[2].Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal montoAbonado))
                {
                    rechazos.Add(new ErrorLineaLoteDto(numeroLinea, linea, "Error de parseo en ID, fecha (YYYY-MM-DD) o monto decimal."));
                    continue;
                }

                string canalCobro = columnas[3].Trim().ToUpperInvariant();

                var obligacion = await _context.ObligacionesTributarias
                    .FirstOrDefaultAsync(o => o.Id == obligacionId);

                if (obligacion is null)
                {
                    rechazos.Add(new ErrorLineaLoteDto(numeroLinea, linea, $"La obligación ID {obligacionId} no existe."));
                    continue;
                }

                if (obligacion.Estado == "PAGADA")
                {
                    rechazos.Add(new ErrorLineaLoteDto(numeroLinea, linea, $"La obligación ID {obligacionId} ya figura PAGADA."));
                    continue;
                }

                decimal deudaExigible = obligacion.CapitalOriginal + obligacion.InteresAcumulado;

                if (montoAbonado < deudaExigible)
                {
                    rechazos.Add(new ErrorLineaLoteDto(numeroLinea, linea, $"Pago insuficiente. Abonado: {montoAbonado:F2} | Exigible: {deudaExigible:F2}."));
                    continue;
                }

                var pago = new MovimientoPago
                {
                    ObligacionId = obligacion.Id,
                    FechaPago = fechaPagoUtc,
                    MontoAbonado = montoAbonado,
                    CanalCobro = canalCobro,
                    CodigoLoteRendicion = codigoLote
                };

                _context.MovimientosPagos.Add(pago);
                obligacion.Estado = "PAGADA";

                imputados++;
                totalRecaudado += montoAbonado;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return new ResultadoConciliacionDto(
                codigoLote,
                totalLeidas,
                imputados,
                rechazos.Count,
                totalRecaudado,
                rechazos
            );
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    // 7. Generación de Volante Electrónico de Pago (VEP) con selección de Red/Canal
    public async Task<VolantePago> GenerarVepAsync(int obligacionId, string canalPago, string? cuitSolicitante, bool esInspector)
    {
        var canalNormalizado = string.IsNullOrWhiteSpace(canalPago)
            ? "RED_LINK"
            : canalPago.Trim().ToUpperInvariant();

        if (!CanalesPagoValidos.Contains(canalNormalizado))
            throw new InvalidOperationException($"Canal de pago inválido '{canalPago}'. Permitidos: RED_LINK, PAGOMISCUENTAS_BANELCO, RAPIPAGO, PAGOFACIL.");

        var obligacion = await _context.ObligacionesTributarias
            .Include(o => o.Contribuyente)
            .FirstOrDefaultAsync(o => o.Id == obligacionId)
            ?? throw new InvalidOperationException($"No existe la obligación ID {obligacionId}.");

        if (!esInspector && obligacion.Contribuyente.Cuit != cuitSolicitante)
            throw new UnauthorizedAccessException("No tiene permisos para generar un VEP sobre otro CUIT.");

        if (obligacion.Estado != "PENDIENTE")
            throw new InvalidOperationException($"No se puede generar VEP: la obligación está en estado {obligacion.Estado}.");

        var ahoraUtc = DateTime.UtcNow;
        var numeroVep = $"VEP-{ahoraUtc:yyyyMMdd}-{obligacion.Id:D4}-{Random.Shared.Next(100, 999)}";

        var vep = new VolantePago
        {
            NumeroVep = numeroVep,
            ObligacionId = obligacion.Id,
            CuitContribuyente = obligacion.Contribuyente.Cuit,
            Concepto = $"{obligacion.TipoImpuesto} - Periodo {obligacion.Periodo}",
            CanalPago = canalNormalizado,
            ImporteTotal = obligacion.CapitalOriginal + obligacion.InteresAcumulado,
            FechaGeneracion = ahoraUtc,
            FechaExpiracion = ahoraUtc.AddHours(48),
            Estado = "ACTIVO"
        };

        _context.VolantesPago.Add(vep);
        await _context.SaveChangesAsync();
        return vep;
    }

    // 8. Exportación de VEP a formato XML estándar (Interoperabilidad bancaria / ARCA)
    public async Task<string> ExportarVepXmlAsync(string numeroVep, string? cuitSolicitante, bool esInspector)
    {
        var vep = await _context.VolantesPago
            .Include(v => v.Obligacion)
            .ThenInclude(o => o.Contribuyente)
            .FirstOrDefaultAsync(v => v.NumeroVep == numeroVep)
            ?? throw new InvalidOperationException($"No se encontró el VEP '{numeroVep}'.");

        if (!esInspector && vep.CuitContribuyente != cuitSolicitante)
            throw new UnauthorizedAccessException("No tiene permisos para descargar este VEP.");

        var dto = new VepXmlDto
        {
            NumeroVep = vep.NumeroVep,
            CanalPago = vep.CanalPago,
            CuitContribuyente = vep.CuitContribuyente,
            RazonSocial = vep.Obligacion.Contribuyente.RazonSocial,
            ObligacionId = vep.ObligacionId,
            TipoImpuesto = vep.Obligacion.TipoImpuesto,
            Periodo = vep.Obligacion.Periodo,
            Capital = vep.Obligacion.CapitalOriginal,
            Intereses = vep.Obligacion.InteresAcumulado,
            ImporteTotal = vep.ImporteTotal,
            FechaEmision = vep.FechaGeneracion.ToString("O"),
            FechaExpiracion = vep.FechaExpiracion.ToString("O")
        };

        var serializer = new XmlSerializer(typeof(VepXmlDto));
        var settings = new XmlWriterSettings
        {
            Indent = true,
            Encoding = Encoding.UTF8
        };

        using var stringWriter = new StringWriter();
        using var xmlWriter = XmlWriter.Create(stringWriter, settings);
        serializer.Serialize(xmlWriter, dto);

        return stringWriter.ToString();
    }
}