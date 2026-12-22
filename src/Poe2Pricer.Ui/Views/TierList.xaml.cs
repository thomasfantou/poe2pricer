using System.Windows.Controls;
using System.Windows.Media;

namespace Poe2Pricer.Ui.Views;

public partial class TierList : UserControl
{
    public TierList() => InitializeComponent();

    // The colours of the two buttons when pressed: those of the ratings everywhere else.
    public static Brush S { get; } = RatingColours.Of("S");
    public static Brush A { get; } = RatingColours.Of("A");
}
