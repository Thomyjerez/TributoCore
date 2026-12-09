using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TributoCore.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCanalPagoVep : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CanalPago",
                table: "VolantesPago",
                type: "text",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CanalPago",
                table: "VolantesPago");
        }
    }
}
