using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExamAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddPdfPriceSetRulesAndClaimRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RulesJson",
                table: "BillingPriceSet",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AdditionalDutiesJson",
                table: "StaffBillingClaim",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedRolesJson",
                table: "StaffBillingClaim",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreditTier",
                table: "StaffBillingClaim",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "over2");

            migrationBuilder.AddColumn<string>(
                name: "CurriculumType",
                table: "StaffBillingClaim",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Non-NEP");

            migrationBuilder.AddColumn<string>(
                name: "ExamHours",
                table: "StaffBillingClaim",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "3h");

            migrationBuilder.AddColumn<string>(
                name: "ProgramLevel",
                table: "StaffBillingClaim",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "UG");

            migrationBuilder.AddColumn<string>(
                name: "CreditTier",
                table: "StaffBillItem",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExamHours",
                table: "StaffBillItem",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MarksTier",
                table: "StaffBillItem",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "RulesJson", table: "BillingPriceSet");
            migrationBuilder.DropColumn(name: "AdditionalDutiesJson", table: "StaffBillingClaim");
            migrationBuilder.DropColumn(name: "AssignedRolesJson", table: "StaffBillingClaim");
            migrationBuilder.DropColumn(name: "CreditTier", table: "StaffBillingClaim");
            migrationBuilder.DropColumn(name: "CurriculumType", table: "StaffBillingClaim");
            migrationBuilder.DropColumn(name: "ExamHours", table: "StaffBillingClaim");
            migrationBuilder.DropColumn(name: "ProgramLevel", table: "StaffBillingClaim");
            migrationBuilder.DropColumn(name: "CreditTier", table: "StaffBillItem");
            migrationBuilder.DropColumn(name: "ExamHours", table: "StaffBillItem");
            migrationBuilder.DropColumn(name: "MarksTier", table: "StaffBillItem");
        }
    }
}

