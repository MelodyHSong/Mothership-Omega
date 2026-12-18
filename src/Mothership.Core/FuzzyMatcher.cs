namespace Mothership.Core;

public static class FuzzyMatcher
{
    /// <summary>
    /// Fast subsequence + word-boundary fuzzy match scorer. Returns 0 when not matched.
    /// </summary>
    public static double Score(string query, string title, string? subtitle = null)
    {
        if (string.IsNullOrWhiteSpace(query))
            return 1.0;

        var q = query.Trim();
        var titleScore = ScoreField(q, title) * 1.4;
        var subScore = string.IsNullOrWhiteSpace(subtitle) ? 0.0 : ScoreField(q, subtitle) * 0.65;
        return Math.Max(titleScore, subScore);
    }

    private static double ScoreField(string query, string target)
    {
        if (string.IsNullOrEmpty(target))
            return 0.0;

        if (target.Equals(query, StringComparison.OrdinalIgnoreCase))
            return 120.0;

        if (target.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            return 95.0 - Math.Min(20.0, (target.Length - query.Length) * 0.4);

        var idx = target.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            var boundary = idx == 0 || !char.IsLetterOrDigit(target[idx - 1]);
            return (boundary ? 82.0 : 68.0) - Math.Min(20.0, idx * 0.35);
        }

        // Subsequence match
        int qi = 0;
        double score = 0;
        int consecutive = 0;

        for (int ti = 0; ti < target.Length && qi < query.Length; ti++)
        {
            if (char.ToLowerInvariant(target[ti]) == char.ToLowerInvariant(query[qi]))
            {
                consecutive++;
                score += 6.0 + consecutive * 3.0;
                if (ti == 0 || !char.IsLetterOrDigit(target[ti - 1]) || char.IsUpper(target[ti]))
                    score += 5.0;
                qi++;
            }
            else
            {
                consecutive = 0;
            }
        }

        return qi == query.Length ? Math.Max(1.0, score - target.Length * 0.1) : 0.0;
    }
}
