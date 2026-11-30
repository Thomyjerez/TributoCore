namespace TributoCore.Domain.Entities;

public class AuditoriaObligacion
{
    public int Id { get; set; }
    public int ObligacionId { get; set; }
    public string EstadoAnterior { get; set; } = string.Empty;
    public string EstadoNuevo { get; set; } = string.Empty;
    public decimal InteresAnterior { get; set; }
    public decimal InteresNuevo { get; set; }
    public DateTime FechaCambio { get; set; }
}