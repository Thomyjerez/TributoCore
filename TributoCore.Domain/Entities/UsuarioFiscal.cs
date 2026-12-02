namespace TributoCore.Domain.Entities;

public class UsuarioFiscal
{
    public int Id { get; set; }
    public string Cuit { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Rol { get; set; } = "CONTRIBUYENTE"; // CONTRIBUYENTE | INSPECTOR
    public bool Activo { get; set; } = true;
    public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;
}