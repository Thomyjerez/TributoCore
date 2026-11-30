namespace TributoCore.Domain.Entities;

public class MovimientoPago
{
    public int Id { get; set; }
    public int ObligacionId { get; set; }
    public ObligacionTributaria Obligacion { get; set; } = null!;

    public DateTime FechaPago { get; set; }
    public decimal MontoAbonado { get; set; }
    public string CanalCobro { get; set; } = string.Empty; // RAPIPAGO, VEP, HOMEBANKING
    public string? CodigoLoteRendicion { get; set; } // Para conciliación batch
}