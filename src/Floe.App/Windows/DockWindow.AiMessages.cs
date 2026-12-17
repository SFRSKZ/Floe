using System.Windows;
using Floe.App.Services;
using Floe.Core.Models;

namespace Floe.App.Windows;

// Messages of the PC's AI apps, shown as a card over the dock (see AiMessages / AiMessageCard).
public partial class DockWindow
{
    private AiMessageCard? _aiCard;

    private void WatchAiMessages()
    {
        if (!ReserveScreenSpace) return; // a preview render is not a running dock
        AiMessages.Arrived += message => Dispatcher.BeginInvoke(() =>
        {
            if (!DockSettings.AiMessages) return;
            _aiCard ??= new AiMessageCard(AiCardAnchor);
            _aiCard.Post(message);
        });
        ApplyAiMessages();
        DockSettings.Changed += ApplyAiMessages;
        Closed += (_, _) =>
        {
            DockSettings.Changed -= ApplyAiMessages;
            AiMessages.Stop();
            _aiCard?.Close();
        };
    }

    private void ApplyAiMessages()
    {
        if (DockSettings.AiMessages) AiMessages.Start();
        else AiMessages.Stop();
    }

    /// <summary>The middle of the dock's top edge, in screen DIPs; the card stands on it. Off the bottom edge, the middle of the work area's foot.</summary>
    private Point AiCardAnchor()
    {
        if (DockSettings.Edge == DockEdge.Bottom && !TaskbarOn)
        {
            var top = ToScreenDips(_capsuleLeft + (_capsuleWidth / 2), RestTop);
            return new Point(top.X, top.Y - 10);
        }

        var work = SystemParameters.WorkArea;
        return new Point(work.Left + (work.Width / 2), work.Bottom - 10);
    }
}
