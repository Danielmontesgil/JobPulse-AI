using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JobPulse.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddJobClassification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClassifiedAt",
                table: "JobPostings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CloudProvider",
                table: "JobPostings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MatchScore",
                table: "JobPostings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "MissingSkills",
                table: "JobPostings",
                type: "text[]",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresGerman",
                table: "JobPostings",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Summary",
                table: "JobPostings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "TechStack",
                table: "JobPostings",
                type: "text[]",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClassifiedAt",
                table: "JobPostings");

            migrationBuilder.DropColumn(
                name: "CloudProvider",
                table: "JobPostings");

            migrationBuilder.DropColumn(
                name: "MatchScore",
                table: "JobPostings");

            migrationBuilder.DropColumn(
                name: "MissingSkills",
                table: "JobPostings");

            migrationBuilder.DropColumn(
                name: "RequiresGerman",
                table: "JobPostings");

            migrationBuilder.DropColumn(
                name: "Summary",
                table: "JobPostings");

            migrationBuilder.DropColumn(
                name: "TechStack",
                table: "JobPostings");
        }
    }
}
