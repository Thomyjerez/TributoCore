using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TributoCore.Domain.Entities;
using TributoCore.Infrastructure.Persistence;

namespace TributoCore.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly TributoDbContext _context;
    private readonly IConfiguration _config;

    public AuthController(TributoDbContext context, IConfiguration config)
    {
        _context = context;
        _config = config;
    }

    public record RegistroClaveFiscalRequest(string Cuit, string ClaveFiscal, string Rol = "CONTRIBUYENTE");
    public record LoginClaveFiscalRequest(string Cuit, string ClaveFiscal);

    [HttpPost("registrar")]
    public async Task<IActionResult> Registrar([FromBody] RegistroClaveFiscalRequest req)
    {
        var rolNormalizado = req.Rol.Trim().ToUpperInvariant();
        if (rolNormalizado != "CONTRIBUYENTE" && rolNormalizado != "INSPECTOR")
            return BadRequest(new { error = "El rol debe ser CONTRIBUYENTE o INSPECTOR." });

        if (await _context.UsuariosFiscales.AnyAsync(u => u.Cuit == req.Cuit))
            return Conflict(new { error = "Ya existe una Clave Fiscal registrada para ese CUIT." });

        var usuario = new UsuarioFiscal
        {
            Cuit = req.Cuit.Trim(),
            PasswordHash = HashPassword(req.ClaveFiscal),
            Rol = rolNormalizado
        };

        _context.UsuariosFiscales.Add(usuario);
        await _context.SaveChangesAsync();

        return Ok(new { mensaje = "Clave Fiscal generada correctamente.", usuario.Cuit, usuario.Rol });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginClaveFiscalRequest req)
    {
        var usuario = await _context.UsuariosFiscales
            .FirstOrDefaultAsync(u => u.Cuit == req.Cuit.Trim() && u.Activo);

        if (usuario is null || !VerifyPassword(req.ClaveFiscal, usuario.PasswordHash))
            return Unauthorized(new { error = "CUIT o Clave Fiscal inválidos." });

        var token = GenerarJwt(usuario);
        return Ok(new
        {
            token,
            cuit = usuario.Cuit,
            rol = usuario.Rol,
            expiraEnMinutos = 120
        });
    }

    private string GenerarJwt(UsuarioFiscal usuario)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
            new Claim("cuit", usuario.Cuit),
            new Claim(ClaimTypes.Role, usuario.Rol)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(120),
            signingCredentials: creds
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string HashPassword(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
    }

    private static bool VerifyPassword(string password, string storedHash)
    {
        var partes = storedHash.Split(':');
        if (partes.Length != 2) return false;

        byte[] salt = Convert.FromBase64String(partes[0]);
        byte[] hashOriginal = Convert.FromBase64String(partes[1]);
        byte[] hashIngresado = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);

        return CryptographicOperations.FixedTimeEquals(hashOriginal, hashIngresado);
    }
}