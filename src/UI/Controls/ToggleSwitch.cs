using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls.Primitives;

namespace Trainer.UI.Controls;

/// <summary>
/// Switch that never changes by itself: clicking asks for a change and <see cref="IsOn"/>
/// moves only when the core confirms it.
/// </summary>
public sealed class ToggleSwitch : ButtonBase
{
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(nameof(IsOn), typeof(bool), typeof(ToggleSwitch),
        new PropertyMetadata(false, (d, e) =>
        {
            if (UIElementAutomationPeer.FromElement((UIElement)d) is { } peer)
                peer.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, Of((bool)e.OldValue), Of((bool)e.NewValue));
        }));

    public bool IsOn { get => (bool)GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    private static ToggleState Of(bool on) => on ? ToggleState.On : ToggleState.Off;

    private sealed class Peer(ToggleSwitch owner) : ButtonBaseAutomationPeer(owner), IToggleProvider
    {
        public ToggleState ToggleState => Of(((ToggleSwitch)Owner).IsOn);

        public void Toggle()
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            ((ToggleSwitch)Owner).OnClick();
        }

        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Toggle ? this : base.GetPattern(pattern);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => nameof(ToggleSwitch);
    }
}
