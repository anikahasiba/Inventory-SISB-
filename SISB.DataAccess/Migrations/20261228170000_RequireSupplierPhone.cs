using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SISB.DataAccess;

namespace SISB.DataAccess.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261228170000_RequireSupplierPhone")]
    public partial class RequireSupplierPhone : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Do not fabricate contact data. Stop with a clear message if existing
            // suppliers still have NULL phone values; fill those with verified numbers first.
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM [Suppliers] WHERE [Phone] IS NULL)
                BEGIN
                    THROW 51000, 'Cannot require Supplier.Phone while NULL values exist. Update each supplier with its verified phone number, then rerun the migration.', 1;
                END;
            ");

            migrationBuilder.AlterColumn<string>(
                name: "Phone",
                table: "Suppliers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldNullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Phone",
                table: "Suppliers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);
        }
    }
}
