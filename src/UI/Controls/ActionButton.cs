using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Trainer.UI.Controls;

/// <summary>Button with an icon before the text.</summary>
public sealed class ActionButton : Button
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(ActionButton));
    public static readonly DependencyProperty SpinsProperty = DependencyProperty.Register(nameof(Spins), typeof(bool), typeof(ActionButton));

    public Geometry? Icon { get => (Geometry?)GetValue(IconProperty); set => SetValue(IconProperty, value); }

    /// <summary>The icon turns once when pressed, unless Windows animations are off.</summary>
    public bool Spins { get => (bool)GetValue(SpinsProperty); set => SetValue(SpinsProperty, value); }
}
