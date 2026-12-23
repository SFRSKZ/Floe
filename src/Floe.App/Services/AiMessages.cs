using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Floe.App.Services;

/// <summary>A message one of the PC's AI apps put up as a Windows notification.</summary>
public sealed record AiMessage(string App, string Title, string Body, BitmapSource? Icon, string AppId = "", uint ToastId = 0)
{
    /// <summary>What the cyber card's strip says before the app's name; null: a new message.</summary>
    public string? Heading { get; init; }
}

/// <summary>
/// Watches Windows' own notifications for the AI apps (Claude, ChatGPT, Codex, Gemini, Copilot ...) and hands each new one
/// to the dock, which shows it as a card over itself. A desktop app cannot subscribe to the listener's change event,
/// so the list is read every couple of seconds, only while the setting is on.
/// </summary>
public static class AiMessages
{
    // matched against the app's display name and its AppUserModelId
    private static readonly string[] Names =
    [
        "claude", "anthropic", "chatgpt", "openai", "codex", "gemini", "copilot", "deepseek", "opencode", "cursor",
        "perplexity", "grok", "antigravity", "mistral", "windsurf", "kimi", "qwen", "poe",
    ];

    private static readonly HashSet<uint> Seen = [];
    private static DispatcherTimer? _timer;
    private static UserNotificationListener? _listener;
    private static bool _busy;
    private static bool _primed;

    public static event Action<AiMessage>? Arrived;

    public static void Start()
    {
        if (_timer is not null) return;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += async (_, _) => await PollAsync();
        _timer.Start();
    }

    public static void Stop()
    {
        _timer?.Stop();
        _timer = null;
        _primed = false;
        Seen.Clear();
    }

    /// <summary>Opens the app a message came from, and takes the message out of the action centre.</summary>
    public static void Open(AiMessage message)
    {
        try
        {
            if (message.ToastId != 0) _listener?.RemoveNotification(message.ToastId);
        }
        catch (Exception ex)
        {
            Log($"ai message remove: {ex.Message}");
        }

        if (message.AppId.Length == 0) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo($@"shell:AppsFolder\{message.AppId}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log($"ai message open {message.AppId}: {ex.Message}");
        }
    }

    private static async Task PollAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (_listener is null)
            {
                var listener = UserNotificationListener.Current;
                var access = listener.GetAccessStatus();
                if (access == UserNotificationListenerAccessStatus.Unspecified) access = await listener.RequestAccessAsync();
                if (access != UserNotificationListenerAccessStatus.Allowed)
                {
                    Log($"notifications not readable ({access}): no AI cards");
                    Stop();
                    return;
                }

                _listener = listener;
            }

            // read off the UI thread: the calls into the notification service held the dock up for ~9 ms every time
            var source = _listener;
            var toasts = await Task.Run(async () =>
                (await source.GetNotificationsAsync(NotificationKinds.Toast)).Select(t => (Toast: t, t.Id, Time: t.CreationTime)).ToList());
            if (_timer is null) return; // turned off meanwhile
            var fresh = new List<(UserNotification Toast, uint Id, DateTimeOffset Time)>();
            foreach (var toast in toasts)
            {
                if (Seen.Add(toast.Id) && _primed) fresh.Add(toast);
            }

            // what is already in the action centre when the dock starts is old news
            _primed = true;
            foreach (var (toast, _, _) in fresh.OrderBy(t => t.Time))
            {
                if (await Task.Run(() => ToMessageAsync(toast)) is { } message) Arrived?.Invoke(message);
            }
        }
        catch (Exception ex)
        {
            Log($"ai messages: {ex.Message}");
        }
        finally
        {
            _busy = false;
        }
    }

    private static async Task<AiMessage?> ToMessageAsync(UserNotification toast)
    {
        var info = toast.AppInfo;
        var name = info?.DisplayInfo?.DisplayName ?? "";
        var id = info?.AppUserModelId ?? "";
        if (!Names.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase) || id.Contains(n, StringComparison.OrdinalIgnoreCase))) return null;

        var binding = toast.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
        if (binding is null) return null;
        var lines = binding.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        if (lines.Count == 0) return null;

        return new AiMessage(name, lines[0], string.Join("\n", lines.Skip(1)), await LogoAsync(info!), id, toast.Id);
    }

    private static async Task<BitmapSource?> LogoAsync(global::Windows.ApplicationModel.AppInfo info)
    {
        try
        {
            var reference = info.DisplayInfo.GetLogo(new global::Windows.Foundation.Size(64, 64));
            using var stream = (await reference.OpenReadAsync()).AsStreamForRead();
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            copy.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = copy;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static void Log(string message)
    {
        try { Floe.Core.Services.FloeLog.Write(message); }
        catch { /* the log is a courtesy */ }
    }
}
