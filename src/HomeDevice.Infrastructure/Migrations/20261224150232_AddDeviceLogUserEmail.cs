using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeDevice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceLogUserEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "UserEmail",
                table: "DeviceLogs",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UserEmail",
                table: "DeviceLogs");
        }
    }
}
