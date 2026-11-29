using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SepetMarket.Migrations
{
    /// <inheritdoc />
    public partial class AddWeighableAndDecimalStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "Quantity",
                table: "StockMovements",
                type: "decimal(18,3)",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<decimal>(
                name: "PreviousStock",
                table: "StockMovements",
                type: "decimal(18,3)",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<decimal>(
                name: "NewStock",
                table: "StockMovements",
                type: "decimal(18,3)",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.Sql(@"
                IF COL_LENGTH(N'Sales', N'CustomerId') IS NULL
                    ALTER TABLE [Sales] ADD [CustomerId] int NULL;
                IF COL_LENGTH(N'Sales', N'SaleNote') IS NULL
                    ALTER TABLE [Sales] ADD [SaleNote] nvarchar(500) NULL;
                IF COL_LENGTH(N'Sales', N'SplitDetails') IS NULL
                    ALTER TABLE [Sales] ADD [SplitDetails] nvarchar(max) NULL;
            ");

            migrationBuilder.AlterColumn<decimal>(
                name: "Quantity",
                table: "SaleItems",
                type: "decimal(18,3)",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<decimal>(
                name: "StockQuantity",
                table: "Products",
                type: "decimal(18,3)",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<decimal>(
                name: "CriticalStockLevel",
                table: "Products",
                type: "decimal(18,3)",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.Sql(@"
                IF COL_LENGTH(N'Products', N'IsWeighable') IS NULL
                    ALTER TABLE [Products] ADD [IsWeighable] bit NOT NULL CONSTRAINT [DF_Products_IsWeighable] DEFAULT CAST(0 AS bit);
                IF COL_LENGTH(N'Products', N'QuickSaleOrder') IS NULL
                    ALTER TABLE [Products] ADD [QuickSaleOrder] int NOT NULL CONSTRAINT [DF_Products_QuickSaleOrder] DEFAULT 0;
            ");

            migrationBuilder.Sql(@"
                IF OBJECT_ID(N'[Customers]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [Customers] (
                        [Id] int NOT NULL IDENTITY,
                        [FullName] nvarchar(120) NOT NULL,
                        [Phone] nvarchar(30) NULL,
                        [Address] nvarchar(250) NULL,
                        [CurrentDebt] decimal(18,2) NOT NULL,
                        [TotalPaid] decimal(18,2) NOT NULL,
                        [CreditLimit] decimal(18,2) NOT NULL,
                        [Note] nvarchar(250) NULL,
                        [StoreId] int NOT NULL,
                        [CreatedAt] datetime2 NOT NULL,
                        [UpdatedAt] datetime2 NULL,
                        [IsActive] bit NOT NULL,
                        CONSTRAINT [PK_Customers] PRIMARY KEY ([Id])
                    );
                END;

                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Sales_CustomerId' AND object_id = OBJECT_ID(N'[Sales]'))
                    CREATE INDEX [IX_Sales_CustomerId] ON [Sales] ([CustomerId]);

                IF OBJECT_ID(N'[FK_Sales_Customers_CustomerId]', N'F') IS NULL
                    ALTER TABLE [Sales] ADD CONSTRAINT [FK_Sales_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE SET NULL;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sales_Customers_CustomerId",
                table: "Sales");

            migrationBuilder.DropTable(
                name: "Customers");

            migrationBuilder.DropIndex(
                name: "IX_Sales_CustomerId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "SaleNote",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "SplitDetails",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "IsWeighable",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "QuickSaleOrder",
                table: "Products");

            migrationBuilder.AlterColumn<int>(
                name: "Quantity",
                table: "StockMovements",
                type: "int",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,3)");

            migrationBuilder.AlterColumn<int>(
                name: "PreviousStock",
                table: "StockMovements",
                type: "int",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,3)");

            migrationBuilder.AlterColumn<int>(
                name: "NewStock",
                table: "StockMovements",
                type: "int",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,3)");

            migrationBuilder.AlterColumn<int>(
                name: "Quantity",
                table: "SaleItems",
                type: "int",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,3)");

            migrationBuilder.AlterColumn<int>(
                name: "StockQuantity",
                table: "Products",
                type: "int",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,3)");

            migrationBuilder.AlterColumn<int>(
                name: "CriticalStockLevel",
                table: "Products",
                type: "int",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,3)");
        }
    }
}
