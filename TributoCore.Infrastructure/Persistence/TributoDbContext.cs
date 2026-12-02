using Microsoft.EntityFrameworkCore;
using TributoCore.Domain.Entities;

namespace TributoCore.Infrastructure.Persistence;

public class TributoDbContext : DbContext
{
    public TributoDbContext(DbContextOptions<TributoDbContext> options) : base(options) { }

    public DbSet<Contribuyente> Contribuyentes => Set<Contribuyente>();
    public DbSet<ObligacionTributaria> ObligacionesTributarias => Set<ObligacionTributaria>();
    public DbSet<MovimientoPago> MovimientosPagos => Set<MovimientoPago>();
    public DbSet<AuditoriaObligacion> AuditoriasObligaciones => Set<AuditoriaObligacion>();
    public DbSet<UsuarioFiscal> UsuariosFiscales => Set<UsuarioFiscal>();
    public DbSet<VolantePago> VolantesPago => Set<VolantePago>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Contribuyente>()
            .HasIndex(c => c.Cuit)
            .IsUnique();

        modelBuilder.Entity<Contribuyente>()
            .Property(c => c.AlicuotaIIBB)
            .HasPrecision(5, 2);

        modelBuilder.Entity<ObligacionTributaria>(entity =>
        {
            entity.Property(o => o.CapitalOriginal).HasPrecision(18, 2);
            entity.Property(o => o.InteresAcumulado).HasPrecision(18, 2);
        });

        modelBuilder.Entity<MovimientoPago>()
            .Property(p => p.MontoAbonado)
            .HasPrecision(18, 2);

        modelBuilder.Entity<AuditoriaObligacion>(entity =>
        {
            entity.Property(a => a.InteresAnterior).HasPrecision(18, 2);
            entity.Property(a => a.InteresNuevo).HasPrecision(18, 2);
        });

        modelBuilder.Entity<UsuarioFiscal>()
            .HasIndex(u => u.Cuit)
            .IsUnique();

        modelBuilder.Entity<VolantePago>(entity =>
        {
            entity.HasIndex(v => v.NumeroVep).IsUnique();
            entity.Property(v => v.ImporteTotal).HasPrecision(18, 2);
        });
    }
}