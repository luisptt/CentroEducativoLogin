using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CentroEducativo.Identity.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMfaChallenges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DesafiosMfa",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Purpose = table.Column<byte>(type: "tinyint", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConsumedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    FailedAttempts = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DesafiosMfa", x => x.Id);
                    table.CheckConstraint("CK_DesafiosMfa_Consumido", "[ConsumedAtUtc] IS NULL OR [ConsumedAtUtc] >= [CreatedAtUtc]");
                    table.CheckConstraint("CK_DesafiosMfa_EstadoTerminal", "NOT ([ConsumedAtUtc] IS NOT NULL AND [RevokedAtUtc] IS NOT NULL)");
                    table.CheckConstraint("CK_DesafiosMfa_Expiracion", "[ExpiresAtUtc] > [CreatedAtUtc]");
                    table.CheckConstraint("CK_DesafiosMfa_Intentos", "[FailedAttempts] >= 0");
                    table.CheckConstraint("CK_DesafiosMfa_Proposito", "[Purpose] IN (1, 2)");
                    table.CheckConstraint("CK_DesafiosMfa_Revocado", "[RevokedAtUtc] IS NULL OR [RevokedAtUtc] >= [CreatedAtUtc]");
                    table.ForeignKey(
                        name: "FK_DesafiosMfa_Usuarios_UserId",
                        column: x => x.UserId,
                        principalTable: "Usuarios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DesafiosMfa_Expiracion",
                table: "DesafiosMfa",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "UX_DesafiosMfa_TokenHash",
                table: "DesafiosMfa",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_DesafiosMfa_Usuario_Activo",
                table: "DesafiosMfa",
                column: "UserId",
                unique: true,
                filter: "[ConsumedAtUtc] IS NULL AND [RevokedAtUtc] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DesafiosMfa");
        }
    }
}
