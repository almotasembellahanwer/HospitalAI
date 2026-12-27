using HospitalAI.Modules.Clinical.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalAI.Modules.Clinical.Infrastructure;

internal sealed class VisitNoteConfiguration : IEntityTypeConfiguration<VisitNote>
{
    public void Configure(EntityTypeBuilder<VisitNote> builder)
    {
        builder.ToTable("VisitNotes");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();
        builder.Property(v => v.RawNotes).HasMaxLength(VisitNote.TextMaxLength).IsRequired();
        builder.Property(v => v.Subjective).HasMaxLength(VisitNote.TextMaxLength).IsRequired();
        builder.Property(v => v.Objective).HasMaxLength(VisitNote.TextMaxLength).IsRequired();
        builder.Property(v => v.Assessment).HasMaxLength(VisitNote.TextMaxLength).IsRequired();
        builder.Property(v => v.Plan).HasMaxLength(VisitNote.TextMaxLength).IsRequired();
        builder.Property(v => v.Status).HasConversion<string>().HasMaxLength(10).IsRequired();
        builder.Property(v => v.AiModel).HasMaxLength(VisitNote.AiModelMaxLength);
        builder.HasIndex(v => new { v.PatientId, v.CreatedAt });

        // Npgsql maps a uint row version to the xmin system column.
        // Source: https://www.npgsql.org/efcore/modeling/concurrency.html
        builder.Property(v => v.Version).IsRowVersion();
    }
}
