namespace TributoCore.Domain.Entities;

public class Contribuyente
{
    public int Id { get; set; }
    public string Cuit { get; set; } = string.Empty; 
    public string RazonSocial { get; set; } = string.Empty;
    public string CondicionIva { get; set; } = "RESPONSABLE_INSCRIPTO"; 
    public decimal AlicuotaIIBB { get; set; } 
    public bool Activo { get; set; } = true;
    public DateTime FechaAlta { get; set; } = DateTime.UtcNow;

    public ICollection<ObligacionTributaria> Obligaciones { get; set; } = new List<ObligacionTributaria>();
}