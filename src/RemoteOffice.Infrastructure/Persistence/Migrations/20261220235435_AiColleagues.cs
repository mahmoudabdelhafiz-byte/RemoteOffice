using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RemoteOffice.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiColleagues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AgentBaseUrl",
                table: "Users",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AgentKeyProtected",
                table: "Users",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsAgent",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AgentBaseUrl",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "AgentKeyProtected",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IsAgent",
                table: "Users");
        }
    }
}
