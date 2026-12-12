using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeDevice.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddRoom2FRoomC : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Rooms",
                columns: new[] { "Id", "FloorId", "Name" },
                values: new object[] { 9, 2, "房間C" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Rooms",
                keyColumn: "Id",
                keyValue: 9);
        }
    }
}
