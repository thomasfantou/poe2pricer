using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Gear;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Ui.ViewModels;

// The "Gear" tab: for each item type every mod it can roll, and from which tier in the game the
// mod is marked S or A at the tooltip, on a magic and on a rare item (GearSettings). A choice
// counts and is saved at once, like the language: there is no profile to finish first.
public sealed class GearViewModel : ObservableObject
{
    private readonly Action<GearSettings> store;
    private readonly Action<StatusMessage> report;
    private GearSettings settings;
    private GearClass selected;
    private IReadOnlyList<GearRowViewModel> rows = [];
    private bool loading;

    // store: writes the tab's settings; the program writes them into settings.json without
    // touching what else stands there.
    public GearViewModel(GearSettings settings, Action<StatusMessage> report, Action<GearSettings> store)
    {
        (this.settings, this.report, this.store) = (settings, report, store);
        ResetCommand = new RelayCommand(() => Set(GearTiers.Shipped.Where(r => r.Class == selected!.Id)), () => this.settings.Changed.Any(r => r.Class == selected!.Id));
        ClearCommand = new RelayCommand(() => Set([]), () => rows.Any(r => !r.Rule.Empty));
        Texts.Changed += () => OnPropertyChanged(nameof(Summary));
        selected = Classes[0];
        Load();
    }

    public IReadOnlyList<GearClass> Classes => GearMods.Classes;

    public GearClass Selected
    {
        get => selected;
        set
        {
            if (value is null || !SetProperty(ref selected, value))
                return;
            OnPropertyChanged(nameof(SelectedName));
            Load();
        }
    }

    // The item types in the words of the game (GameLanguage), as the box shows them.
    public IReadOnlyList<string> ClassNames => Classes.Select(c => c.Worded(gameLanguage)).ToArray();

    public string? SelectedName
    {
        get => selected.Worded(gameLanguage);
        // null: the box while its list is replaced.
        set => Selected = Classes.FirstOrDefault(c => c.Worded(gameLanguage) == value) ?? selected;
    }

    // The language the game is read in (GameConfig): the types and mods are shown in it. English where
    // there is no other text.
    public string GameLanguage
    {
        get => gameLanguage;
        set
        {
            if (value == gameLanguage)
                return;
            gameLanguage = value;
            OnPropertyChanged(nameof(ClassNames));
            OnPropertyChanged(nameof(SelectedName));
            Load();
        }
    }

    private string gameLanguage = Core.GameLanguage.English;

    public IReadOnlyList<GearRowViewModel> Rows { get => rows; private set => SetProperty(ref rows, value); }

    public IRelayCommand ResetCommand { get; }
    public IRelayCommand ClearCommand { get; }

    public string Summary => rows.Count(r => !r.Rule.Empty) is > 0 and var n ? Texts.Get("GearSummary", n) : Texts.Get("GearSummaryNone");

    // As it stands and is saved; what the Settings tab's "Save" writes along.
    public GearSettings Current() => settings;

    public event Action<GearSettings>? Saved;

    // The mods that are marked first, then the rest, prefixes before suffixes. Only here: a row
    // must not jump away while it is being set.
    private void Load()
    {
        var rules = settings.RulesOf(selected.Id);
        // A row takes its rules like a choice; that is no change of the player's.
        loading = true;
        Rows = selected.Mods.Select(m => new GearRowViewModel(selected.Id, m, rules, Changed, gameLanguage)).OrderBy(r => r.Rule.Empty).ToArray();
        loading = false;
        Told();
    }

    private void Set(IEnumerable<GearRule> rules)
    {
        var all = rules.ToArray();
        loading = true;
        foreach (var row in rows)
            row.Set(all);
        loading = false;
        Changed();
    }

    private void Changed()
    {
        if (loading)
            return;
        var before = settings;
        settings = settings.With(selected.Id, rows.Select(r => r.Rule));
        try
        {
            if (!settings.Equals(before))
            {
                store(settings);
                Saved?.Invoke(settings);
            }
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            report(StatusMessage.Error(Texts.Get("SettingsNotSaved", e.Message)));
        }
        Told();
    }

    private void Told()
    {
        OnPropertyChanged(nameof(Summary));
        ResetCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }
}

// A mod with its four choices: "–", or from which tier it counts ("T2": T2 and better).
public sealed class GearRowViewModel : ObservableObject
{
    private const string Never = "–";

    private readonly string itemClass;
    private readonly GearMod mod;
    private readonly Action changed;
    private readonly string language;

    public GearRowViewModel(string itemClass, GearMod mod, IEnumerable<GearRule> rules, Action changed, string language = GameLanguage.English)
    {
        (this.itemClass, this.mod, this.changed, this.language) = (itemClass, mod, changed, language);
        Choices = [Never, .. mod.Tiers.Select((_, i) => $"T{i + 1}")];
        Rule = new(itemClass, mod.Kind, mod.Text);
        Set(rules);
    }

    public GearRule Rule { get; private set; }

    // In words, as at the tooltip's edge: beside the tiers an "S" would be one of them.
    public string Kind => (mod.Kind == "prefix" ? "Prefix" : "Suffix", language) switch { ("Prefix", GameLanguage.French) => "Préfixe", (_, GameLanguage.French) => "Suffixe", var (kind, _) => kind };
    public string Text => mod.Worded(language);

    // "Prefix · T1 170–179 · T2 155–169 · …": what the tiers roll, the best first.
    public string Tiers => Kind + " · " + string.Join(" · ", mod.Tiers.Select((t, i) => $"T{i + 1}{Rolls(t)}"));

    // The same a line each, with the item level a tier needs.
    public string Details => Text + "\n" + string.Join("\n", mod.Tiers.Select((t, i) => $"T{i + 1}{Rolls(t)}  ({Texts.Get("GearLevel", t.Level)})"));

    private static string Rolls(GearTier tier) => tier.Rolls.Length == 0 ? "" : " " + string.Join(" / ", tier.Rolls.Select(r => r.ToString().Replace('-', '–')));

    public IReadOnlyList<string> Choices { get; }

    public string MagicS { get => Shown(Rule.MagicS); set => Change(Rule with { MagicS = Tier(value) }); }
    public string MagicA { get => Shown(Rule.MagicA); set => Change(Rule with { MagicA = Tier(value) }); }
    public string RareS { get => Shown(Rule.RareS); set => Change(Rule with { RareS = Tier(value) }); }
    public string RareA { get => Shown(Rule.RareA); set => Change(Rule with { RareA = Tier(value) }); }

    public void Set(IEnumerable<GearRule> rules)
    {
        var empty = new GearRule(itemClass, mod.Kind, mod.Text);
        Change(rules.FirstOrDefault(empty.IsFor) ?? empty);
    }

    // The row's ground in the colour of its best mark, faint; none without one.
    public Brush Ground
    {
        get
        {
            if (Rule.Empty)
                return Brushes.Transparent;
            var colour = ((SolidColorBrush)RatingColours.Of((Rule.MagicS ?? Rule.RareS) is null ? "A" : "S")).Color;
            var brush = new SolidColorBrush(Color.FromArgb(48, colour.R, colour.G, colour.B));
            brush.Freeze();
            return brush;
        }
    }

    private static string Shown(int? tier) => tier is { } t ? $"T{t}" : Never;

    private static int? Tier(string? choice) => choice is { Length: > 1 } && int.TryParse(choice.AsSpan(1), out int tier) ? tier : null;

    private void Change(GearRule rule)
    {
        if (rule == Rule)
            return;
        Rule = rule;
        foreach (string name in new[] { nameof(MagicS), nameof(MagicA), nameof(RareS), nameof(RareA), nameof(Ground) })
            OnPropertyChanged(name);
        changed();
    }
}
