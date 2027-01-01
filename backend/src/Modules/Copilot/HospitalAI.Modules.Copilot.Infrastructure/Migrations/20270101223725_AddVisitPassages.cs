using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

namespace HospitalAI.Modules.Copilot.Infrastructure.Migrations
{
    public partial class AddVisitPassages : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:vector", ",,");

            migrationBuilder.CreateTable(
                name: "VisitPassages",
                schema: "copilot",
                columns: table => new
                {
                    VisitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Section = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Start = table.Column<int>(type: "integer", nullable: false),
                    EmbeddingModel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PatientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Length = table.Column<int>(type: "integer", nullable: false),
                    Embedding = table.Column<Vector>(type: "vector(1024)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitPassages", x => new { x.VisitId, x.EmbeddingModel, x.Section, x.Start });
                });

            migrationBuilder.CreateIndex(
                name: "IX_VisitPassages_PatientId_EmbeddingModel",
                schema: "copilot",
                table: "VisitPassages",
                columns: new[] { "PatientId", "EmbeddingModel" });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VisitPassages",
                schema: "copilot");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:vector", ",,");
        }
    }
}
