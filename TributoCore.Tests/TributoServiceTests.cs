using System.Text;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TributoCore.Domain.Entities;
using TributoCore.Infrastructure.Persistence;
using TributoCore.Infrastructure.Services;

namespace TributoCore.Tests;

public class TributoServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly TributoDbContext _context;
    private readonly TributoService _service;

    public TributoServiceTests()
    {
        // Base relacional en memoria: soporta transacciones ACID e índices únicos reales
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<TributoDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new TributoDbContext(options);
        _context.Database.EnsureCreated();

        _service = new TributoService(_context, _connection);
    }

    [Fact]
    public async Task LiquidarIngresosBrutos_DebeCalcularImpuestoConRedondeoTributario()
    {
        // Arrange: 100.50 * 5% = 5.025 -> con AwayFromZero debe redondear a 5.03
        await _service.RegistrarContribuyenteAsync(new Contribuyente
        {
            Cuit = "30712345678",
            RazonSocial = "Comercio Test SRL",
            CondicionIva = "RESPONSABLE_INSCRIPTO",
            AlicuotaIIBB = 5.0m,
            Activo = true
        });

        // Act
        var obligacion = await _service.LiquidarIngresosBrutosAsync(
            cuit: "30712345678",
            periodo: "2026-12",
            baseImponible: 100.50m,
            fechaVencimiento: new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc)
        );

        // Assert
        Assert.Equal(5.03m, obligacion.CapitalOriginal);
        Assert.Equal(0m, obligacion.InteresAcumulado);
        Assert.Equal("PENDIENTE", obligacion.Estado);
    }

    [Fact]
    public async Task LiquidarIngresosBrutos_CuitInexistente_DebeLanzarExcepcion()
    {
        // Act & Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.LiquidarIngresosBrutosAsync(
                "20999999999",
                "2026-12",
                50000m,
                DateTime.UtcNow.AddDays(10)
            ));

        Assert.Contains("No existe un contribuyente activo", ex.Message);
    }

    [Fact]
    public async Task ProcesarLoteRendicion_DebeImputarValidosYRechazarInvalidos()
    {
        // Arrange
        await _service.RegistrarContribuyenteAsync(new Contribuyente
        {
            Cuit = "30711111111",
            RazonSocial = "Logistica Norte SA",
            CondicionIva = "RESPONSABLE_INSCRIPTO",
            AlicuotaIIBB = 3.0m
        });

        var obligacion = await _service.LiquidarIngresosBrutosAsync(
            "30711111111", "2026-11", 100000m, DateTime.UtcNow.AddDays(5)); // Deuda: $3.000,00

        var csvContenido = new StringBuilder();
        csvContenido.AppendLine("ObligacionId;FechaPago;MontoAbonado;CanalCobro");
        csvContenido.AppendLine($"{obligacion.Id};2026-12-09;3000.00;RAPIPAGO"); // Válida
        csvContenido.AppendLine($"{obligacion.Id};2026-12-09;3000.00;RAPIPAGO"); // Duplicada en el mismo archivo
        csvContenido.AppendLine("999;2026-12-09;1500.00;HOMEBANKING");           // ID inexistente

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csvContenido.ToString()));

        // Act
        var resultado = await _service.ProcesarLoteRendicionAsync(stream, "LOTE-TEST-01");

        // Assert
        Assert.Equal(3, resultado.TotalLineasLeidas);
        Assert.Equal(1, resultado.PagosImputados);
        Assert.Equal(2, resultado.LineasRechazadas);
        Assert.Equal(3000.00m, resultado.TotalRecaudado);

        var obligacionActualizada = await _context.ObligacionesTributarias.FindAsync(obligacion.Id);
        Assert.Equal("PAGADA", obligacionActualizada!.Estado);
    }

    [Fact]
    public async Task ProcesarLoteRendicion_LoteRepetido_DebeGarantizarIdempotencia()
    {
        // Arrange
        await _service.RegistrarContribuyenteAsync(new Contribuyente
        {
            Cuit = "30722222222",
            RazonSocial = "Servicios Tucuman SRL",
            CondicionIva = "RESPONSABLE_INSCRIPTO",
            AlicuotaIIBB = 2.5m
        });

        var obligacion = await _service.LiquidarIngresosBrutosAsync(
            "30722222222", "2026-11", 200000m, DateTime.UtcNow.AddDays(5)); // Deuda: $5.000,00

        string linea = $"{obligacion.Id};2026-12-09;5000.00;BANELCO";

        using var stream1 = new MemoryStream(Encoding.UTF8.GetBytes(linea));
        await _service.ProcesarLoteRendicionAsync(stream1, "LOTE-UNICO-99");

        // Act & Assert: intentar reprocesar el mismo código de lote debe fallar
        using var stream2 = new MemoryStream(Encoding.UTF8.GetBytes(linea));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.ProcesarLoteRendicionAsync(stream2, "LOTE-UNICO-99"));

        Assert.Contains("ya fue procesado anteriormente", ex.Message);
    }

   [Fact]
    public async Task GenerarVepYExportarXml_DebeValidarPermisosYGenerarXmlValido()
    {
        // Arrange
        await _service.RegistrarContribuyenteAsync(new Contribuyente
        {
            Cuit = "30733333333",
            RazonSocial = "Agropecuaria Sur SA",
            CondicionIva = "RESPONSABLE_INSCRIPTO",
            AlicuotaIIBB = 4.0m
        });

        var obligacion = await _service.LiquidarIngresosBrutosAsync(
            "30733333333", "2026-12", 250000m, DateTime.UtcNow.AddDays(15)); // Deuda: $10.000,00

        // 1. Validar que otro contribuyente no puede emitir VEP sobre este CUIT
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _service.GenerarVepAsync(obligacion.Id, "RAPIPAGO", cuitSolicitante: "20111111112", esInspector: false));

        // 2. Generar VEP con el titular real eligiendo canal
        var vep = await _service.GenerarVepAsync(obligacion.Id, "PAGOMISCUENTAS_BANELCO", cuitSolicitante: "30733333333", esInspector: false);
        Assert.StartsWith("VEP-", vep.NumeroVep);
        Assert.Equal("PAGOMISCUENTAS_BANELCO", vep.CanalPago);
        Assert.Equal(10000.00m, vep.ImporteTotal);

        // 3. Exportar a XML y verificar estructura con XDocument
        var xmlString = await _service.ExportarVepXmlAsync(vep.NumeroVep, cuitSolicitante: "30733333333", esInspector: false);
        var doc = XDocument.Parse(xmlString);

        Assert.Equal("VolanteElectronicoPago", doc.Root?.Name.LocalName);
        Assert.Equal(vep.NumeroVep, doc.Root?.Element("NumeroVep")?.Value);
        Assert.Equal("PAGOMISCUENTAS_BANELCO", doc.Root?.Element("CanalRedPago")?.Value);
        Assert.Equal("30733333333", doc.Root?.Element("CuitContribuyente")?.Value);
        Assert.Equal("10000.00", doc.Root?.Element("ImporteTotalAPagar")?.Value);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }
}