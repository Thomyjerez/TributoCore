namespace TributoCore.Domain.Entities;

public class VolantePago
{
    public int Id { get; set; }
    public string NumeroVep { get; set; } = string.Empty; // ej: VEP-20261202-000001
    public int ObligacionId { get; set; }
    public ObligacionTributaria Obligacion { get; set; } = null!;

    public string CuitContribuyente { get; set; } = string.Empty;
    public string Concepto { get; set; } = string.Empty;
    public decimal ImporteTotal { get; set; }
    public DateTime FechaGeneracion { get; set; }
    public DateTime FechaExpiracion { get; set; }
    public string Estado { get; set; } = "ACTIVO"; // ACTIVO | PAGADO | VENCIDO
}