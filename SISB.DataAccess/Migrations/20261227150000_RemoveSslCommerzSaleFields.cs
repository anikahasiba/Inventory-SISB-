using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SISB.DataAccess;

#nullable disable

namespace SISB.DataAccess.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261227150000_RemoveSslCommerzSaleFields")]
    public partial class RemoveSslCommerzSaleFields : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sales_SslCommerzTranId",
                table: "Sales");

            migrationBuilder.DropColumn(name: "SslCommerzTranId", table: "Sales");
            migrationBuilder.DropColumn(name: "SslCommerzPaymentStatus", table: "Sales");
            migrationBuilder.DropColumn(name: "SslCommerzValidationId", table: "Sales");
            migrationBuilder.DropColumn(name: "SslCommerzBankTranId", table: "Sales");
            migrationBuilder.DropColumn(name: "SslCommerzCardType", table: "Sales");
            migrationBuilder.DropColumn(name: "SslCommerzPaidAt", table: "Sales");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SslCommerzTranId",
                table: "Sales",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SslCommerzPaymentStatus",
                table: "Sales",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SslCommerzValidationId",
                table: "Sales",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SslCommerzBankTranId",
                table: "Sales",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SslCommerzCardType",
                table: "Sales",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SslCommerzPaidAt",
                table: "Sales",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sales_SslCommerzTranId",
                table: "Sales",
                column: "SslCommerzTranId",
                unique: true,
                filter: "[SslCommerzTranId] IS NOT NULL");
        }
    }
}
