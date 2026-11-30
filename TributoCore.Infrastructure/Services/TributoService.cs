using System.Data;
using System.Globalization;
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

public class TributoService
{
    private readonly TributoDbContext _context;
    private readonly IDbConnection _dbConnection;

    public TributoService(TributoDbContext context, IDbConnection dbConnection)
    {
        _context = context;
        _dbConnection = dbConnection;
    }
    public async Task<Contribuyente> RegistrarContribuyenteAsync(Contribuyente contribuyente)
    {
        contribuyente.FechaAlta = DateTime.UtcNow;
        _context.Contribuyentes.Add(contribuyente);
        await _context.SaveChangesAsync();
        return contribuyente;
    }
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
    public async Task RecalcularInteresesMoraAsync(decimal tasaDiariaPorcentaje)
    {
        await _dbConnection.ExecuteAsync(
            "CALL sp_actualizar_intereses_mora(@Tasa)",
            new { Tasa = tasaDiariaPorcentaje }
        );
    }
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
    public async Task<List<AuditoriaObligacion>> ObtenerAuditoriaAsync(int obligacionId)
    {
        return await _context.AuditoriasObligaciones
            .Where(a => a.ObligacionId == obligacionId)
            .OrderByDescending(a => a.FechaCambio)
            .ToListAsync();
    }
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
}