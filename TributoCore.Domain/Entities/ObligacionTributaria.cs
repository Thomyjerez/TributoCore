namespace TributoCore.Domain.Entities;

public class ObligacionTributaria
{
    public int Id { get; set; }
    public int ContribuyenteId { get; set; }
    public Contribuyente Contribuyente { get; set; } = null!;

    public string TipoImpuesto { get; set; } = string.Empty; // IIBB, INMOBILIARIO, AUTOMOTOR
    public string Periodo { get; set; } = string.Empty; // Formato 2026-11
    public DateTime FechaVencimiento { get; set; }
    public decimal CapitalOriginal { get; set; }
    public decimal InteresAcumulado { get; set; } = 0m;
    public string Estado { get; set; } = "PENDIENTE"; // PENDIENTE, PAGADA, EN_PLAN_PAGO

    public ICollection<MovimientoPago> Pagos { get; set; } = new List<MovimientoPago>();
}