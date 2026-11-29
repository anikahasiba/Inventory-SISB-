using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SISB.DataAccess;

#nullable disable

namespace SISB.DataAccess.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261129130000_LinkReorderSuggestionToPurchaseOrder")]
    public partial class LinkReorderSuggestionToPurchaseOrder : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PurchaseOrderId",
                table: "ReorderSuggestions",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReorderSuggestions_PurchaseOrderId",
                table: "ReorderSuggestions",
                column: "PurchaseOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_ReorderSuggestions_PurchaseOrders_PurchaseOrderId",
                table: "ReorderSuggestions",
                column: "PurchaseOrderId",
                principalTable: "PurchaseOrders",
                principalColumn: "PurchaseOrderId",
                onDelete: ReferentialAction.SetNull);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ReorderSuggestions_PurchaseOrders_PurchaseOrderId",
                table: "ReorderSuggestions");

            migrationBuilder.DropIndex(
                name: "IX_ReorderSuggestions_PurchaseOrderId",
                table: "ReorderSuggestions");

            migrationBuilder.DropColumn(
                name: "PurchaseOrderId",
                table: "ReorderSuggestions");
        }
    }
}
