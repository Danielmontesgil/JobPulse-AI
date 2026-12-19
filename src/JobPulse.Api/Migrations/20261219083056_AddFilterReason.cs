using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPulse.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFilterReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FilterReason",
                table: "JobPostings",
                type: "text",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "JobPostings"
                SET "FilterReason" = "Summary", "Summary" = NULL
                WHERE "Summary" = 'Filtered out by tech pre-filter';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "JobPostings"
                SET "Summary" = "FilterReason"
                WHERE "FilterReason" IS NOT NULL AND "Summary" IS NULL;
                """);

            migrationBuilder.DropColumn(
                name: "FilterReason",
                table: "JobPostings");
        }
    }
}
