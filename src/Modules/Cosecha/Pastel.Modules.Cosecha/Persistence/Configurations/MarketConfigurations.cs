using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pastel.Modules.Cosecha.Domain;

namespace Pastel.Modules.Cosecha.Persistence.Configurations;

internal static class AuditedColumns
{
    public static void Map<T>(EntityTypeBuilder<T> builder)
        where T : class, IAudited
    {
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        builder.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class LeadConfiguration : IEntityTypeConfiguration<Lead>
{
    public void Configure(EntityTypeBuilder<Lead> builder)
    {
        builder.ToTable("leads", table =>
        {
            table.HasCheckConstraint("ck_leads_country", "country ~ '^[A-Z]{2}$'");
            table.HasCheckConstraint("ck_leads_language", "language IN ('es', 'en')");
            table.HasCheckConstraint("ck_leads_volume", "estimated_kg_per_week IS NULL OR estimated_kg_per_week >= 0");
        });
        builder.HasKey(x => x.Id).HasName("pk_leads");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.Organization).HasColumnName("organization").HasMaxLength(150).IsRequired();
        builder.Property(x => x.NormalizedName).HasColumnName("normalized_name").HasMaxLength(150).IsRequired();
        builder.Property(x => x.Domain).HasColumnName("domain").HasMaxLength(120);
        builder.Property(x => x.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Country).HasColumnName("country").HasMaxLength(2).IsRequired();
        builder.Property(x => x.City).HasColumnName("city").HasMaxLength(100);
        builder.Property(x => x.Website).HasColumnName("website").HasMaxLength(300);
        builder.Property(x => x.Language).HasColumnName("language").HasMaxLength(2).IsRequired();
        builder.Property(x => x.Source).HasColumnName("source").HasMaxLength(100);
        builder.Property(x => x.EstimatedKgPerWeek).HasColumnName("estimated_kg_per_week").HasPrecision(12, 2);
        builder.Property(x => x.SeasonMonths).HasColumnName("season_months");
        builder.Property(x => x.RequirementCodes).HasColumnName("requirement_codes");
        builder.Property(x => x.RequirementsNote).HasColumnName("requirements_note").HasMaxLength(500);
        builder.Property(x => x.Stage).HasColumnName("stage").HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.LostReason).HasColumnName("lost_reason").HasMaxLength(300);
        builder.Property(x => x.PaymentRisk).HasColumnName("payment_risk").HasConversion<string>().HasMaxLength(8);
        builder.Property(x => x.NextAction).HasColumnName("next_action").HasMaxLength(200);
        builder.Property(x => x.NextActionOn).HasColumnName("next_action_on");
        builder.Property(x => x.Owner).HasColumnName("owner").HasMaxLength(100);
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(2000);
        builder.Property(x => x.IsInbound).HasColumnName("is_inbound");
        builder.Property(x => x.BuyerId).HasColumnName("buyer_id");
        builder.Property(x => x.FairEventId).HasColumnName("fair_event_id");
        AuditedColumns.Map(builder);

        builder.HasOne<Buyer>().WithMany().HasForeignKey(x => x.BuyerId).HasConstraintName("fk_leads_buyers").OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<FairEvent>().WithMany().HasForeignKey(x => x.FairEventId).HasConstraintName("fk_leads_fair_events").OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(x => x.NormalizedName).HasDatabaseName("ix_leads_normalized_name");
        builder.HasIndex(x => x.Domain).HasDatabaseName("ix_leads_domain");
        builder.HasIndex(x => x.Stage).HasDatabaseName("ix_leads_stage");
        builder.HasIndex(x => x.NextActionOn).HasDatabaseName("ix_leads_next_action_on");
    }
}

internal sealed class LeadContactConfiguration : IEntityTypeConfiguration<LeadContact>
{
    public void Configure(EntityTypeBuilder<LeadContact> builder)
    {
        builder.ToTable("lead_contacts", table =>
        {
            table.HasCheckConstraint("ck_lead_contacts_reachable", "email IS NOT NULL OR phone IS NOT NULL OR name <> ''");
            table.HasCheckConstraint("ck_lead_contacts_phone", "phone IS NULL OR phone ~ '^\\+?[0-9]{7,15}$'");
        });
        builder.HasKey(x => x.Id).HasName("pk_lead_contacts");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.LeadId).HasColumnName("lead_id");
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
        builder.Property(x => x.RoleTitle).HasColumnName("role_title").HasMaxLength(100);
        builder.Property(x => x.Email).HasColumnName("email").HasMaxLength(254);
        builder.Property(x => x.EmailIsRole).HasColumnName("email_is_role");
        builder.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(16);
        builder.Property(x => x.EmailBasis).HasColumnName("email_basis").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.PhoneBasis).HasColumnName("phone_basis").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.WhatsAppBasis).HasColumnName("whatsapp_basis").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.BasisSource).HasColumnName("basis_source").HasMaxLength(200);
        builder.Property(x => x.BasisRecordedAt).HasColumnName("basis_recorded_at");
        builder.Property(x => x.IsPrimary).HasColumnName("is_primary");
        builder.Property(x => x.SortOrder).HasColumnName("sort_order");
        builder.Property(x => x.UnsubscribeToken).HasColumnName("unsubscribe_token").HasMaxLength(32).IsRequired();

        builder.HasOne<Lead>().WithMany().HasForeignKey(x => x.LeadId).HasConstraintName("fk_lead_contacts_leads").OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.LeadId).HasDatabaseName("ix_lead_contacts_lead_id");
        builder.HasIndex(x => x.Email).HasDatabaseName("ix_lead_contacts_email");
        builder.HasIndex(x => x.UnsubscribeToken).HasDatabaseName("ux_lead_contacts_unsubscribe_token").IsUnique();
    }
}

internal sealed class LeadActivityConfiguration : IEntityTypeConfiguration<LeadActivity>
{
    public void Configure(EntityTypeBuilder<LeadActivity> builder)
    {
        builder.ToTable("lead_activities");
        builder.HasKey(x => x.Id).HasName("pk_lead_activities");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.LeadId).HasColumnName("lead_id");
        builder.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Channel).HasColumnName("channel").HasConversion<string>().HasMaxLength(12);
        builder.Property(x => x.Outcome).HasColumnName("outcome").HasMaxLength(40);
        builder.Property(x => x.Text).HasColumnName("text").HasMaxLength(2000);
        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.CreatedByName).HasColumnName("created_by_name").HasMaxLength(100);
        builder.HasOne<Lead>().WithMany().HasForeignKey(x => x.LeadId).HasConstraintName("fk_lead_activities_leads").OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.LeadId, x.OccurredAt }).HasDatabaseName("ix_lead_activities_lead_occurred");
    }
}

internal sealed class SuppressionConfiguration : IEntityTypeConfiguration<Suppression>
{
    public void Configure(EntityTypeBuilder<Suppression> builder)
    {
        builder.ToTable("suppressions");
        builder.HasKey(x => x.Id).HasName("pk_suppressions");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.Value).HasColumnName("value").HasMaxLength(254).IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Note).HasColumnName("note").HasMaxLength(300);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.HasIndex(x => x.Value).HasDatabaseName("ux_suppressions_value").IsUnique();
    }
}

internal sealed class OutreachSequenceConfiguration : IEntityTypeConfiguration<OutreachSequence>
{
    public void Configure(EntityTypeBuilder<OutreachSequence> builder)
    {
        builder.ToTable("outreach_sequences");
        builder.HasKey(x => x.Id).HasName("pk_outreach_sequences");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Language).HasColumnName("language").HasMaxLength(2).IsRequired();
        builder.Property(x => x.StepsJson).HasColumnName("steps").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active");
        AuditedColumns.Map(builder);
    }
}

internal sealed class OutreachEnrollmentConfiguration : IEntityTypeConfiguration<OutreachEnrollment>
{
    public void Configure(EntityTypeBuilder<OutreachEnrollment> builder)
    {
        builder.ToTable("outreach_enrollments");
        builder.HasKey(x => x.Id).HasName("pk_outreach_enrollments");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.SequenceId).HasColumnName("sequence_id");
        builder.Property(x => x.LeadId).HasColumnName("lead_id");
        builder.Property(x => x.ContactId).HasColumnName("contact_id");
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(12);
        builder.Property(x => x.StopReason).HasColumnName("stop_reason").HasMaxLength(200);
        builder.Property(x => x.StartedOn).HasColumnName("started_on");
        builder.Property(x => x.NextStep).HasColumnName("next_step");
        builder.Property(x => x.NextDueOn).HasColumnName("next_due_on");
        AuditedColumns.Map(builder);
        builder.HasOne<OutreachSequence>().WithMany().HasForeignKey(x => x.SequenceId).HasConstraintName("fk_outreach_enrollments_sequences").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Lead>().WithMany().HasForeignKey(x => x.LeadId).HasConstraintName("fk_outreach_enrollments_leads").OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<LeadContact>().WithMany().HasForeignKey(x => x.ContactId).HasConstraintName("fk_outreach_enrollments_contacts").OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.SequenceId, x.ContactId }).HasDatabaseName("ux_outreach_enrollments_sequence_contact").IsUnique();
        builder.HasIndex(x => new { x.Status, x.NextDueOn }).HasDatabaseName("ix_outreach_enrollments_due");
    }
}

internal sealed class OutreachMessageConfiguration : IEntityTypeConfiguration<OutreachMessage>
{
    public void Configure(EntityTypeBuilder<OutreachMessage> builder)
    {
        builder.ToTable("outreach_messages");
        builder.HasKey(x => x.Id).HasName("pk_outreach_messages");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.EnrollmentId).HasColumnName("enrollment_id");
        builder.Property(x => x.Step).HasColumnName("step");
        builder.Property(x => x.Channel).HasColumnName("channel").HasConversion<string>().HasMaxLength(12);
        builder.Property(x => x.Outcome).HasColumnName("outcome").HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.At).HasColumnName("at");
        builder.Property(x => x.By).HasColumnName("by");
        builder.HasOne<OutreachEnrollment>().WithMany().HasForeignKey(x => x.EnrollmentId).HasConstraintName("fk_outreach_messages_enrollments").OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.At).HasDatabaseName("ix_outreach_messages_at");
    }
}

internal sealed class SampleConfiguration : IEntityTypeConfiguration<Sample>
{
    public void Configure(EntityTypeBuilder<Sample> builder)
    {
        builder.ToTable("samples", table =>
        {
            table.HasCheckConstraint("ck_samples_kg", "kg > 0");
            table.HasCheckConstraint("ck_samples_cost", "cost_crc IS NULL OR cost_crc >= 0");
        });
        builder.HasKey(x => x.Id).HasName("pk_samples");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.LeadId).HasColumnName("lead_id");
        builder.Property(x => x.Kg).HasColumnName("kg").HasPrecision(12, 2);
        builder.Property(x => x.Courier).HasColumnName("courier").HasMaxLength(80);
        builder.Property(x => x.Tracking).HasColumnName("tracking").HasMaxLength(80);
        builder.Property(x => x.CostCrc).HasColumnName("cost_crc").HasPrecision(18, 2);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(12);
        builder.Property(x => x.RequestedOn).HasColumnName("requested_on");
        builder.Property(x => x.SentOn).HasColumnName("sent_on");
        builder.Property(x => x.ReceivedOn).HasColumnName("received_on");
        builder.Property(x => x.FeedbackOn).HasColumnName("feedback_on");
        builder.Property(x => x.Feedback).HasColumnName("feedback").HasMaxLength(1000);
        AuditedColumns.Map(builder);
        builder.HasOne<Lead>().WithMany().HasForeignKey(x => x.LeadId).HasConstraintName("fk_samples_leads").OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.LeadId).HasDatabaseName("ix_samples_lead_id");
    }
}

internal sealed class QuoteConfiguration : IEntityTypeConfiguration<Quote>
{
    public void Configure(EntityTypeBuilder<Quote> builder)
    {
        builder.ToTable("quotes", table =>
        {
            table.HasCheckConstraint("ck_quotes_currency", "currency IN ('CRC', 'USD')");
            table.HasCheckConstraint("ck_quotes_exchange", "currency = 'CRC' OR exchange_rate > 0");
            table.HasCheckConstraint("ck_quotes_logistics", "logistics_per_kg_crc >= 0");
        });
        builder.HasKey(x => x.Id).HasName("pk_quotes");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.Number).HasColumnName("number");
        builder.Property(x => x.LeadId).HasColumnName("lead_id");
        builder.Property(x => x.Language).HasColumnName("language").HasMaxLength(2).IsRequired();
        builder.Property(x => x.Incoterm).HasColumnName("incoterm").HasConversion<string>().HasMaxLength(4);
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.ExchangeRate).HasColumnName("exchange_rate").HasPrecision(12, 4);
        builder.Property(x => x.LogisticsPerKgCrc).HasColumnName("logistics_per_kg_crc").HasPrecision(18, 2);
        builder.Property(x => x.MinPricePerKgCrc).HasColumnName("min_price_per_kg_crc").HasPrecision(18, 2);
        builder.Property(x => x.ValidUntil).HasColumnName("valid_until");
        builder.Property(x => x.PaymentTerms).HasColumnName("payment_terms").HasMaxLength(300);
        builder.Property(x => x.Place).HasColumnName("place").HasMaxLength(120);
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(12);
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000);
        builder.Property(x => x.OrderId).HasColumnName("order_id");
        AuditedColumns.Map(builder);
        builder.HasOne<Lead>().WithMany().HasForeignKey(x => x.LeadId).HasConstraintName("fk_quotes_leads").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).HasConstraintName("fk_quotes_orders").OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(x => x.Number).HasDatabaseName("ux_quotes_number").IsUnique();
        builder.HasIndex(x => x.LeadId).HasDatabaseName("ix_quotes_lead_id");
    }
}

internal sealed class QuoteLineConfiguration : IEntityTypeConfiguration<QuoteLine>
{
    public void Configure(EntityTypeBuilder<QuoteLine> builder)
    {
        builder.ToTable("quote_lines", table =>
        {
            table.HasCheckConstraint("ck_quote_lines_kg", "kg > 0");
            table.HasCheckConstraint("ck_quote_lines_price", "price_per_kg > 0");
        });
        builder.HasKey(x => x.Id).HasName("pk_quote_lines");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.QuoteId).HasColumnName("quote_id");
        builder.Property(x => x.ProductId).HasColumnName("product_id");
        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Kg).HasColumnName("kg").HasPrecision(12, 2);
        builder.Property(x => x.PricePerKg).HasColumnName("price_per_kg").HasPrecision(18, 2);
        builder.Property(x => x.SortOrder).HasColumnName("sort_order");
        builder.HasOne<Quote>().WithMany().HasForeignKey(x => x.QuoteId).HasConstraintName("fk_quote_lines_quotes").OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).HasConstraintName("fk_quote_lines_products").OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FairEventConfiguration : IEntityTypeConfiguration<FairEvent>
{
    public void Configure(EntityTypeBuilder<FairEvent> builder)
    {
        builder.ToTable("fair_events", table =>
        {
            table.HasCheckConstraint("ck_fair_events_dates", "ends_on >= starts_on");
            table.HasCheckConstraint("ck_fair_events_country", "country ~ '^[A-Z]{2}$'");
        });
        builder.HasKey(x => x.Id).HasName("pk_fair_events");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
        builder.Property(x => x.City).HasColumnName("city").HasMaxLength(100);
        builder.Property(x => x.Country).HasColumnName("country").HasMaxLength(2).IsRequired();
        builder.Property(x => x.StartsOn).HasColumnName("starts_on");
        builder.Property(x => x.EndsOn).HasColumnName("ends_on");
        builder.Property(x => x.Url).HasColumnName("url").HasMaxLength(300);
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000);
        builder.Property(x => x.ChecklistJson).HasColumnName("checklist").HasColumnType("jsonb").IsRequired();
        AuditedColumns.Map(builder);
        builder.HasIndex(x => x.StartsOn).HasDatabaseName("ix_fair_events_starts_on");
    }
}

internal sealed class PriceObservationConfiguration : IEntityTypeConfiguration<PriceObservation>
{
    public void Configure(EntityTypeBuilder<PriceObservation> builder)
    {
        builder.ToTable("price_observations", table =>
        {
            table.HasCheckConstraint("ck_price_observations_price", "price_per_kg > 0");
            table.HasCheckConstraint("ck_price_observations_currency", "currency IN ('CRC', 'USD')");
        });
        builder.HasKey(x => x.Id).HasName("pk_price_observations");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ObservedOn).HasColumnName("observed_on");
        builder.Property(x => x.Channel).HasColumnName("channel").HasMaxLength(60).IsRequired();
        builder.Property(x => x.Place).HasColumnName("place").HasMaxLength(120);
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.PricePerKg).HasColumnName("price_per_kg").HasPrecision(18, 2);
        builder.Property(x => x.Source).HasColumnName("source").HasMaxLength(150);
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(500);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.HasIndex(x => x.ObservedOn).HasDatabaseName("ix_price_observations_observed_on");
    }
}

internal sealed class MarketSettingConfiguration : IEntityTypeConfiguration<MarketSetting>
{
    public void Configure(EntityTypeBuilder<MarketSetting> builder)
    {
        builder.ToTable("market_settings");
        builder.HasKey(x => x.Key).HasName("pk_market_settings");
        builder.Property(x => x.Key).HasColumnName("key").HasMaxLength(20);
        builder.Property(x => x.ValueJson).HasColumnName("value").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        builder.Property(x => x.Version).IsRowVersion();
    }
}

internal sealed class KitLinkConfiguration : IEntityTypeConfiguration<KitLink>
{
    public void Configure(EntityTypeBuilder<KitLink> builder)
    {
        builder.ToTable("kit_links");
        builder.HasKey(x => x.Id).HasName("pk_kit_links");
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.Token).HasColumnName("token").HasMaxLength(43).IsRequired();
        builder.Property(x => x.TokenHash).HasColumnName("token_hash").IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.RevokedAt).HasColumnName("revoked_at");
        builder.HasIndex(x => x.TokenHash).HasDatabaseName("ux_kit_links_token_hash").IsUnique();
    }
}
