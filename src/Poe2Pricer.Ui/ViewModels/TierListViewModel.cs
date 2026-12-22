using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Ui.ViewModels;

// "Mod tiers" in the Waystones and Tablets tabs: every mod the item can carry, each in S, in A
// or in neither. They decide at a tooltip whether the trade site is asked and for which mods
// (ModTiers); saved with the tab's ✓ or the window's "Save". For waystones the totals too, each
// with a minimum that makes one worth a question by itself.
public sealed class TierListViewModel : ObservableObject
{
    private readonly Action changed;
    private TieredMod[] defaults = [];
    private bool loading;

    public TierListViewModel(Action changed)
    {
        this.changed = changed;
        ResetCommand = new RelayCommand(() => Set(defaults, m => m.Default), () => !IsDefault || Bad || Minimums.Any(m => m.Value != m.Default));
        ClearCommand = new RelayCommand(() => Set([], _ => null), () => Mods().Length > 0 || Minimums.Any(m => m.Text.Trim().Length > 0));
        Texts.Changed += () =>
        {
            OnPropertyChanged(nameof(Summary));
            foreach (var minimum in Minimums)
                minimum.Reword();
        };
    }

    public ObservableCollection<TierRowViewModel> Rows { get; } = [];
    // The totals of a waystone; none for tablets, the fields are then not shown.
    public ObservableCollection<MinimumViewModel> Minimums { get; } = [];
    public IRelayCommand ResetCommand { get; }
    public IRelayCommand ClearCommand { get; }

    // How many mods are in a tier and whether a total has a minimum, or that neither is and the
    // groups decide.
    public string Summary
    {
        get
        {
            var mods = Mods();
            bool totals = Minimums.Any(m => m.Value is not null);
            return mods.Length > 0
                ? Texts.Get(totals ? "TierSummaryBoth" : "TierSummary", mods.Count(m => m.Tier == ModTier.S), mods.Count(m => m.Tier == ModTier.A))
                : Texts.Get(totals ? "TierSummaryValues" : "TierNone");
        }
    }

    // The mods in a tier, in the order of the list; one in both twice.
    public TieredMod[] Mods() => Rows.SelectMany(r => r.Tiers()).ToArray();

    public bool IsDefault => ModTiers.Same(Mods(), defaults);

    // S first, then A, then the rest, each in the order of the mod lists. Only here: a row must
    // not jump away while it is being set.
    public void Load(IReadOnlyList<ModChoice> choices, TieredMod[] tiers, TieredMod[] defaults)
    {
        this.defaults = defaults;
        Rows.Clear();
        foreach (var row in choices.Select(c => new TierRowViewModel(c, tiers, Changed)).OrderBy(r => r.Tier is { } t ? (int)t : int.MaxValue))
            Rows.Add(row);
        Told();
    }

    // The totals with their captions (a text's name), as they stand and as the program has them.
    public void LoadMinimums(IEnumerable<(string Caption, int? Value, int? Default)> minimums)
    {
        Minimums.Clear();
        foreach (var (caption, value, byDefault) in minimums)
            Minimums.Add(new MinimumViewModel(caption, value, byDefault, Changed));
        Told();
    }

    // Whether a field holds something that is no value of its mod or total.
    public bool Bad => Minimums.Any(m => m.Bad) || Rows.Any(r => r.S.Bad || r.A.Bad);

    // Marks those fields; whether there are any.
    public bool Invalid()
    {
        foreach (var minimum in Minimums)
            minimum.Invalid = minimum.Bad;
        foreach (var letter in Rows.SelectMany(r => new[] { r.S, r.A }))
            letter.Invalid = letter.Bad;
        return Bad;
    }

    // The lines in the words of the game's client.
    public void Reword(IReadOnlyList<ModChoice> choices)
    {
        foreach (var row in Rows)
            if (choices.FirstOrDefault(c => c.ModText == row.Mod.ModText) is { } mod)
                row.Mod = mod;
    }

    private void Set(TieredMod[] tiers, Func<MinimumViewModel, int?> minimum)
    {
        loading = true;
        foreach (var field in Minimums)
            field.Text = minimum(field)?.ToString() ?? "";
        foreach (var row in Rows)
            row.Set(tiers);
        loading = false;
        Changed();
    }

    private void Changed()
    {
        if (loading)
            return;
        Told();
        changed();
    }

    private void Told()
    {
        OnPropertyChanged(nameof(Summary));
        ResetCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }
}

// One total of a waystone with its minimum; empty: not looked at.
public sealed class MinimumViewModel(string caption, int? value, int? byDefault, Action changed) : ObservableObject
{
    private string text = value?.ToString() ?? "";
    private bool invalid;

    public string Caption => Texts.Get(caption);

    public int? Default => byDefault;

    public string Text
    {
        get => text;
        set
        {
            if (!SetProperty(ref text, value))
                return;
            Invalid = false;
            changed();
        }
    }

    public bool Invalid { get => invalid; set => SetProperty(ref invalid, value); }

    public bool Bad => text.Trim().Length > 0 && Value is null;

    // null: empty, or no number. A 0 would be reached by every waystone that shows the line.
    public int? Value => int.TryParse(text.Trim(), out int n) && n > 0 ? n : null;

    public void Reword() => OnPropertyChanged(nameof(Caption));
}

// One mod with its two letters. Without a value one of them at most; a letter with a value
// ("from") leaves room for the other: S from a high roll, A from a lower one.
public sealed class TierRowViewModel : ObservableObject
{
    private readonly Action changed;
    private ModChoice mod;

    public TierRowViewModel(ModChoice mod, IEnumerable<TieredMod> tiers, Action changed)
    {
        (this.mod, this.changed) = (mod, changed);
        S = new(ModTier.S, mod, Changed);
        A = new(ModTier.A, mod, Changed);
        Set(tiers);
    }

    public ModChoice Mod { get => mod; set => SetProperty(ref mod, value); }

    public TierLetterViewModel S { get; }
    public TierLetterViewModel A { get; }

    // The better one pressed.
    public ModTier? Tier => S.On ? ModTier.S : A.On ? ModTier.A : null;

    public IEnumerable<TieredMod> Tiers() => new[] { S, A }.Where(l => l.On).Select(l => new TieredMod(mod.ModText, l.Tier, l.From));

    public void Set(IEnumerable<TieredMod> tiers)
    {
        var own = tiers.Where(t => t.Text == mod.ModText).ToArray();
        foreach (var letter in new[] { S, A })
            letter.Set(own.LastOrDefault(t => t.Tier == letter.Tier));
        OnPropertyChanged(nameof(Ground));
    }

    private void Changed(TierLetterViewModel letter)
    {
        var other = letter == S ? A : S;
        // Any roll for one tier leaves nothing for the other: pressing a letter takes it over.
        if (letter.On && other.On && letter.JustPressed && other.Text.Trim().Length == 0)
            other.Set(null);
        OnPropertyChanged(nameof(Ground));
        changed();
    }

    // The row's ground in the colour of the rating, faint; none without a tier.
    public Brush Ground
    {
        get
        {
            if (Tier is not { } tier)
                return Brushes.Transparent;
            var colour = ((SolidColorBrush)RatingColours.Of(tier.ToString())).Color;
            var brush = new SolidColorBrush(Color.FromArgb(48, colour.R, colour.G, colour.B));
            brush.Freeze();
            return brush;
        }
    }
}

// A letter of a mod: pressed or not, and the value it counts from; empty: any.
public sealed class TierLetterViewModel(ModTier tier, ModChoice mod, Action<TierLetterViewModel> changed) : ObservableObject
{
    private bool on, invalid;
    private string text = "";

    public ModTier Tier => tier;

    // Set by a click a moment ago (TierRowViewModel.Changed).
    public bool JustPressed { get; private set; }

    public bool On
    {
        get => on;
        set
        {
            if (!SetProperty(ref on, value))
                return;
            OnPropertyChanged(nameof(ShowFrom));
            JustPressed = value;
            changed(this);
            JustPressed = false;
        }
    }

    // The field stands only beside a pressed letter, and only for a mod that rolls more than one
    // value.
    public bool ShowFrom => on && mod.HasValue && mod.Min != mod.Max;

    public string Text
    {
        get => text;
        set
        {
            if (!SetProperty(ref text, value))
                return;
            Invalid = false;
            changed(this);
        }
    }

    public bool Invalid { get => invalid; set => SetProperty(ref invalid, value); }

    public int? From => ShowFrom && int.TryParse(text.Trim(), out int n) && n > 0 ? n : null;

    // No number, or one the mod never rolls: the tier would never be reached.
    public bool Bad => ShowFrom && text.Trim().Length > 0 && (From is not { } n || mod.Max is { } max && n > Math.Max(Math.Abs(max), Math.Abs(mod.Min ?? 0)));

    // As saved, without a word to the row.
    public void Set(TieredMod? tiered)
    {
        (on, text, invalid) = (tiered is not null, tiered?.Min?.ToString() ?? "", false);
        OnPropertyChanged(nameof(On));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Invalid));
        OnPropertyChanged(nameof(ShowFrom));
    }
}
