# Project rules

## The trade site (pathofexile.com/api/trade2): never send requests in bursts

The site limits requests per IP address. A block hits the user's own connection, so the app's
live prices and `Alt+D` stop working too. These rules cover every request made from this
machine outside the running app: scripts, curl, one-off checks, research and subagents.

**What went wrong on 2026-12-22:** a survey script sent 5 searches and 15 fetches in 16 seconds.
It was under every limit the site states, and was still refused: HTTP 429, wait 600 seconds. Its
limiter only waited when close to a limit, so it started with a burst. A second run at one request
every 5 seconds was refused as well, after 31 requests in 3 minutes, with only 8 of 30 searches and
23 of 50 fetches used. The refusals came after about 27 (test runs included) and 31 requests,
searches and fetches together. The second said `Rate limit exceeded`, `Retry-After: 600`, without any
`X-Rate-Limit` header; the first was not saved. So there seems to be a limit on the total that the
site does not state, and the stated ones are not a safe budget.

The rule made of that, 25 requests in any 5 minutes, was too loose: a third survey kept to it and was
refused all the same (16:22), after 37 requests in 6.5 minutes, 20 of them in the last 5. No number
per period explains all three refusals. What does: about 27 requests at once, and about 1.7 more for
every minute that passes. That is worked out from three refusals only; if there is another one,
check it against the times of the saved responses and correct this.

1. **Try without the site first.** Look in `data/`, in responses already saved, and in the
   poe.ninja prices the app caches in `%LOCALAPPDATA%\poe2pricer\ninja`.
2. **Ask the user before sending anything**, even a single test request. Say how many requests, how
   long it takes, and that a block is possible. Ask for the smallest sample that answers the
   question.
3. **One request at a time, at least 5 seconds between any two**, searches and fetches alike, from
   the very first one. No parallel requests. **A budget of 25 requests, which refills at 1.5 a
   minute**: 25 in a row after 17 quiet minutes, 10 after 7, and after a block only what has
   refilled since. Before sending, count what was sent in the last 30 minutes; test runs, other
   scripts and other sessions count too. Within the budget do not go slower than this: the user wants
   research to get done.
4. **Stop at the first answer that is not 200.** Save its status, all headers and body, and tell
   the user. No automatic retry. After the wait is over, resume only if the user agrees.
5. **Save every response**, so that nothing is asked for twice.
6. **Tests never use the network.** Use `tests/Poe2Pricer.Tests/FakeTradeSite.cs`.
7. **App code asks the site only through `TradeClient`**, never around its limits and cache.

Limits the site stated on 2026-12-22 (requests : seconds). Read the `X-Rate-Limit-Ip` header for
the current ones:

- search: 5:10, 15:60, 30:300, 600:21600
- fetch: 12:4, 16:12, 50:300, 1000:21600
