using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Migrations
{
    /// <inheritdoc />
    public partial class AddShowTimeInfos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SpecialEvent",
                table: "ShowTime");

            migrationBuilder.AddColumn<string>(
                name: "Infos",
                table: "ShowTime",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Infos",
                table: "ShowTime");

            migrationBuilder.AddColumn<string>(
                name: "SpecialEvent",
                table: "ShowTime",
                type: "TEXT",
                nullable: true);
        }
    }
}
