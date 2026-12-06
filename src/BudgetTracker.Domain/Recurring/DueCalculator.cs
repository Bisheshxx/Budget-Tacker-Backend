namespace BudgetTracker.Domain.Recurring;

/// <summary>What the Due math needs from a template.</summary>
public sealed record DueTemplate(Guid Id, string Name, bool Active, RecurrenceSchedule Schedule);

/// <summary>A computed Due item: never stored.</summary>
public sealed record DueOccurrence(DueTemplate Template, DateOnly OccurrenceDate);

/// <summary>Port of <c>computeDue</c> in the frontend's <c>due.ts</c>.</summary>
public static class DueCalculator
{
    /// <summary>
    /// The Due occurrences, sorted by date then template name: active templates' dates in
    /// [<paramref name="windowStart"/>, <paramref name="today"/>] that have no resolved (confirmed or skipped) occurrence.
    /// </summary>
    public static IReadOnlyList<DueOccurrence> Compute(
        IEnumerable<DueTemplate> templates,
        DateOnly windowStart,
        DateOnly today,
        IEnumerable<(Guid TemplateId, DateOnly Date)> resolved)
    {
        var resolvedKeys = resolved.ToHashSet();
        var due = new List<DueOccurrence>();

        foreach (var template in templates.Where(t => t.Active))
        {
            foreach (var date in RecurrenceCalculator.OccurrencesThrough(template.Schedule, windowStart, today))
            {
                if (!resolvedKeys.Contains((template.Id, date)))
                {
                    due.Add(new DueOccurrence(template, date));
                }
            }
        }

        return due
            .OrderBy(d => d.OccurrenceDate)
            .ThenBy(d => d.Template.Name, StringComparer.InvariantCulture)
            .ToList();
    }
}
