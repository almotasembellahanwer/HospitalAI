using HospitalAI.Modules.Copilot.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed class AiSettingsConfiguration : IEntityTypeConfiguration<AiSettings>
{
    public void Configure(EntityTypeBuilder<AiSettings> builder)
    {
        builder.ToTable("AiSettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Provider).HasMaxLength(AiSettings.NameMaxLength).IsRequired();
        builder.Property(s => s.Model).HasMaxLength(AiSettings.NameMaxLength).IsRequired();
        builder.HasData(new
        {
            Id = AiSettings.SingletonId,
            Provider = AiSettings.DefaultProvider,
            Model = AiSettings.DefaultModel,
            UpdatedAt = new DateTimeOffset(2026, 12, 27, 0, 0, 0, TimeSpan.Zero),
        });
    }
}

internal sealed class AiAuditLogConfiguration : IEntityTypeConfiguration<AiAuditLog>
{
    public void Configure(EntityTypeBuilder<AiAuditLog> builder)
    {
        builder.ToTable("AiAuditLogs");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Operation).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(a => a.Provider).HasMaxLength(AiSettings.NameMaxLength).IsRequired();
        builder.Property(a => a.Model).HasMaxLength(AiSettings.NameMaxLength).IsRequired();
        builder.Property(a => a.ErrorCode).HasMaxLength(AiAuditLog.ErrorCodeMaxLength);
        builder.HasIndex(a => a.CreatedAt);
    }
}

internal sealed class VisitPassageConfiguration : IEntityTypeConfiguration<VisitPassage>
{
    public void Configure(EntityTypeBuilder<VisitPassage> builder)
    {
        builder.ToTable("VisitPassages");
        builder.HasKey(p => new { p.VisitId, p.EmbeddingModel, p.Section, p.Start });
        builder.Property(p => p.Section).HasConversion<string>().HasMaxLength(VisitPassage.SectionMaxLength);
        builder.Property(p => p.EmbeddingModel).HasMaxLength(VisitPassage.ModelMaxLength);
        builder.Property(p => p.Embedding).HasColumnType($"vector({VisitPassage.Dimensions})").IsRequired();
        builder.HasIndex(p => new { p.PatientId, p.EmbeddingModel });
    }
}
