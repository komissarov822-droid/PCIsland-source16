using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using WF = System.Windows.Forms;

static class Program
{
    [STAThread] static void Main()
    {
        using var mutex = new Mutex(true, "PCIsland.Single", out bool first);
        if (first) new Application().Run(new Island());
    }
}

partial class Island : Window
{
    readonly TextBlock clock = Text(16), stats = Text(12), song = Text(13), note = Text(14), elapsed = Text(11), length_ = Text(11), status = Text(11);
    readonly Dictionary<string, DateTime> starts = new();
    readonly StackPanel card = new();
    readonly StackPanel tabs = new() { Orientation = Orientation.Horizontal }, power = new(), history = new(), list = new();
    readonly StackPanel gamePage = new(), clipboardPage = new(), clipboardList = new();
    readonly TextBlock gameReadout = Text(13);
    readonly List<string> clipboardItems = new();
    string lastClipboard = "";
    readonly TextBlock empty = Text(13);
    readonly List<(DateTimeOffset at, string app, string title, string text)> log = new();
    int tab;
    TextBlock repeatIcon, shuffleIcon, backIcon, fwdIcon;
    TimeSpan position;
    readonly Queue<(string title, string text)> pending = new();
    readonly List<(string title, string text, DateTime until)> shown = new();
    readonly DispatcherTimer noteTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly WebMedia web = new();
    bool webActive;
    TextBlock playIcon;
    string trackKey;
    readonly Image cover = new() { Width = 44, Height = 44 };
    readonly ProgressBar progress = new() { Height = 3, Maximum = 1, Margin = new(0, 6, 0, 6) };
    readonly StackPanel media = new(), body = new();
    readonly Border capsule = new() { Background = Brushes.Black, CornerRadius = new(20), Width = 130, Height = 40,
        VerticalAlignment = VerticalAlignment.Top, Padding = new(14, 9, 14, 9), ClipToBounds = true };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Stats sys = new();
    readonly Fps fps = new();
    readonly HashSet<uint> seen = new();
    GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession session;
    UserNotificationListener listener;
    WF.NotifyIcon tray;
    bool open, busy, primed, clickThrough;
    int gamePid;
    DateTime gameStart, noteUntil, lastActivity = DateTime.Now;
    readonly ScaleTransform hoverScale = new(1, 1);

    static TextBlock Text(double size) => new() { Foreground = Brushes.White, FontSize = size,
        TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };

    public Island()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        Width = 520; Height = 760; Top = 6; Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        repeatIcon = RoundButton(buttons, "\uE8EE", false, () => Control("repeat"));
        backIcon = RoundButton(buttons, "−10", false, () => Control("back10"));
        RoundButton(buttons, "\uE892", false, () => Control("prev"));
        playIcon = RoundButton(buttons, "\uE768", true, () => Control("toggle"));
        RoundButton(buttons, "\uE893", false, () => Control("next"));
        shuffleIcon = RoundButton(buttons, "\uE8B1", false, () => Control("shuffle"));
        fwdIcon = RoundButton(buttons, "+10", false, () => Control("fwd10"));
        backIcon.FontFamily = fwdIcon.FontFamily = new FontFamily("Segoe UI");
        var volume = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        RoundButton(volume, "\uE993", false, () => Volume(0xAE));
        RoundButton(volume, "\uE995", false, () => Volume(0xAF));
        var track = new DockPanel();
        cover.Stretch = Stretch.UniformToFill; cover.Clip = new RectangleGeometry(new Rect(0, 0, 44, 44), 8, 8);
        cover.Margin = new(0, 0, 12, 0); song.TextAlignment = TextAlignment.Left; song.VerticalAlignment = VerticalAlignment.Center;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        artist.TextAlignment = TextAlignment.Left; artist.Foreground = Brushes.Gray;
        artist.TextWrapping = TextWrapping.NoWrap; artist.TextTrimming = TextTrimming.CharacterEllipsis;
        texts.Children.Add(titleScroll); texts.Children.Add(artist);
        track.Children.Add(cover); track.Children.Add(texts);
        var times = new DockPanel();
        DockPanel.SetDock(length_, Dock.Right);
        progress.Foreground = Brushes.White; progress.Background = new SolidColorBrush(Color.FromRgb(60, 60, 60));
        progress.BorderThickness = new(0); progress.Margin = new(8, 0, 8, 0);
        times.Children.Add(length_); times.Children.Add(elapsed); times.Children.Add(progress);
        times.Margin = new(0, 10, 0, 6);
        foreach (UIElement e in new UIElement[] { track, times, buttons, volume }) media.Children.Add(e);
        foreach (UIElement e in new UIElement[] { media, empty, power, history, options, gamePage, clipboardPage, status }) body.Children.Add(e);
        var header = new DockPanel();
        var close = Text(14); close.Text = "✕"; close.Foreground = Brushes.Gray; close.Cursor = System.Windows.Input.Cursors.Hand;
        close.MouseLeftButtonUp += (_, e) => { e.Handled = true; pending.Clear(); shown.Clear(); Render(); };
        DockPanel.SetDock(close, Dock.Right);
        var app = Text(12); app.Text = "💬  Telegram"; app.TextAlignment = TextAlignment.Left;
        header.Children.Add(close); header.Children.Add(app);
        note.TextAlignment = TextAlignment.Left; note.Margin = new(0, 6, 0, 0); note.MaxHeight = 140;
        card.Children.Add(header); card.Children.Add(note);
        stats.TextWrapping = TextWrapping.NoWrap; stats.Width = 430; stats.TextAlignment = TextAlignment.Center;
        var root = new StackPanel();
        foreach (UIElement e in new UIElement[] { tabs, clock, mini, weather, stats, card, body }) root.Children.Add(e);
        var host = new Grid();
        host.Children.Add(root);
        host.Children.Add(snowCanvas);
        Panel.SetZIndex(snowCanvas, 100);
        capsule.Child = host; Content = new StackPanel { Children = { capsule, speakers } };
        capsule.RenderTransform = hoverScale;
        capsule.RenderTransformOrigin = new Point(.5, 0);
        capsule.MouseEnter += (_, _) => { lastActivity = DateTime.Now; if (!open) HoverScale(1.075); };
        capsule.MouseLeave += (_, _) => HoverScale(1.0);
        capsule.MouseMove += (_, _) => lastActivity = DateTime.Now;
        capsule.MouseLeftButtonUp += (_, _) => { lastActivity = DateTime.Now; open = !open; if (!open) { tab = 0; ShowTabs(); } Render(); };
        noteTimer.Tick += (_, _) => PumpNotes();
        noteTimer.Start();
        empty.Foreground = Brushes.Gray; empty.Margin = new(0, 40, 0, 40);
        tabs.Margin = new(0, 0, 0, 14); body.MinHeight = 180;
        PowerButton("\uE72C", "Перезагрузить", "/r /t 0");
        PowerButton("\uE7E8", "Завершить работу", "/s /t 0");
        history.Children.Add(Pill("\uE74D", "Очистить", false, () => { log.Clear(); ShowLog(); Render(); }));
        history.Children.Add(new ScrollViewer { Content = list, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden });
        ShowTabs(); ShowLog(); InitExtras();
        web.Changed += () => { if (webActive && web.Current is { } w) { ShowWeb(w); Render(); } };

        SourceInitialized += (_, _) => SetStyle(false);
        Loaded += async (_, _) =>
        {
            SetupTray();
            web.Start();
            try { manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
            catch (Exception e) { status.Text = "Медиа: " + e.Message; }
            try
            {
                listener = UserNotificationListener.Current;
                var access = await listener.RequestAccessAsync();
                if (access != UserNotificationListenerAccessStatus.Allowed)
                { listener = null; status.Text = "Нет доступа к уведомлениям Windows"; }
            }
            catch (Exception e) { listener = null; status.Text = "Уведомления недоступны: " + e.Message; }
            timer.Tick += async (_, _) =>
            {
                if (busy) return;
                busy = true;
                try
                {
                    if (open && (DateTime.Now - lastActivity).TotalSeconds >= 10)
                    { open = false; tab = 0; ShowTabs(); }
                    DetectGame();
                    try { await UpdateMedia(); } catch (Exception e) { status.Text = "Медиа: " + e.Message; }
                    try { await UpdateNotes(); } catch (Exception e) { status.Text = "Уведомления: " + e.Message; }
                    CaptureClipboard();
                    Render();
                }
                finally { busy = false; }
            };
            timer.Start(); Render();
        };
        Closed += (_, _) => { fps.Stop(); tray?.Dispose(); };
    }

    static TextBlock RoundButton(Panel panel, string glyph, bool round, Action action)
    {
        var icon = Text(18);
        icon.Text = glyph; icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        icon.VerticalAlignment = VerticalAlignment.Center;
        if (round) icon.Foreground = Brushes.Black;
        var b = new Border { Child = icon, Width = 38, Height = 38, CornerRadius = new(19), Margin = new(4, 0, 4, 0),
            Background = round ? Brushes.White : Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; action(); };
        panel.Children.Add(b);
        return icon;
    }

    static Border Pill(string glyph, string label, bool active, Action action)
    {
        var color = active ? Brushes.Black : Brushes.White;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15,
            Foreground = color, VerticalAlignment = VerticalAlignment.Center });
        if (label != "") row.Children.Add(new TextBlock { Text = label, Foreground = color, FontSize = 13, Margin = new(8, 0, 0, 0) });
        var pill = new Border { Child = row, Padding = new(12, 6, 12, 6), Margin = new(0, 0, 6, 6), CornerRadius = new(14),
            Background = active ? Brushes.White : new SolidColorBrush(Color.FromRgb(28, 28, 30)), Cursor = System.Windows.Input.Cursors.Hand };
        pill.MouseLeftButtonUp += (_, e) => { e.Handled = true; action(); };
        return pill;
    }

    void ShowTabs()
    {
        tabs.Children.Clear();
        string[] glyphs = { "\uE80F", "\uE708", "\uEA8F", "\uE7F4", "\uE8A5", "\uE713" }, names = { "Главная", "Питание", "Уведомления", "Игры", "Буфер", "Настройки" };
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            tabs.Children.Add(Pill(glyphs[i], i == tab ? names[i] : "", i == tab, () => { tab = index; ShowTabs(); Render(); }));
        }
        tabs.Children.Add(Pill("\uE711", "", false, () => { open = false; tab = 0; ShowTabs(); Render(); }));
    }

    // выключение только по второму нажатию в течение 3 секунд
    void PowerButton(string glyph, string label, string args)
    {
        DateTime armed = default;
        var hint = Text(11); hint.Foreground = Brushes.Gray; hint.Margin = new(0, 0, 0, 10);
        var button = Pill(glyph, label, false, () =>
        {
            if ((DateTime.Now - armed).TotalSeconds < 3)
                Process.Start(new ProcessStartInfo("shutdown.exe", args) { UseShellExecute = false, CreateNoWindow = true });
            else { armed = DateTime.Now; hint.Text = "Нажмите ещё раз для подтверждения"; }
        });
        button.Padding = new(16, 14, 16, 14);
        timer.Tick += (_, _) => { if ((DateTime.Now - armed).TotalSeconds >= 3) hint.Text = ""; };
        power.Children.Add(button); power.Children.Add(hint);
    }

    void ShowLog()
    {
        list.Children.Clear();
        foreach (var n in log.OrderByDescending(x => x.at).Take(50))
        {
            var item = Text(12); item.TextAlignment = TextAlignment.Left; item.Margin = new(0, 6, 0, 6);
            item.Inlines.Add(new System.Windows.Documents.Run($"{n.app} · {n.at.LocalDateTime:dd.MM HH:mm}\n") { Foreground = Brushes.Gray });
            item.Inlines.Add(new System.Windows.Documents.Run(n.title) { FontWeight = FontWeights.Bold });
            if (n.text != "") item.Inlines.Add(new System.Windows.Documents.Run("\n" + n.text));
            list.Children.Add(item);
        }
        if (log.Count == 0) list.Children.Add(new TextBlock { Text = "Уведомлений пока нет", Foreground = Brushes.Gray, Margin = new(0, 20, 0, 0) });
    }

    void SetupTray()
    {
        var menu = new WF.ContextMenuStrip();
        menu.Items.Add("Открыть / закрыть меню", null, (_, _) => { open = !open; Render(); });
        menu.Items.Add("Выход", null, (_, _) => Close());
        tray = new WF.NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = "PC Dynamic Island",
            ContextMenuStrip = menu, Visible = true };
    }

    // Не забирает фокус; в игре пропускает мышь сквозь себя
    void SetStyle(bool through)
    {
        clickThrough = through;
        var h = new WindowInteropHelper(this).Handle;
        int style = Native.GetWindowLong(h, -20) | 0x08000000 | 0x80;
        Native.SetWindowLong(h, -20, through ? style | 0x20 : style & ~0x20);
    }

    void KeepIslandAboveGame()
    {
        // Повторно закрепляем окно поверх полноэкранной игры, не забирая фокус.
        var h = new WindowInteropHelper(this).Handle;
        if (h != IntPtr.Zero) Native.SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
    }

    void DetectGame()
    {
        var h = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(h, out int pid);
        if (pid == Environment.ProcessId) return;
        bool game = false;
        string key = "";
        try
        {
            using var p = Process.GetProcessById(pid);
            string name = p.ProcessName.ToLowerInvariant();
            key = name + ":" + pid;
            string[] skip = { "explorer", "chrome", "msedge", "firefox", "opera", "browser", "vlc", "mpc-hc64",
                "telegram", "powerpnt", "applicationframehost", "searchhost", "shellexperiencehost" };
            var screen = WF.Screen.FromHandle(h).Bounds;
            Native.GetWindowRect(h, out var r);
            bool full = r.L <= screen.Left + 2 && r.T <= screen.Top + 2 && r.R >= screen.Right - 2 && r.B >= screen.Bottom - 2;
            string path = "";
            try { path = p.MainModule?.FileName ?? ""; } catch { /* защищённый процесс */ }
            game = !skip.Contains(name) && (full || path.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase));
        }
        catch (ArgumentException) { }
        int next = game ? pid : 0;
        if (next == gamePid) return;
        gamePid = next; fps.Stop();
        if (game)
        {
            if (!starts.ContainsKey(key)) starts[key] = DateTime.Now;
            gameStart = starts[key];
        }
        if (game) { fps.Start(pid); open = false; }
    }

    async System.Threading.Tasks.Task UpdateMedia()
    {
        if (manager == null || manager.GetSessions().Count == 0)
            manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var all = manager?.GetSessions();
        session = all?.FirstOrDefault(x => x.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            ?? manager?.GetCurrentSession() ?? all?.FirstOrDefault();
        var w = web.Current;
        webActive = w != null && (w.Playing || session == null
            || session.GetPlaybackInfo().PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
        if (webActive) { ShowWeb(w); return; }
        if (session == null) { trackKey = null; return; }
        var info = await session.TryGetMediaPropertiesAsync();
        string key = info.Title + "|" + info.Artist;
        if (trackKey != key || cover.Source == null)
        {
            trackKey = key; cover.Source = null;
            string source = session.SourceAppUserModelId;
            source = source.Contains("Yandex", StringComparison.OrdinalIgnoreCase) ? "Яндекс"
                : source.Contains("ZuneMusic", StringComparison.OrdinalIgnoreCase) ? "Медиаплеер"
                : source.Split('!')[0].Split('_')[0].Replace(".exe", "");
            song.Text = info.Title + "\n" + info.Artist + " · " + source;
            if (info.Thumbnail != null)
            {
                using var stream = await info.Thumbnail.OpenReadAsync();
                var image = new BitmapImage();
                image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream.AsStreamForRead(); image.EndInit();
                cover.Source = image;
            }
            cover.Visibility = cover.Source == null ? Visibility.Collapsed : Visibility.Visible;
        }
        var t = session.GetTimelineProperties();
        var pos = t.Position;
        if (session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            pos += DateTimeOffset.Now - t.LastUpdatedTime;
        double length = (t.EndTime - t.StartTime).TotalSeconds;
        bool playing = session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        position = pos;
        var mode = session.GetPlaybackInfo();
        Mode(mode.PlaybackType == Windows.Media.MediaPlaybackType.Video,
            mode.AutoRepeatMode == Windows.Media.MediaPlaybackAutoRepeatMode.Track, mode.IsShuffleActive == true);
        playIcon.Text = playing ? "\uE769" : "\uE768";
        elapsed.Text = Clock(pos - t.StartTime); length_.Text = Clock(t.EndTime - t.StartTime);
        progress.Value = length > 0 ? Math.Clamp((pos - t.StartTime).TotalSeconds / length, 0, 1) : 0;
    }

    void ShowWeb(Track w)
    {
        string key = "web|" + w.Title + "|" + w.Artist + "|" + w.Art;
        if (trackKey != key)
        {
            trackKey = key; cover.Source = null;
            song.Text = w.Title + "\n" + w.Artist;
            if (Uri.TryCreate(w.Art, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                cover.Source = new BitmapImage(uri);
            cover.Visibility = cover.Source == null ? Visibility.Collapsed : Visibility.Visible;
        }
        Mode(w.Video, w.Loop, false);
        if (!string.IsNullOrEmpty(w.Notice)) status.Text = w.Notice;
        playIcon.Text = w.Playing ? "\uE769" : "\uE768";
        elapsed.Text = Clock(TimeSpan.FromSeconds(w.Position)); length_.Text = Clock(TimeSpan.FromSeconds(w.Duration));
        progress.Value = w.Duration > 0 ? Math.Clamp(w.Position / w.Duration, 0, 1) : 0;
    }

    static void Volume(byte key)
    {
        for (int i = 0; i < 3; i++) { Native.keybd_event(key, 0, 0, 0); Native.keybd_event(key, 0, 2, 0); }
    }

    async void Control(string c)
    {
        if (c == "toggle") playIcon.Text = playIcon.Text == "\uE769" ? "\uE768" : "\uE769";
        if (webActive) { web.Send(c); return; }
        var s = session;
        if (s == null) return;
        try
        {
            var p = s.GetPlaybackInfo();
            bool ok = c switch
            {
                "prev" => await s.TrySkipPreviousAsync(),
                "next" => await s.TrySkipNextAsync(),
                "toggle" => await s.TryTogglePlayPauseAsync(),
                "shuffle" => await s.TryChangeShuffleActiveAsync(p.IsShuffleActive != true),
                "repeat" => await s.TryChangeAutoRepeatModeAsync(p.AutoRepeatMode == Windows.Media.MediaPlaybackAutoRepeatMode.Track
                    ? Windows.Media.MediaPlaybackAutoRepeatMode.None : Windows.Media.MediaPlaybackAutoRepeatMode.Track),
                _ => await s.TryChangePlaybackPositionAsync(Math.Max(0, (position + TimeSpan.FromSeconds(c == "fwd10" ? 10 : -10)).Ticks))
            };
            status.Text = ok ? "" : "Этот плеер не поддерживает действие";
        }
        catch (Exception e) { status.Text = e.Message; }
    }

    void Mode(bool video, bool repeat, bool shuffle)
    {
        void Show(TextBlock icon, bool visible) => ((Border)icon.Parent).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Show(repeatIcon, !video); Show(shuffleIcon, !video); Show(backIcon, video); Show(fwdIcon, video);
        var accent = new SolidColorBrush(Color.FromRgb(52, 211, 153));
        repeatIcon.Text = repeat ? "\uE8ED" : "\uE8EE";
        repeatIcon.Foreground = repeat ? accent : Brushes.White;
        shuffleIcon.Foreground = shuffle ? accent : Brushes.White;
    }

    // не больше двух на экране; остальные ждут в очереди и тогда сменяются быстрее
    void PumpNotes()
    {
        bool changed = shown.RemoveAll(x => DateTime.Now >= x.until) > 0;
        while (shown.Count < 2 && pending.Count > 0)
        {
            var n = pending.Dequeue();
            shown.Add((n.title, n.text, DateTime.Now.AddSeconds(pending.Count > 0 ? 1.5 : 3)));
            changed = true;
        }
        if (!changed) return;
        note.Inlines.Clear();
        static string Short(string t) { t = t.Replace('\n', ' '); return t.Length > 80 ? t[..80] + "…" : t; }
        foreach (var n in shown)
        {
            if (note.Inlines.Count > 0) note.Inlines.Add(new System.Windows.Documents.Run("\n\n") { FontSize = 6 });
            note.Inlines.Add(new System.Windows.Documents.Run(Short(n.title)) { FontWeight = FontWeights.Bold });
            note.Inlines.Add(new System.Windows.Documents.Run("\n" + Short(n.text)));
        }
        Render();
    }

    static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t < TimeSpan.Zero ? "0:00" : t.ToString(@"m\:ss");

    async System.Threading.Tasks.Task UpdateNotes()
    {
        if (listener == null) return;
        bool changed = false;
        foreach (var n in (await listener.GetNotificationsAsync(NotificationKinds.Toast)).OrderBy(x => x.CreationTime))
        {
            if (!seen.Add(n.Id)) continue;
            try
            {
                string app = n.AppInfo?.DisplayInfo.DisplayName ?? "Приложение";
                var lines = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?
                    .GetTextElements().Select(x => x.Text).ToList();
                if (lines == null || lines.Count == 0) continue;
                string text = string.Join("\n", lines.Skip(1));
                log.Add((n.CreationTime, app, lines[0], text)); changed = true;
                if (!primed || !app.Contains("Telegram", StringComparison.OrdinalIgnoreCase)) continue;
                pending.Enqueue((lines[0], text));
                listener.RemoveNotification(n.Id);
            }
            catch (Exception e) { status.Text = "Уведомление: " + e.Message; }
        }
        primed = true;
        if (changed) ShowLog();
    }

    void CaptureClipboard()
    {
        try
        {
            if (!WF.Clipboard.ContainsText()) return;
            string value = WF.Clipboard.GetText().Trim();
            if (string.IsNullOrWhiteSpace(value) || value == lastClipboard) return;
            lastClipboard = value;
            clipboardItems.Insert(0, value);
            if (clipboardItems.Count > 5) clipboardItems.RemoveAt(5);
            ShowClipboard();
        }
        catch { /* clipboard may be temporarily locked by another process */ }
    }

    void ShowClipboard()
    {
        clipboardList.Children.Clear();
        foreach (string value in clipboardItems)
        {
            string preview = string.Join("\n", value.Replace("\r", "").Split('\n').Take(3));
            if (preview.Length > 180) preview = preview[..180] + "…";
            var item = new Border { Background = new SolidColorBrush(Color.FromRgb(35, 35, 38)),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Margin = new Thickness(0, 3, 0, 3), Cursor = System.Windows.Input.Cursors.Hand };
            var label = Text(12); label.TextAlignment = TextAlignment.Left; label.Text = preview;
            item.Child = label;
            item.ToolTip = "Нажмите, чтобы скопировать полностью";
            item.MouseLeftButtonUp += (_, e) => { try { WF.Clipboard.SetText(value); lastClipboard = value; } catch { } e.Handled = true; };
            clipboardList.Children.Add(item);
        }
        if (clipboardItems.Count == 0)
            clipboardList.Children.Add(new TextBlock { Text = "Скопированные тексты появятся здесь. История собирается, пока PC Island запущен.",
                Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) });
    }

    void Render()
    {
        bool game = gamePid != 0, message = shown.Count > 0;
        if (clickThrough != game) SetStyle(game);
        if (game) KeepIslandAboveGame();
        clock.Text = DateTime.Now.ToString("HH:mm");
        clock.FontSize = open ? 34 : 16;
        clock.TextAlignment = open ? TextAlignment.Left : TextAlignment.Center;
        if (open) clock.Inlines.Add(new System.Windows.Documents.Run("\n" + DateTime.Now.ToString("dddd, d MMMM", new CultureInfo("ru-RU"))) { FontSize = 13, Foreground = Brushes.Gray });
        clock.Visibility = (open ? tab == 0 : !game) ? Visibility.Visible : Visibility.Collapsed;
        tabs.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (game)
        {
            var (cpu, gpu, ram, ping) = sys.Read(gamePid);
            double? f = fps.Value;
            var green = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            stats.Inlines.Clear();
            void Add(string text, Brush color, double size = 13) => stats.Inlines.Add(
                new System.Windows.Documents.Run(text) { Foreground = color, FontSize = size, FontWeight = FontWeights.SemiBold });
            Add(f.HasValue ? f.Value.ToString("0") : "—", green, 16); Add(" FPS  │  ", Brushes.Gray, 10);
            Add("CPU ", Brushes.Gray, 10); Add($"{cpu:0}%  ", Brushes.White);
            Add("GPU ", Brushes.Gray, 10); Add(gpu.HasValue ? $"{gpu:0}%  " : "—  ", Brushes.White);
            Add("RAM ", Brushes.Gray, 10); Add($"{ram}%", Brushes.White);
            Add("  │  PING ", Brushes.Gray, 10); Add(ping.HasValue ? ping + "мс" : "—", green);
            var time = DateTime.Now - gameStart;
            Add("  │  ◷ ", Brushes.Gray, 11); Add(time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss"), Brushes.White);
            if (fps.Error != null) Add("\n" + fps.Error, Brushes.Gray, 10);
        }
        stats.Visibility = game ? Visibility.Visible : Visibility.Collapsed;
        card.Visibility = message ? Visibility.Visible : Visibility.Collapsed;
        body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        media.Visibility = tab == 0 && (session != null || webActive) ? Visibility.Visible : Visibility.Collapsed;
        empty.Visibility = tab == 0 && session == null && !webActive ? Visibility.Visible : Visibility.Collapsed;
        empty.Text = "♪\nСейчас ничего не играет\n" + (manager == null ? "Media API недоступен" : $"Медиасессий в Windows: {manager.GetSessions().Count}");
        if (web.Error != null) status.Text = web.Error;
        power.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        history.Visibility = tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        gamePage.Visibility = tab == 3 ? Visibility.Visible : Visibility.Collapsed;
        clipboardPage.Visibility = tab == 4 ? Visibility.Visible : Visibility.Collapsed;
        options.Visibility = tab == 5 ? Visibility.Visible : Visibility.Collapsed;

        RenderExtras(game, message);
        double width = open ? 440 : message ? 400 : miniOn ? miniIslandWidth : 130;
        if (game)
        {
            stats.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width = Math.Max(open ? 440 : message ? 400 : 0, Math.Max(462, miniOn ? miniIslandWidth : 0));
        }
        var host = (Grid)capsule.Child;
        var root = (FrameworkElement)host.Children[0];
        root.Width = width - 28;
        root.Measure(new Size(width - 28, double.PositiveInfinity));
        double height = Math.Max(40, root.DesiredSize.Height + 18);
        host.Width = width - 28; host.Height = height - 18;
        snowCanvas.Width = width - 28; snowCanvas.Height = height - 18;
        Animate(WidthProperty, width);
        Animate(HeightProperty, height);
    }

    void Animate(DependencyProperty p, double to) => capsule.BeginAnimation(p,
        new DoubleAnimation(to, TimeSpan.FromMilliseconds(250)) { EasingFunction = new CubicEase() });

    void HoverScale(double value)
    {
        hoverScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(value, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase() });
        hoverScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(value, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase() });
    }
}

class Stats
{
    long idle, total;
    int? ping;
    bool pinging;
    int pingPid;
    IPAddress pingAddress;
    DateTime lastPingAt, lastEndpointScan;
    Dictionary<string, CounterSample> last = new();
    DateTime lastReadAt;
    (double, double?, uint, int?) cached;

    public (double, double?, uint, int?) Read(int processId = 0)
    {
        if (DateTime.UtcNow - lastReadAt < TimeSpan.FromMilliseconds(800)) return cached;
        Native.GetSystemTimes(out long i, out long k, out long u);
        double cpu = total == 0 || k + u == total ? 0 : 100.0 * (1 - (double)(i - idle) / (k + u - total));
        idle = i; total = k + u;
        var mem = new Native.Memory { Length = 64 };
        Native.GlobalMemoryStatusEx(ref mem);
        PingAsync(processId);
        cached = (cpu, Gpu(), mem.Load, ping);
        lastReadAt = DateTime.UtcNow;
        return cached;
    }

    double? Gpu()
    {
        try
        {
            var data = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];
            var now = new Dictionary<string, CounterSample>();
            var engines = new Dictionary<string, double>();
            foreach (InstanceData d in data.Values)
            {
                now[d.InstanceName] = d.Sample;
                if (!last.TryGetValue(d.InstanceName, out var old)) continue;
                int at = d.InstanceName.IndexOf("luid", StringComparison.Ordinal);
                string key = at < 0 ? d.InstanceName : d.InstanceName[at..];
                engines[key] = engines.GetValueOrDefault(key) + CounterSample.Calculate(old, d.Sample);
            }
            last = now;
            return engines.Count == 0 ? null : Math.Min(100, engines.Values.Max());
        }
        catch { return null; }
    }

    async void PingAsync(int processId)
    {
        if (processId <= 0)
        {
            ping = null; pingPid = 0; pingAddress = null;
            return;
        }
        if (pinging || DateTime.UtcNow - lastPingAt < TimeSpan.FromSeconds(2)) return;
        pinging = true; lastPingAt = DateTime.UtcNow;
        try
        {
            if (pingPid != processId || pingAddress == null || DateTime.UtcNow - lastEndpointScan > TimeSpan.FromSeconds(5))
            {
                pingPid = processId;
                lastEndpointScan = DateTime.UtcNow;
                pingAddress = await System.Threading.Tasks.Task.Run(() => FindRemoteAddress(processId));
            }
            if (pingAddress == null) { ping = null; return; }
            using var p = new Ping();
            var r = await p.SendPingAsync(pingAddress, 1200);
            ping = r.Status == IPStatus.Success ? (int)r.RoundtripTime : null;
        }
        catch { ping = null; }
        finally { pinging = false; }
    }

    static IPAddress FindRemoteAddress(int processId)
    {
        try
        {
            var info = new ProcessStartInfo("netstat.exe", "-ano -p tcp")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var process = Process.Start(info);
            if (process == null) return null;
            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(1500)) { try { process.Kill(); } catch { } return null; }
            foreach (string line in output.Split('\n'))
            {
                string[] parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 5 || !parts[0].Equals("TCP", StringComparison.OrdinalIgnoreCase) ||
                    !parts[^2].Equals("ESTABLISHED", StringComparison.OrdinalIgnoreCase) ||
                    !int.TryParse(parts[^1], out int owner) || owner != processId) continue;
                string endpoint = parts[2].Trim();
                int colon = endpoint.LastIndexOf(':');
                if (colon <= 0) continue;
                string address = endpoint[..colon].Trim('[', ']');
                if (!IPAddress.TryParse(address, out var ip) || IPAddress.IsLoopback(ip) ||
                    ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) continue;
                return ip;
            }
        }
        catch { }
        return null;
    }
}

class Fps
{
    Process process;
    readonly Queue<(DateTime at, double ms)> frames = new();
    public string Error { get; private set; }

    public double? Value
    {
        get
        {
            lock (frames)
            {
                while (frames.Count > 0 && (DateTime.UtcNow - frames.Peek().at).TotalSeconds > 2) frames.Dequeue();
                return frames.Count == 0 ? null : 1000 / frames.Average(f => f.ms);
            }
        }
    }

    public void Start(int pid)
    {
        Error = null;
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "PresentMon.exe"),
            $"--process_id {pid} --output_stdout --v1_metrics --session_name PCIsland --stop_existing_session")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        try
        {
            process = new Process { StartInfo = info };
            int column = -1;
            process.OutputDataReceived += (_, e) =>
            {
                var cells = e.Data?.Split(',');
                if (cells == null) return;
                if (column < 0) { column = Array.FindIndex(cells, c => c.Equals("msBetweenPresents", StringComparison.OrdinalIgnoreCase)); return; }
                if (column < cells.Length && double.TryParse(cells[column], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms) && ms > 0)
                    lock (frames) frames.Enqueue((DateTime.UtcNow, ms));
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data?.Contains("error", StringComparison.OrdinalIgnoreCase) == true) Error = "PresentMon: " + e.Data;
            };
            process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
        }
        catch (Exception e) { Error = "PresentMon: " + e.Message; process = null; }
    }

    public void Stop()
    {
        try { process?.Kill(); } catch (InvalidOperationException) { }
        process = null;
        lock (frames) frames.Clear();
    }
}

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; }
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Pt p);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct Memory
    { public uint Length, Load; public ulong A, B, C, D, E, F, G; }
    [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref Memory m);
}
