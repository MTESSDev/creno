namespace Creno.Api.Common.Scheduling;

/// <summary>Intervalle semi-ouvert [Start, End) exprimé en instants (UTC par convention).</summary>
public readonly record struct TimeRange(DateTimeOffset Start, DateTimeOffset End)
{
    public TimeSpan Duration => End - Start;

    public bool Overlaps(TimeRange other) => Start < other.End && End > other.Start;

    public bool Contains(TimeRange other) => Start <= other.Start && End >= other.End;

    public TimeRange Expand(TimeSpan before, TimeSpan after) => new(Start - before, End + after);
}
