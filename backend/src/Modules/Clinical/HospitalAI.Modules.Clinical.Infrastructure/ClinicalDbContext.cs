using HospitalAI.Modules.Clinical.Domain;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Clinical.Infrastructure;

public sealed class ClinicalDbContext(DbContextOptions<ClinicalDbContext> options) : DbContext(options)
{
    public const string Schema = "clinical";

    public DbSet<VisitNote> VisitNotes => Set<VisitNote>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClinicalDbContext).Assembly);
    }
}
