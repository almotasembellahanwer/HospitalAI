using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HospitalAI.Modules.Copilot.Infrastructure.Migrations
{
    public partial class UseUnslothByDefault : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE copilot."AiSettings"
                SET "Provider" = 'unsloth', "Model" = 'unsloth/Qwen3.5-4B-GGUF'
                WHERE "Provider" = 'ollama' AND "Model" = 'qwen2.5:7b' AND "UpdatedById" IS NULL;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE copilot."AiSettings"
                SET "Provider" = 'ollama', "Model" = 'qwen2.5:7b'
                WHERE "Provider" = 'unsloth' AND "Model" = 'unsloth/Qwen3.5-4B-GGUF' AND "UpdatedById" IS NULL;
                """);
        }
    }
}