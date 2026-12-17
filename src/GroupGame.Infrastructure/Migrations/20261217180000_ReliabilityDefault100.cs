using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupGame.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ReliabilityDefault100 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Исправляет существующих пользователей, созданных до появления надёжности:
            // колонка была добавлена со значением по умолчанию 0 вместо стартовых 100.
            migrationBuilder.Sql("UPDATE \"Users\" SET \"Reliability\" = 100 WHERE \"Reliability\" = 0;");

            migrationBuilder.AlterColumn<int>(
                name: "Reliability",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 100,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Reliability",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldDefaultValue: 100);
        }
    }
}
