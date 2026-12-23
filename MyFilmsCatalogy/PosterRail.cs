using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MyFilmsCatalogy;

public partial class MainWindow
{
    private record Ranked(Film Film, string Rank);
    private readonly DispatcherTimer rotation = new() { Interval = TimeSpan.FromSeconds(5) };
    private Film[] top = [];
    private int position, generation;
    private bool moving, paused;

    private void SetupRail()
    {
        paused = !SystemParameters.ClientAreaAnimation;
        UpdatePlay();
        Loaded += (_, _) => LoadRail();
        SizeChanged += (_, _) => { if (!moving && top.Length > 1) DrawRail(); };
        Category.SelectionChanged += (_, _) => LoadRail();
        rotation.Tick += (_, _) =>
        {
            if (!paused && !Rail.IsMouseOver && !Category.IsDropDownOpen && IsActive) MoveRail(1);
        };
        Closed += (_, _) => { generation++; rotation.Stop(); };
    }

    private async void LoadRail()
    {
        var current = ++generation;
        rotation.Stop();
        Slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
        moving = false;
        position = 0;
        top = [];
        Strip.ItemsSource = null;
        var token = Token.Password.Trim();
        if (token.Length == 0)
        {
            RailHint.Text = "Сохраните ключ ПоискКино, чтобы увидеть подборку.";
            return;
        }
        RailHint.Text = "Загружаем подборку…";
        try
        {
            var type = (string)((ComboBoxItem)Category.SelectedItem).Tag;
            var films = await PoiskKino.Top(type, token);
            if (current != generation) return;
            top = films;
            RailHint.Text = top.Length == 0 ? "Нет постеров для этой категории." : "";
            DrawRail();
            if (top.Length > 1) rotation.Start();
        }
        catch (Exception ex)
        {
            if (current != generation) return;
            RailHint.Text = ex switch
            {
                HttpRequestException { StatusCode: System.Net.HttpStatusCode.TooManyRequests } => "Лимит запросов исчерпан.",
                HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden } => "Проверьте ключ и доступ к подборкам.",
                _ => "Подборка недоступна. Выберите категорию ещё раз."
            };
        }
    }

    private void DrawRail()
    {
        Slide.Y = top.Length > 1 ? -284 : 0;
        if (top.Length == 0) return;
        var count = top.Length == 1 ? 1 : (int)Math.Ceiling(ActualHeight / 284) + 2;
        Strip.ItemsSource = Enumerable.Range(top.Length == 1 ? 0 : -1, count).Select(i =>
        {
            var index = (position + i + top.Length) % top.Length;
            return new Ranked(top[index], $"#{index + 1}");
        }).ToArray();
    }

    private void MoveRail(int step)
    {
        if (moving || top.Length < 2) return;
        moving = true;
        var current = generation;
        var animation = new DoubleAnimation(-284, -284 * (1 + step),
            TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 420 : 1))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        animation.Completed += (_, _) =>
        {
            if (current != generation) return;
            position = (position + step + top.Length) % top.Length;
            moving = false;
            DrawRail();
        };
        Slide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, animation);
    }

    private void ScrollRail(object sender, MouseWheelEventArgs e)
    {
        if (Category.IsDropDownOpen) return;
        MoveRail(e.Delta > 0 ? -1 : 1);
        e.Handled = true;
    }

    private void PreviousPoster(object sender, RoutedEventArgs e) => MoveRail(-1);
    private void NextPoster(object sender, RoutedEventArgs e) => MoveRail(1);
    private void TogglePlay(object sender, RoutedEventArgs e) { paused = !paused; UpdatePlay(); }
    private void UpdatePlay()
    {
        Pause.Content = paused ? "▶" : "Ⅱ";
        Pause.ToolTip = paused ? "Продолжить" : "Пауза";
    }

    private void OpenPoster(object sender, RoutedEventArgs e)
    {
        if (!Find.IsEnabled || moving) return;
        var film = ((Ranked)((Button)sender).DataContext).Film;
        var existing = library.Values.Select(Read).FirstOrDefault(f => f.PoiskId == film.PoiskId);
        if (existing == null && film.LegacyId is > 0 && library.TryGetValue(film.LegacyId.Value, out var old)
            && Read(old).PoiskId == null) existing = Read(old);
        int id = existing?.Id ?? Math.Min(0, library.Keys.DefaultIfEmpty().Min()) - 1;
        results = [film with { Id = id }];
        Query.Text = film.Title;
        message = "Из подборки по рейтингу Кинопоиска";
        Home(sender, e);
    }
}
