using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TurneroApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddClaveIntegracion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "clave_integracion",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SucursalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Proveedor = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ClaveHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Ultimos4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    FechaCreacionUtc = table.Column<DateTime>(type: "timestamptz", nullable: false),
                    UltimoUsoUtc = table.Column<DateTime>(type: "timestamptz", nullable: true),
                    RevocadaUtc = table.Column<DateTime>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_clave_integracion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_clave_integracion_sucursales_SucursalId",
                        column: x => x.SucursalId,
                        principalTable: "sucursales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_clave_integracion_ClaveHash",
                table: "clave_integracion",
                column: "ClaveHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_clave_integracion_SucursalId_Proveedor",
                table: "clave_integracion",
                columns: new[] { "SucursalId", "Proveedor" },
                unique: true,
                filter: "\"RevocadaUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "clave_integracion");
        }
    }
}
