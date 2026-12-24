using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class Island
{
    readonly StackPanel speakers = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock teamSpeakState = Text(12);
    string[] talkers = Array.Empty<string>();
    bool pluginConnected;
    string speakersKey = "";

    void InitTeamSpeak()
    {
        teamSpeakState.TextAlignment = TextAlignment.Left;
        Row(options, "TeamSpeak 3", teamSpeakState,
            ("Включить", () => Set(() => prefs.TeamSpeak = true)), ("Выключить", () => Set(() => prefs.TeamSpeak = false)));
        // только после запуска диспетчера: из конструктора await вернулся бы в фоновый поток и уронил приложение
        Loaded += (_, _) => ListenTeamSpeak();
    }

    // плагин присылает полный список говорящих при изменении и раз в секунду
    async void ListenTeamSpeak()
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream("PCIsland.TeamSpeak", PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                pluginConnected = true; RenderSpeakers();
                using var reader = new StreamReader(pipe);
                while (true)
                {
                    using var timeout = new CancellationTokenSource(3000);
                    var line = await reader.ReadLineAsync(timeout.Token);
                    if (line == null) break;
                    talkers = line.Split('\t').Skip(1).ToArray();
                    RenderSpeakers();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { status.Text = "TeamSpeak: " + e.Message; }
            pluginConnected = false; talkers = Array.Empty<string>(); RenderSpeakers();
            await Task.Delay(500);
        }
    }

    void RenderSpeakers()
    {
        teamSpeakState.Text = !prefs.TeamSpeak ? "○ Интеграция выключена" : pluginConnected ? "● Плагин подключён" : "○ Плагин не подключён";
        teamSpeakState.Foreground = prefs.TeamSpeak && pluginConnected ? Brushes.LimeGreen : Brushes.Gray;
        var names = prefs.TeamSpeak ? talkers : Array.Empty<string>();
        speakers.Opacity = capsule.Opacity;
        string key = string.Join("\t", names) + prefs.Theme + prefs.Glass + prefs.Scale;
        if (key == speakersKey) return;
        speakersKey = key;
        speakers.Children.Clear();
        speakers.LayoutTransform = new ScaleTransform(prefs.Scale, prefs.Scale);
        foreach (var name in names.Take(6).Concat(names.Length > 6 ? new[] { $"ещё {names.Length - 6}" } : Array.Empty<string>()))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = Brushes.LimeGreen,
                Margin = new(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 13, MaxWidth = 260,
                TextTrimming = TextTrimming.CharacterEllipsis });
            speakers.Children.Add(new Border { Child = row, Background = capsule.Background, BorderBrush = capsule.BorderBrush,
                BorderThickness = capsule.BorderThickness, CornerRadius = new(12), Padding = new(10, 4, 12, 4),
                Margin = new(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
        }
        capsule.BeginAnimation(MarginProperty, new ThicknessAnimation(new Thickness(0, names.Length > 0 ? 10 : 0, 0, 0),
            TimeSpan.FromMilliseconds(250)) { EasingFunction = new CubicEase() });
    }
}
