using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EOffice.Mock.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentIndexError : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IndexError",
                table: "Documents",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IndexError",
                table: "Documents");
        }
    }
}
