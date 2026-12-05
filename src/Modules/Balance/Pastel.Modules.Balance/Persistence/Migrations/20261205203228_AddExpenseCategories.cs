using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pastel.Modules.Balance.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddExpenseCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "category_code",
                schema: "balance",
                table: "expenses",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "otros");

            migrationBuilder.CreateTable(
                name: "expense_categories",
                schema: "balance",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    sort_order = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_expense_categories", x => x.code);
                    table.CheckConstraint("ck_expense_categories_code_format", "code ~ '^[a-z]{3,24}$'");
                });

            // Datos de referencia: las categorías van antes de la clave foránea, porque los gastos existentes quedan en «otros».
            migrationBuilder.Sql("""
                INSERT INTO balance.expense_categories (code, name, sort_order)
                VALUES
                ('comida', 'Comida y bebida', 1),
                ('transporte', 'Transporte', 2),
                ('alojamiento', 'Alojamiento', 3),
                ('supermercado', 'Supermercado', 4),
                ('servicios', 'Servicios y hogar', 5),
                ('ocio', 'Ocio y salidas', 6),
                ('salud', 'Salud', 7),
                ('compras', 'Compras', 8),
                ('otros', 'Otros', 9);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_expenses_category_code",
                schema: "balance",
                table: "expenses",
                column: "category_code");

            migrationBuilder.AddForeignKey(
                name: "FK_expenses_expense_categories_category_code",
                schema: "balance",
                table: "expenses",
                column: "category_code",
                principalSchema: "balance",
                principalTable: "expense_categories",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_expenses_expense_categories_category_code",
                schema: "balance",
                table: "expenses");

            migrationBuilder.DropTable(
                name: "expense_categories",
                schema: "balance");

            migrationBuilder.DropIndex(
                name: "IX_expenses_category_code",
                schema: "balance",
                table: "expenses");

            migrationBuilder.DropColumn(
                name: "category_code",
                schema: "balance",
                table: "expenses");
        }
    }
}
