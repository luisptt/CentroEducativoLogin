using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CentroEducativo.Identity.Api.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserDocumentStorageKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF COL_LENGTH(
                    N'dbo.DocumentosUsuario',
                    N'StorageKey') IS NULL
                BEGIN
                    ALTER TABLE [dbo].[DocumentosUsuario]
                    ADD [StorageKey] varchar(512) NOT NULL
                        CONSTRAINT [DF_DocumentosUsuario_StorageKey]
                        DEFAULT ('');
                END;

                IF EXISTS
                (
                    SELECT 1
                    FROM sys.indexes
                    WHERE object_id =
                        OBJECT_ID(N'dbo.DocumentosUsuario')
                    AND name =
                        N'IX_DocumentosUsuario_StorageKey'
                )
                BEGIN
                    DROP INDEX [IX_DocumentosUsuario_StorageKey]
                    ON [dbo].[DocumentosUsuario];
                END;

                ALTER TABLE [dbo].[DocumentosUsuario]
                ALTER COLUMN [StorageKey]
                    varchar(512) NOT NULL;

                CREATE UNIQUE INDEX
                    [IX_DocumentosUsuario_StorageKey]
                ON [dbo].[DocumentosUsuario] ([StorageKey]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DocumentosUsuario_StorageKey",
                table: "DocumentosUsuario");

            migrationBuilder.DropColumn(
                name: "StorageKey",
                table: "DocumentosUsuario");
        }
    }
}
