using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TributoCore.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVolantesPago : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VolantesPago",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    NumeroVep = table.Column<string>(type: "text", nullable: false),
                    ObligacionId = table.Column<int>(type: "integer", nullable: false),
                    CuitContribuyente = table.Column<string>(type: "text", nullable: false),
                    Concepto = table.Column<string>(type: "text", nullable: false),
                    ImporteTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FechaGeneracion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FechaExpiracion = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Estado = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VolantesPago", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VolantesPago_ObligacionesTributarias_ObligacionId",
                        column: x => x.ObligacionId,
                        principalTable: "ObligacionesTributarias",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VolantesPago_NumeroVep",
                table: "VolantesPago",
                column: "NumeroVep",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VolantesPago_ObligacionId",
                table: "VolantesPago",
                column: "ObligacionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VolantesPago");
        }
    }
}
