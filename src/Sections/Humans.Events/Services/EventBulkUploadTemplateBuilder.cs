using Humans.Events.Domain;
using System.Globalization;
using CsvHelper;
using Humans.Base.Csv;
using Humans.Base.Extensions;
using Humans.Events.Services.Dtos;
using NodaTime;
using static Humans.Events.Helpers.EventsTimeHelpers;

namespace Humans.Events.Services;

internal static class EventBulkUploadTemplateBuilder
{
    public static byte[] Build(
        string campName, IReadOnlyList<EventInfo> campEvents, IReadOnlyList<EventCategoryView> categories,
        DateTimeZone? timeZone, LocalDate? gateDate, IClock clock)
    {
        var categoryNames = string.Join(", ", categories.Select(category => category.Name));
        var banner = new[]
        {
            " ─────────────────────────────────────────────────────────────────────────────",
            " ELSEWHERE EVENT GUIDE — Bulk Upload Template",
            " ─────────────────────────────────────────────────────────────────────────────",
            "",
            " HOW TO USE",
            "   1. Fill in new rows leaving Id blank — a new event will be created.",
            "   2. Existing rows already have an Id filled in. You may edit their fields,",
            "      but DO NOT change or delete the Id — that is how we match the event.",
            "      Changing an Id will cause the upload to fail.",
            "   3. To leave an existing event unchanged, keep its row as-is.",
            "      Events not present in the CSV are left untouched.",
            "   4. Save as CSV (UTF-8) before uploading. Columns may be in any order and",
            "      extra columns are ignored — match the column names, not the layout.",
            "      In Excel:   File → Save As → CSV UTF-8 (Comma delimited)",
            "      In Numbers: File → Export To → CSV",
            "",
            " FIELDS",
            "   Id             Leave empty for new events. Do not edit for existing ones.",
            "   Barrio         Informational only — shows which camp this file belongs to. Ignored on upload.",
            "   Status         Informational only — shows the current event status. Ignored on upload.",
            "                  If you upload a row without changing any fields, the status is kept as-is.",
            "                  If you edit fields on an existing event, it will be re-queued for moderation.",
            "   Category       Must match exactly one of the valid categories listed below.",
            "   Date           Format: yyyy-MM-dd  (e.g. 2026-07-08)",
            "   StartTime      Format: HH:mm       (e.g. 09:30)",
            "   DurationMinutes  Integer, 15–480, in 15-minute increments (e.g. 15, 30, 45, 60, 90, 120...).",
            "   IsRecurring    true or false.",
            "   RecurrenceDays  Only used when IsRecurring is true.",
            "                  Space-separated day names: Mon Tue Wed Thu Fri Sat Sun",
            "                  Example: Mon Wed Fri means the event repeats on those days.",
            "",
            " VALID CATEGORIES",
            $"   {categoryNames}",
            "",
            " ─────────────────────────────────────────────────────────────────────────────",
        };
        var nonWithdrawn = campEvents
            .Where(eventRow => eventRow.Status != EventStatus.Withdrawn)
            .OrderByDescending(eventRow => eventRow.SubmittedAt)
            .ToList();
        var records = nonWithdrawn.Select(eventRow => new BulkEventCsvRecord
        {
            Id = eventRow.Id.ToString("D", CultureInfo.InvariantCulture),
            Barrio = campName,
            Status = eventRow.Status.ToString(),
            Title = eventRow.Title,
            Description = eventRow.Description,
            Category = eventRow.CategoryName,
            Date = ToLocalDateTime(eventRow.StartAt, timeZone).ToInvariantDate(),
            StartTime = ToLocalDateTime(eventRow.StartAt, timeZone).ToInvariantTime(),
            DurationMinutes = eventRow.DurationMinutes.ToString(CultureInfo.InvariantCulture),
            LocationNote = eventRow.LocationNote ?? string.Empty,
            Host = eventRow.Host ?? string.Empty,
            IsRecurring = eventRow.IsRecurring ? "true" : "false",
            RecurrenceDays = eventRow.IsRecurring && !string.IsNullOrEmpty(eventRow.RecurrenceDays) && gateDate.HasValue
                ? EventRecurrenceDays.OffsetsToDisplayDays(eventRow.RecurrenceDays, gateDate.Value)
                : string.Empty,
            PriorityRank = eventRow.PriorityRank?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
        }).ToList();
        if (records.Count == 0)
        {
            records.Add(new BulkEventCsvRecord
            {
                Barrio = campName,
                Title = "Example Event",
                Description = "Describe your event here.",
                Category = categories.FirstOrDefault()?.Name ?? "Workshop",
                Date = (gateDate ?? clock.TodayIn(timeZone)).ToInvariantDate(),
                StartTime = "12:00",
                DurationMinutes = "60",
                IsRecurring = "false",
                PriorityRank = "1",
            });
        }

        return Write(banner, records);
    }

    /// <summary>
    /// The admin import's example: the camp upload's columns, a banner for the admin rules (<c>Barrio</c> names the
    /// host camp, <c>Id</c> stays blank) and two rows that import as they stand while the first camp and category
    /// exist. <paramref name="terms"/> puts the banner in the deployment's words.
    /// </summary>
    public static byte[] BuildAdminImportExample(
        IReadOnlyList<string> campNames, IReadOnlyList<EventCategoryView> categories,
        DateTimeZone? timeZone, LocalDate? gateDate, IClock clock, Func<string, string> terms)
    {
        var banner = new[]
        {
            " ─────────────────────────────────────────────────────────────────────────────",
            " {Term:guide-entry} GUIDE — Admin import example",
            " ─────────────────────────────────────────────────────────────────────────────",
            "",
            " HOW TO USE",
            "   1. One row per new {term:guide-entry}. Replace the example rows; keep the header row.",
            "   2. Every row must pass, or nothing is imported and the page lists each row's problems.",
            "   3. Imported {term:guide-entry|other} are approved: they appear in the guide straight away.",
            "   4. Save as CSV (UTF-8). Columns may be in any order and extra columns are ignored.",
            "",
            " FIELDS",
            "   Id             Leave empty. The import only creates new {term:guide-entry|other}.",
            "   Barrio         Required. The host camp's name or slug, as listed below.",
            "   Status         Ignored.",
            "   Category       Must match exactly one of the valid categories listed below.",
            "   Date           Format: yyyy-MM-dd  (e.g. 2026-07-08)",
            "   StartTime      Format: HH:mm       (e.g. 09:30)",
            "   DurationMinutes  Integer, 15–480, in 15-minute increments.",
            "   IsRecurring    true or false.",
            "   RecurrenceDays  Only used when IsRecurring is true. Space-separated: Mon Tue Wed Thu Fri Sat Sun",
            "   PriorityRank   1–100 for the print guide (1 = highest), or empty.",
            "",
            " VALID CATEGORIES",
            $"   {string.Join(", ", categories.Select(category => category.Name))}",
            "",
            " VALID CAMPS",
            $"   {string.Join(", ", campNames)}",
            "",
            " ─────────────────────────────────────────────────────────────────────────────",
        }.Select(line => terms(line));

        var date = (gateDate ?? clock.TodayIn(timeZone)).ToInvariantDate();
        var camp = campNames.FirstOrDefault() ?? "Example Camp";
        var category = categories.FirstOrDefault()?.Name ?? "Workshop";
        var records = new List<BulkEventCsvRecord>
        {
            new()
            {
                Barrio = camp,
                Title = "Intro to Juggling",
                Description = "Bring nothing but curiosity: we provide the balls.",
                Category = category,
                Date = date,
                StartTime = "14:00",
                DurationMinutes = "60",
                IsRecurring = "false",
                PriorityRank = "1",
            },
            new()
            {
                Barrio = camp,
                Title = "Sunset Sound Bath",
                Description = "Lie down and listen.",
                Category = category,
                Date = date,
                StartTime = "19:30",
                DurationMinutes = "90",
                LocationNote = "Behind the dome",
                Host = "Robin",
                IsRecurring = "false",
            },
        };
        return Write(banner, records);
    }

    private static byte[] Write(IEnumerable<string> banner, List<BulkEventCsvRecord> records) =>
        HumansCsv.WriteBytes(
            csv =>
            {
                foreach (var line in banner)
                {
                    csv.WriteComment(line);
                }
                csv.WriteRecords(records);
            },
            // A round-trip data file: injection escaping would prepend apostrophes that come back as data on
            // re-upload, dirtying untouched rows.
            config => config with { Injection = CsvInjection.None, CommentPrefix = '#' });
}
