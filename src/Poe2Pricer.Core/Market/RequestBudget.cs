namespace Poe2Pricer.Core.Market;

// A limit on all requests to the trade site together. The site states one for searches and one
// for fetches and the client keeps both (TradeClient.RateLimit), but it was refused with either
// far from used up, twice at about 30 requests of both kinds within minutes, for ten minutes
// each time (22.12.2026). So all of them count here, and a refusal of one kind holds them all:
// asking on while refused is what a block is made longer for.
public sealed class RequestBudget(int max, TimeSpan period)
{
    private readonly Queue<DateTimeOffset> sent = [];
    private DateTimeOffset blockedUntil = DateTimeOffset.MinValue;

    // How long until this many requests may go; zero: now.
    public TimeSpan Wait(DateTimeOffset now, int requests)
    {
        while (sent.Count > 0 && now - sent.Peek() >= period)
            sent.Dequeue();
        int over = sent.Count + requests - max;
        var due = over > 0 ? sent.ElementAt(Math.Min(over, sent.Count) - 1) + period : now;
        return (due > blockedUntil ? due : blockedUntil) is var free && free > now ? free - now : TimeSpan.Zero;
    }

    public void Sent(DateTimeOffset now) => sent.Enqueue(now);

    public void Refused(DateTimeOffset now, TimeSpan wait)
    {
        if (now + wait > blockedUntil)
            blockedUntil = now + wait;
    }
}
