using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Island.Desktop;

/// <summary>Lets assistive technology open and close the card without a pointer and without giving it focus.</summary>
internal sealed class IslandPeer(IslandWindow owner) : WindowAutomationPeer(owner), IExpandCollapseProvider
{
    public ExpandCollapseState ExpandCollapseState =>
        owner.IsExpanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    public void Expand() => owner.AskForCard(true);

    public void Collapse() => owner.AskForCard(false);

    public override object GetPattern(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.ExpandCollapse && !owner.IsStrip ? this : base.GetPattern(patternInterface);

    public void Report(bool expanded) => RaisePropertyChangedEvent(
        ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
        expanded ? ExpandCollapseState.Collapsed : ExpandCollapseState.Expanded,
        expanded ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);
}
