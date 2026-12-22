namespace Poe2Pricer.Core.Market;

// "Only search if a group matches" (TabletProfile.OnlyMatching, WaystoneProfile.OnlyMatching):
// whether an item fits one of a profile's groups and is worth a question to the trade site,
// which allows a few per ten seconds only. Here one group will do; in the profile's conditions,
// its search text and its trade query the groups hold all together (ModGroups).
public static class GroupMatch
{
    // An "and" group matches with every row, an "or" group with any. A "not" group is no match:
    // nearly every item lacks the mods it names. null: no "and" or "or" row to go by.
    // has: the item carries the row's mod with at least its minimum.
    public static bool? AnyMatches<TRule>(this IEnumerable<ModGroup<TRule>> groups, Func<TRule, bool> has)
    {
        var asking = groups.Where(g => g.Kind != GroupKind.Not && g.Rules.Length > 0).ToList();
        return asking.Count == 0 ? null : asking.Any(g => g.Kind == GroupKind.And ? g.Rules.All(has) : g.Rules.Any(has));
    }
}
