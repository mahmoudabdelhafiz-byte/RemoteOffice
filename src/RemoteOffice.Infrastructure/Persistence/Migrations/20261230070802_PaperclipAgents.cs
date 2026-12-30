using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RemoteOffice.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PaperclipAgents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaperclipAgentId",
                table: "Users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaperclipLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BaseUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    KeyProtected = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CompanyId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CompanyName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ConnectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaperclipLinks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaperclipLinks_TenantId",
                table: "PaperclipLinks",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaperclipLinks");

            migrationBuilder.DropColumn(
                name: "PaperclipAgentId",
                table: "Users");
        }
    }
}
