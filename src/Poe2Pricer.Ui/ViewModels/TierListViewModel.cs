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
        ResetCommand = new RelayCommand(() => Set(defaults, m => m.Default), () => !IsDefault || Minimums.Any(m => m.Value != m.Default || m.Bad));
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

    // The mods in a tier, in the order of the list.
    public TieredMod[] Mods() => Rows.Where(r => r.Tier is not null).Select(r => new TieredMod(r.Mod.ModText, r.Tier!.Value)).ToArray();

    public bool IsDefault => ModTiers.Same(Mods(), defaults);

    // S first, then A, then the rest, each in the order of the mod lists. Only here: a row must
    // not jump away while it is being set.
    public void Load(IReadOnlyList<ModChoice> choices, TieredMod[] tiers, TieredMod[] defaults)
    {
        this.defaults = defaults;
        var of = tiers.GroupBy(t => t.Text).ToDictionary(g => g.Key, g => (ModTier?)g.Last().Tier);
        Rows.Clear();
        foreach (var row in choices.Select(c => new TierRowViewModel(c, of.GetValueOrDefault(c.ModText), Changed)).OrderBy(r => r.Tier is { } t ? (int)t : int.MaxValue))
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

    // Marks the fields that hold no number; whether there are any.
    public bool MinimumsInvalid()
    {
        foreach (var minimum in Minimums)
            minimum.Invalid = minimum.Bad;
        return Minimums.Any(m => m.Bad);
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
            row.Tier = tiers.FirstOrDefault(t => t.Text == row.Mod.ModText)?.Tier;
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

// One mod with its two buttons; the one pressed again lets go.
public sealed class TierRowViewModel(ModChoice mod, ModTier? tier, Action changed) : ObservableObject
{
    private ModChoice mod = mod;
    private ModTier? tier = tier;

    public ModChoice Mod { get => mod; set => SetProperty(ref mod, value); }

    public ModTier? Tier
    {
        get => tier;
        set
        {
            if (!SetProperty(ref tier, value))
                return;
            OnPropertyChanged(nameof(IsS));
            OnPropertyChanged(nameof(IsA));
            OnPropertyChanged(nameof(Ground));
            changed();
        }
    }

    public bool IsS { get => tier == ModTier.S; set => Tier = value ? ModTier.S : null; }

    public bool IsA { get => tier == ModTier.A; set => Tier = value ? ModTier.A : null; }

    // The row's ground in the colour of the rating, faint; none without a tier.
    public Brush Ground
    {
        get
        {
            if (tier is null)
                return Brushes.Transparent;
            var colour = ((SolidColorBrush)RatingColours.Of(tier.ToString()!)).Color;
            var brush = new SolidColorBrush(Color.FromArgb(48, colour.R, colour.G, colour.B));
            brush.Freeze();
            return brush;
        }
    }
}
