using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPulse.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddQueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_JobPostings_ClassifiedAt",
                table: "JobPostings",
                column: "ClassifiedAt",
                filter: "\"ClassifiedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_JobPostings_MatchScore_PublishedAt",
                table: "JobPostings",
                columns: new[] { "MatchScore", "PublishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_JobPostings_NotifiedAt",
                table: "JobPostings",
                column: "NotifiedAt",
                filter: "\"NotifiedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_JobPostings_ClassifiedAt",
                table: "JobPostings");

            migrationBuilder.DropIndex(
                name: "IX_JobPostings_MatchScore_PublishedAt",
                table: "JobPostings");

            migrationBuilder.DropIndex(
                name: "IX_JobPostings_NotifiedAt",
                table: "JobPostings");
        }
    }
}
