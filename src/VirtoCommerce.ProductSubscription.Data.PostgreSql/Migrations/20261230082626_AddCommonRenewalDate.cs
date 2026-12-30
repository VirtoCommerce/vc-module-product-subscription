using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VirtoCommerce.ProductSubscription.Data.PostgreSql.Migrations
{
    /// <inheritdoc />
    public partial class AddCommonRenewalDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MinTermDays",
                table: "SubscriptionPlan",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RenewalDay",
                table: "SubscriptionPlan",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RenewalMonth",
                table: "SubscriptionPlan",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinTermDays",
                table: "ProductSubscription",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RenewalDay",
                table: "ProductSubscription",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RenewalMonth",
                table: "ProductSubscription",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MinTermDays",
                table: "SubscriptionPlan");

            migrationBuilder.DropColumn(
                name: "RenewalDay",
                table: "SubscriptionPlan");

            migrationBuilder.DropColumn(
                name: "RenewalMonth",
                table: "SubscriptionPlan");

            migrationBuilder.DropColumn(
                name: "MinTermDays",
                table: "ProductSubscription");

            migrationBuilder.DropColumn(
                name: "RenewalDay",
                table: "ProductSubscription");

            migrationBuilder.DropColumn(
                name: "RenewalMonth",
                table: "ProductSubscription");
        }
    }
}
