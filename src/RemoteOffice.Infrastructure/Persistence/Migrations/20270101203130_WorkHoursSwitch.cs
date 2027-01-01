using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RemoteOffice.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkHoursSwitch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "UseWorkHours",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UseWorkHours",
                table: "Users");
        }
    }
}
