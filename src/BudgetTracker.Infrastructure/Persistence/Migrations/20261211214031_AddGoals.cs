using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BudgetTracker.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "goal_emails_enabled",
                table: "user_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "goals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cadence = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    window_start = table.Column<DateOnly>(type: "date", nullable: false),
                    window_end = table.Column<DateOnly>(type: "date", nullable: false),
                    limit_cents = table.Column<int>(type: "integer", nullable: false),
                    reward_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    reward_cents = table.Column<int>(type: "integer", nullable: false),
                    celebrated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goals", x => x.id);
                    table.CheckConstraint("ck_goals_amounts", "limit_cents > 0 AND reward_cents >= 0 AND reward_cents < limit_cents");
                    table.CheckConstraint("ck_goals_cadence", "cadence IN ('monthly', 'half-yearly', 'yearly')");
                    table.CheckConstraint("ck_goals_window", "window_end > window_start");
                    table.ForeignKey(
                        name: "fk_goals_user_profile_user_id",
                        column: x => x.user_id,
                        principalTable: "user_profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "goals_user_cadence_window_key",
                table: "goals",
                columns: new[] { "user_id", "cadence", "window_start" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_goals_user_id_window_start_id",
                table: "goals",
                columns: new[] { "user_id", "window_start", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_goals_window_end",
                table: "goals",
                column: "window_end",
                filter: "notified_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "goals");

            migrationBuilder.DropColumn(
                name: "goal_emails_enabled",
                table: "user_profiles");
        }
    }
}
