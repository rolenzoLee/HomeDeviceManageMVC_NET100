using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeDevice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceNetworkTopology : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Brand",
                table: "Devices",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DhcpRangeEnd",
                table: "Devices",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DhcpRangeStart",
                table: "Devices",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LanIpAddress",
                table: "Devices",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LanPrefixLength",
                table: "Devices",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Model",
                table: "Devices",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "Devices",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ParentDeviceId",
                table: "Devices",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UplinkPort",
                table: "Devices",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_ParentDeviceId",
                table: "Devices",
                column: "ParentDeviceId");

            migrationBuilder.AddForeignKey(
                name: "FK_Devices_Devices_ParentDeviceId",
                table: "Devices",
                column: "ParentDeviceId",
                principalTable: "Devices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Devices_Devices_ParentDeviceId",
                table: "Devices");

            migrationBuilder.DropIndex(
                name: "IX_Devices_ParentDeviceId",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Brand",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "DhcpRangeEnd",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "DhcpRangeStart",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "LanIpAddress",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "LanPrefixLength",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Model",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "ParentDeviceId",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "UplinkPort",
                table: "Devices");
        }
    }
}
