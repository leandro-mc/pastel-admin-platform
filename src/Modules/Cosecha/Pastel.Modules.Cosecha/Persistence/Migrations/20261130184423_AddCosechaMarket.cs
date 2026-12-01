using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pastel.Modules.Cosecha.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCosechaMarket : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fair_events",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                    ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                    url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    checklist = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fair_events", x => x.id);
                    table.CheckConstraint("ck_fair_events_country", "country ~ '^[A-Z]{2}$'");
                    table.CheckConstraint("ck_fair_events_dates", "ends_on >= starts_on");
                });

            migrationBuilder.CreateTable(
                name: "kit_links",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    token = table.Column<string>(type: "character varying(43)", maxLength: 43, nullable: false),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kit_links", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "market_settings",
                schema: "cosecha",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    value = table.Column<string>(type: "jsonb", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_market_settings", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "outreach_sequences",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    steps = table.Column<string>(type: "jsonb", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outreach_sequences", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "price_observations",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_on = table.Column<DateOnly>(type: "date", nullable: false),
                    channel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    place = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    price_per_kg = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    source = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_observations", x => x.id);
                    table.CheckConstraint("ck_price_observations_currency", "currency IN ('CRC', 'USD')");
                    table.CheckConstraint("ck_price_observations_price", "price_per_kg > 0");
                });

            migrationBuilder.CreateTable(
                name: "suppressions",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    value = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suppressions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "leads",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    organization = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    domain = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    city = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    website = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    source = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    estimated_kg_per_week = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    season_months = table.Column<int[]>(type: "integer[]", nullable: false),
                    requirement_codes = table.Column<string[]>(type: "text[]", nullable: false),
                    requirements_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    stage = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    lost_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    payment_risk = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    next_action = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    next_action_on = table.Column<DateOnly>(type: "date", nullable: true),
                    owner = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    is_inbound = table.Column<bool>(type: "boolean", nullable: false),
                    buyer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fair_event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_leads", x => x.id);
                    table.CheckConstraint("ck_leads_country", "country ~ '^[A-Z]{2}$'");
                    table.CheckConstraint("ck_leads_language", "language IN ('es', 'en')");
                    table.CheckConstraint("ck_leads_volume", "estimated_kg_per_week IS NULL OR estimated_kg_per_week >= 0");
                    table.ForeignKey(
                        name: "fk_leads_buyers",
                        column: x => x.buyer_id,
                        principalSchema: "cosecha",
                        principalTable: "buyers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_leads_fair_events",
                        column: x => x.fair_event_id,
                        principalSchema: "cosecha",
                        principalTable: "fair_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "lead_activities",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    channel = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    outcome = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_activities", x => x.id);
                    table.ForeignKey(
                        name: "fk_lead_activities_leads",
                        column: x => x.lead_id,
                        principalSchema: "cosecha",
                        principalTable: "leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lead_contacts",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    role_title = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    email_is_role = table.Column<bool>(type: "boolean", nullable: false),
                    phone = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    email_basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    phone_basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    whatsapp_basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    basis_source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    basis_recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    unsubscribe_token = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_contacts", x => x.id);
                    table.CheckConstraint("ck_lead_contacts_phone", "phone IS NULL OR phone ~ '^\\+?[0-9]{7,15}$'");
                    table.CheckConstraint("ck_lead_contacts_reachable", "email IS NOT NULL OR phone IS NOT NULL OR name <> ''");
                    table.ForeignKey(
                        name: "fk_lead_contacts_leads",
                        column: x => x.lead_id,
                        principalSchema: "cosecha",
                        principalTable: "leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quotes",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    incoterm = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    exchange_rate = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    logistics_per_kg_crc = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    min_price_per_kg_crc = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: false),
                    payment_terms = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    place = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quotes", x => x.id);
                    table.CheckConstraint("ck_quotes_currency", "currency IN ('CRC', 'USD')");
                    table.CheckConstraint("ck_quotes_exchange", "currency = 'CRC' OR exchange_rate > 0");
                    table.CheckConstraint("ck_quotes_logistics", "logistics_per_kg_crc >= 0");
                    table.ForeignKey(
                        name: "fk_quotes_leads",
                        column: x => x.lead_id,
                        principalSchema: "cosecha",
                        principalTable: "leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quotes_orders",
                        column: x => x.order_id,
                        principalSchema: "cosecha",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "samples",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kg = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    courier = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    tracking = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    cost_crc = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    requested_on = table.Column<DateOnly>(type: "date", nullable: false),
                    sent_on = table.Column<DateOnly>(type: "date", nullable: true),
                    received_on = table.Column<DateOnly>(type: "date", nullable: true),
                    feedback_on = table.Column<DateOnly>(type: "date", nullable: true),
                    feedback = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_samples", x => x.id);
                    table.CheckConstraint("ck_samples_cost", "cost_crc IS NULL OR cost_crc >= 0");
                    table.CheckConstraint("ck_samples_kg", "kg > 0");
                    table.ForeignKey(
                        name: "fk_samples_leads",
                        column: x => x.lead_id,
                        principalSchema: "cosecha",
                        principalTable: "leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "outreach_enrollments",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lead_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    stop_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    started_on = table.Column<DateOnly>(type: "date", nullable: false),
                    next_step = table.Column<int>(type: "integer", nullable: false),
                    next_due_on = table.Column<DateOnly>(type: "date", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outreach_enrollments", x => x.id);
                    table.ForeignKey(
                        name: "fk_outreach_enrollments_contacts",
                        column: x => x.contact_id,
                        principalSchema: "cosecha",
                        principalTable: "lead_contacts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_outreach_enrollments_leads",
                        column: x => x.lead_id,
                        principalSchema: "cosecha",
                        principalTable: "leads",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_outreach_enrollments_sequences",
                        column: x => x.sequence_id,
                        principalSchema: "cosecha",
                        principalTable: "outreach_sequences",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "quote_lines",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kg = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    price_per_kg = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_lines", x => x.id);
                    table.CheckConstraint("ck_quote_lines_kg", "kg > 0");
                    table.CheckConstraint("ck_quote_lines_price", "price_per_kg > 0");
                    table.ForeignKey(
                        name: "fk_quote_lines_products",
                        column: x => x.product_id,
                        principalSchema: "cosecha",
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_quote_lines_quotes",
                        column: x => x.quote_id,
                        principalSchema: "cosecha",
                        principalTable: "quotes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "outreach_messages",
                schema: "cosecha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    enrollment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    step = table.Column<int>(type: "integer", nullable: false),
                    channel = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outreach_messages", x => x.id);
                    table.ForeignKey(
                        name: "fk_outreach_messages_enrollments",
                        column: x => x.enrollment_id,
                        principalSchema: "cosecha",
                        principalTable: "outreach_enrollments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fair_events_starts_on",
                schema: "cosecha",
                table: "fair_events",
                column: "starts_on");

            migrationBuilder.CreateIndex(
                name: "ux_kit_links_token_hash",
                schema: "cosecha",
                table: "kit_links",
                column: "token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lead_activities_lead_occurred",
                schema: "cosecha",
                table: "lead_activities",
                columns: new[] { "lead_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_lead_contacts_email",
                schema: "cosecha",
                table: "lead_contacts",
                column: "email");

            migrationBuilder.CreateIndex(
                name: "ix_lead_contacts_lead_id",
                schema: "cosecha",
                table: "lead_contacts",
                column: "lead_id");

            migrationBuilder.CreateIndex(
                name: "ux_lead_contacts_unsubscribe_token",
                schema: "cosecha",
                table: "lead_contacts",
                column: "unsubscribe_token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_leads_buyer_id",
                schema: "cosecha",
                table: "leads",
                column: "buyer_id");

            migrationBuilder.CreateIndex(
                name: "ix_leads_domain",
                schema: "cosecha",
                table: "leads",
                column: "domain");

            migrationBuilder.CreateIndex(
                name: "IX_leads_fair_event_id",
                schema: "cosecha",
                table: "leads",
                column: "fair_event_id");

            migrationBuilder.CreateIndex(
                name: "ix_leads_next_action_on",
                schema: "cosecha",
                table: "leads",
                column: "next_action_on");

            migrationBuilder.CreateIndex(
                name: "ix_leads_normalized_name",
                schema: "cosecha",
                table: "leads",
                column: "normalized_name");

            migrationBuilder.CreateIndex(
                name: "ix_leads_stage",
                schema: "cosecha",
                table: "leads",
                column: "stage");

            migrationBuilder.CreateIndex(
                name: "IX_outreach_enrollments_contact_id",
                schema: "cosecha",
                table: "outreach_enrollments",
                column: "contact_id");

            migrationBuilder.CreateIndex(
                name: "ix_outreach_enrollments_due",
                schema: "cosecha",
                table: "outreach_enrollments",
                columns: new[] { "status", "next_due_on" });

            migrationBuilder.CreateIndex(
                name: "IX_outreach_enrollments_lead_id",
                schema: "cosecha",
                table: "outreach_enrollments",
                column: "lead_id");

            migrationBuilder.CreateIndex(
                name: "ux_outreach_enrollments_sequence_contact",
                schema: "cosecha",
                table: "outreach_enrollments",
                columns: new[] { "sequence_id", "contact_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outreach_messages_at",
                schema: "cosecha",
                table: "outreach_messages",
                column: "at");

            migrationBuilder.CreateIndex(
                name: "IX_outreach_messages_enrollment_id",
                schema: "cosecha",
                table: "outreach_messages",
                column: "enrollment_id");

            migrationBuilder.CreateIndex(
                name: "ix_price_observations_observed_on",
                schema: "cosecha",
                table: "price_observations",
                column: "observed_on");

            migrationBuilder.CreateIndex(
                name: "IX_quote_lines_product_id",
                schema: "cosecha",
                table: "quote_lines",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "IX_quote_lines_quote_id",
                schema: "cosecha",
                table: "quote_lines",
                column: "quote_id");

            migrationBuilder.CreateIndex(
                name: "ix_quotes_lead_id",
                schema: "cosecha",
                table: "quotes",
                column: "lead_id");

            migrationBuilder.CreateIndex(
                name: "IX_quotes_order_id",
                schema: "cosecha",
                table: "quotes",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ux_quotes_number",
                schema: "cosecha",
                table: "quotes",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_samples_lead_id",
                schema: "cosecha",
                table: "samples",
                column: "lead_id");

            migrationBuilder.CreateIndex(
                name: "ux_suppressions_value",
                schema: "cosecha",
                table: "suppressions",
                column: "value",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kit_links",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "lead_activities",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "market_settings",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "outreach_messages",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "price_observations",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "quote_lines",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "samples",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "suppressions",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "outreach_enrollments",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "quotes",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "lead_contacts",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "outreach_sequences",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "leads",
                schema: "cosecha");

            migrationBuilder.DropTable(
                name: "fair_events",
                schema: "cosecha");
        }
    }
}
