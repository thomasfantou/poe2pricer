namespace Poe2Pricer.Core.Market;

// A limit on all requests to the trade site together: so many at once, then as many as come back
// a minute. The site states one limit for searches and one for fetches and the client keeps both
// (TradeClient.RateLimit), but it was refused with either far from used up, for ten minutes each
// time (22.12.2026): after about 27 requests in a minute, after 31 in three minutes and after 37
// in six and a half. No number per period explains all three; 27 at once and 1.7 more a minute
// does. A refusal of one kind holds them all, and nothing is taken to have come back by then.
public sealed class RequestBudget(int atOnce, double perMinute)
{
    private double left = atOnce;
    private DateTimeOffset counted = DateTimeOffset.MinValue, blockedUntil = DateTimeOffset.MinValue;

    // How long until this many requests may go; zero: now.
    public TimeSpan Wait(DateTimeOffset now, int requests)
    {
        Count(now);
        var due = left >= requests ? now : now + TimeSpan.FromMinutes((requests - left) / perMinute);
        return (due > blockedUntil ? due : blockedUntil) is var free && free > now ? free - now : TimeSpan.Zero;
    }

    public void Sent(DateTimeOffset now)
    {
        Count(now);
        left--;
    }

    public void Refused(DateTimeOffset now, TimeSpan wait)
    {
        Count(now);
        left = Math.Min(left, 0);
        if (now + wait > blockedUntil)
            blockedUntil = now + wait;
    }

    // What has come back since the last time asked.
    private void Count(DateTimeOffset now)
    {
        if (now <= counted)
            return;
        if (counted > DateTimeOffset.MinValue)
            left = Math.Min(atOnce, left + (now - counted).TotalMinutes * perMinute);
        counted = now;
    }
}
