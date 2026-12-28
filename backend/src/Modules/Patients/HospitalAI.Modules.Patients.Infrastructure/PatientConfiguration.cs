using HospitalAI.Modules.Patients.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalAI.Modules.Patients.Infrastructure;

internal sealed class PatientConfiguration : IEntityTypeConfiguration<Patient>
{
    public void Configure(EntityTypeBuilder<Patient> builder)
    {
        builder.ToTable("Patients");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Mrn).HasMaxLength(Patient.MrnMaxLength).IsRequired();
        builder.HasIndex(p => p.Mrn).IsUnique();
        builder.Property(p => p.FirstName).HasMaxLength(Patient.NameMaxLength).IsRequired();
        builder.Property(p => p.LastName).HasMaxLength(Patient.NameMaxLength).IsRequired();
        builder.Property(p => p.DateOfBirth).IsRequired();
        builder.Property(p => p.Sex).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(p => p.Phone).HasMaxLength(Patient.PhoneMaxLength);
        builder.Property(p => p.Allergies).IsRequired();
        builder.Property(p => p.ChronicConditions).IsRequired();
        builder.Property(p => p.CreatedAt).IsRequired();
        builder.Property(p => p.Version).IsRowVersion();
    }
}
