using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PromptShield.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRunFailureReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FailureReason",
                table: "TestRuns",
                type: "TEXT",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FailureReason",
                table: "TestRuns");
        }
    }
}
