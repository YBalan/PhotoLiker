using System.Globalization;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace PhotoLiker.Shared
{
    /// <summary>
    /// What to do when a service of the Internet says "too many requests" (429). Such a service allows only so many requests in a minute (a few for a free key, more for a paid one), and says when to come back:
    /// in a header (<c>Retry-After</c>), or in the answer ("retryDelay": "32s" of Gemini, "Please try again in 20s." of OpenAI). The answer is to wait that long and ask again, as many times as it takes for a phrase,
    /// not to give up after a second or two; only a key that has no quota left at all (it will not have it in a minute) is a failure at once.
    /// </summary>
    public static partial class BusyService
    {
        /// <summary>How many times one request is asked again because the service was busy (after the first wait there may be another, and another).</summary>
        public const int MaxWaits = 8;

        /// <summary>A service that asks for more time than this is not waited for: it is not a limit of a minute but of an hour or a day.</summary>
        public static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(120);

        /// <summary>
        /// How long to wait before asking again after an answer of "too many requests"; null when it is no use (the quota is used up, or the service wants more than <see cref="LongestWait"/>).
        /// <paramref name="waitsSoFar"/> is how many times it has been waited already: the wait the service did not name grows (5, 10, 20, 40 seconds, then a minute).
        /// </summary>
        public static TimeSpan? WaitFor(HttpResponseMessage response, string body, int waitsSoFar) => WaitFor(response.Headers.RetryAfter, body, waitsSoFar);

        /// <summary>The same, for a caller that has the <c>Retry-After</c> header of the answer (null when it has none) and not the answer.</summary>
        public static TimeSpan? WaitFor(RetryConditionHeaderValue? retryAfter, string body, int waitsSoFar)
        {
            // A key with no quota left (the credit is used up, or the day's requests are) is the same a minute later
            if (body.Contains("insufficient_quota", StringComparison.OrdinalIgnoreCase) || body.Contains("PerDay", StringComparison.OrdinalIgnoreCase) || body.Contains("per day", StringComparison.OrdinalIgnoreCase))
                return null;

            var asked = Asked(retryAfter, body);
            if (asked is null)
                return TimeSpan.FromSeconds(Math.Min(60, 5 * Math.Pow(2, Math.Min(waitsSoFar, 4))));

            // A second more than it says: a wait of exactly the time it names is often a hair too short
            return asked > LongestWait ? null : TimeSpan.FromSeconds(Math.Max(1, asked.Value.TotalSeconds + 1));
        }

        private static TimeSpan? Asked(RetryConditionHeaderValue? retryAfter, string body)
        {
            if (retryAfter is { } after)
            {
                if (after.Delta is { } delta)
                    return delta;
                if (after.Date is { } date)
                    return date > DateTimeOffset.UtcNow ? date - DateTimeOffset.UtcNow : TimeSpan.Zero;
            }

            var match = NamedTime().Match(body);
            if (!match.Success)
                return null;

            var seconds = 0.0;
            foreach (Match part in TimePart().Matches(match.Groups["time"].Value))
            {
                var value = double.Parse(part.Groups["n"].Value, CultureInfo.InvariantCulture);
                seconds += part.Groups["unit"].Value.ToLowerInvariant() switch
                {
                    "ms" => value / 1000,
                    "m" => value * 60,
                    "h" => value * 3600,
                    _ => value,
                };
            }

            return TimeSpan.FromSeconds(seconds);
        }

        // "retryDelay": "32s" (Gemini), "Please retry in 32.07s" (Gemini), "Please try again in 1m30s" and "in 350ms" (OpenAI)
        [GeneratedRegex(@"(?:retryDelay""\s*:\s*""|(?:retry|try again) in\s+)(?<time>(?:\d+(?:\.\d+)?\s*(?:ms|s|m|h)\s*)+)", RegexOptions.IgnoreCase)]
        private static partial Regex NamedTime();

        [GeneratedRegex(@"(?<n>\d+(?:\.\d+)?)\s*(?<unit>ms|s|m|h)", RegexOptions.IgnoreCase)]
        private static partial Regex TimePart();
    }
}
