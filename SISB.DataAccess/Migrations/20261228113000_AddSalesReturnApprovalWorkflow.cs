using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SISB.DataAccess;

namespace SISB.DataAccess.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261228113000_AddSalesReturnApprovalWorkflow")]
    public partial class AddSalesReturnApprovalWorkflow : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ProcessedAt",
                table: "SaleReturns",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "SaleReturns",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RequestedAt",
                table: "SaleReturns",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestedBy",
                table: "SaleReturns",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "SaleReturns",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ProcessedBy",
                table: "SaleReturns",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            // Preserve historical completed returns and backfill their requester/reviewer audit data.
            migrationBuilder.Sql(@"
                UPDATE [SaleReturns]
                SET
                    [RequestedBy] = [ProcessedBy],
                    [RequestedAt] = [ReturnDate],
                    [ProcessedAt] = [ReturnDate],
                    [Status] = N'Approved',
                    [Reason] = COALESCE(NULLIF(LTRIM(RTRIM([Reason])), N''), N'Legacy return; reason was not recorded')
                WHERE [RequestedBy] IS NULL;
            ");

            migrationBuilder.AlterColumn<string>(
                name: "RequestedBy",
                table: "SaleReturns",
                type: "nvarchar(450)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "RequestedAt",
                table: "SaleReturns",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "SaleReturns",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Reason",
                table: "SaleReturns",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SaleReturns_RequestedBy",
                table: "SaleReturns",
                column: "RequestedBy");

            migrationBuilder.AddForeignKey(
                name: "FK_SaleReturns_AspNetUsers_RequestedBy",
                table: "SaleReturns",
                column: "RequestedBy",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Populate the old required processor column before removing the requester field.
            migrationBuilder.Sql(@"
                UPDATE [SaleReturns]
                SET [ProcessedBy] = [RequestedBy]
                WHERE [ProcessedBy] IS NULL;
            ");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleReturns_AspNetUsers_RequestedBy",
                table: "SaleReturns");

            migrationBuilder.DropIndex(
                name: "IX_SaleReturns_RequestedBy",
                table: "SaleReturns");

            migrationBuilder.DropColumn(name: "ProcessedAt", table: "SaleReturns");
            migrationBuilder.DropColumn(name: "RejectionReason", table: "SaleReturns");
            migrationBuilder.DropColumn(name: "RequestedAt", table: "SaleReturns");
            migrationBuilder.DropColumn(name: "RequestedBy", table: "SaleReturns");
            migrationBuilder.DropColumn(name: "Status", table: "SaleReturns");

            migrationBuilder.AlterColumn<string>(
                name: "ProcessedBy",
                table: "SaleReturns",
                type: "nvarchar(450)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Reason",
                table: "SaleReturns",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500);
        }
    }
}
