using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPulse.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddClassificationFailures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ClassificationFailures",
                table: "JobPostings",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClassificationFailures",
                table: "JobPostings");
        }
    }
}
