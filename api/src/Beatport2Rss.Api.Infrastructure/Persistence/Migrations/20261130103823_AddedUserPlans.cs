using System;

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Beatport2Rss.Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261130103823_AddedUserPlans : Migration
{
    private const string DemoUserPlanId = "019ad8de-73e0-7000-8000-000000000001";
    private const string HiddenUnlimitedUserPlanId = "019ad8de-73e0-7000-8000-000000000002";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "UserPlans",
            schema: "api",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                MaxFeedsPerUser = table.Column<int>(type: "integer", nullable: true),
                MaxSubscriptionsPerFeed = table.Column<int>(type: "integer", nullable: true),
                IsHidden = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserPlans", x => x.Id);
            });

        migrationBuilder.InsertData(
            schema: "api",
            table: "UserPlans",
            columns: ["Id", "CreatedAt", "Name", "MaxFeedsPerUser", "MaxSubscriptionsPerFeed", "IsHidden"],
            values:
            [
                Guid.Parse(DemoUserPlanId),
                new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
                "Demo",
                1,
                10,
                false
            ]);

        migrationBuilder.InsertData(
            schema: "api",
            table: "UserPlans",
            columns: ["Id", "CreatedAt", "Name", "MaxFeedsPerUser", "MaxSubscriptionsPerFeed", "IsHidden"],
            values:
            [
                Guid.Parse(HiddenUnlimitedUserPlanId),
                new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
                "Hidden Unlimited",
                null,
                null,
                true
            ]);

        migrationBuilder.AddColumn<Guid>(
            name: "UserPlanId",
            schema: "api",
            table: "Users",
            type: "uuid",
            nullable: true);

        migrationBuilder.Sql(
            $"""
            UPDATE "api"."Users"
            SET "UserPlanId" = '{DemoUserPlanId}'
            """);

        migrationBuilder.AlterColumn<Guid>(
            name: "UserPlanId",
            schema: "api",
            table: "Users",
            type: "uuid",
            nullable: false,
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Users_UserPlanId",
            schema: "api",
            table: "Users",
            column: "UserPlanId");

        migrationBuilder.AddForeignKey(
            name: "FK_Users_UserPlans_UserPlanId",
            schema: "api",
            table: "Users",
            column: "UserPlanId",
            principalSchema: "api",
            principalTable: "UserPlans",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Users_UserPlans_UserPlanId",
            schema: "api",
            table: "Users");

        migrationBuilder.DropTable(
            name: "UserPlans",
            schema: "api");

        migrationBuilder.DropIndex(
            name: "IX_Users_UserPlanId",
            schema: "api",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "UserPlanId",
            schema: "api",
            table: "Users");
    }
}
