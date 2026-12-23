using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Windows.Threading;

namespace MyFilmsCatalogy;

public partial class MainWindow
{
    private readonly DispatcherTimer rotation = new() { Interval = TimeSpan.FromSeconds(5) };
    private Film[] top = [];
    private int position, generation;
    private bool paused;

    private void SetupRail()
    {
        paused = !SystemParameters.ClientAreaAnimation;
        UpdatePlay();
        Loaded += (_, _) => LoadRail();
        SizeChanged += (_, _) => Rail.Width = Math.Clamp(ActualWidth * 0.28, 268, 390);
        Viewport.SizeChanged += (_, _) => DrawRail();
        Viewport.MouseEnter += (_, _) => AnimateRail();
        Viewport.MouseLeave += (_, _) => AnimateRail();
        Viewport.IsVisibleChanged += (_, _) => { if (Viewport.IsVisible) DrawRail(); else StopFrames(); };
        Category.SelectionChanged += (_, _) => LoadRail();
        rotation.Tick += (_, _) =>
        {
            if (Rail.IsVisible && !paused && !Rail.IsMouseOver && !Viewport.IsMouseCaptured && !Category.IsDropDownOpen && IsActive) MoveRail(1);
        };
        Closed += (_, _) => { generation++; rotation.Stop(); StopFrames(); };
    }

    private async void LoadRail()
    {
        var current = ++generation;
        rotation.Stop();
        ResetGallery();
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

    private void ToggleRail(object sender, RoutedEventArgs e)
    {
        bool hide = Rail.Visibility == Visibility.Visible;
        Rail.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        ShowRail.Visibility = hide ? Visibility.Visible : Visibility.Collapsed;
        if (hide) rotation.Stop();
        else if (top.Length > 1) rotation.Start();
    }

    private readonly Model3DGroup scene = new();
    private readonly Dictionary<int, Material> textures = new();
    private readonly Stopwatch frameClock = new();
    private double cursor, target, hover, dragStart, dragOrigin, wheelRemainder;
    private bool dragging;

    private void ResetGallery()
    {
        StopFrames();
        Viewport.ReleaseMouseCapture();
        top = [];
        position = 0;
        cursor = target = wheelRemainder = 0;
        textures.Clear();
        scene.Children.Clear();
        Posters3D.Content = scene;
        Overlay.Visibility = Visibility.Collapsed;
        RankCounter.Text = "";
        RankProgress.Value = 0;
        Viewport.Cursor = Cursors.Arrow;
    }

    private Material Texture(int index)
    {
        if (textures.TryGetValue(index, out var texture)) return texture;
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            var bounds = new Rect(0, 0, 300, 450);
            dc.DrawRoundedRectangle(Brushes.MidnightBlue, null, bounds, 15, 15);
            try
            {
                if (top[index].Poster is string url)
                {
                    var bitmap = new BitmapImage(new Uri(url, UriKind.Absolute));
                    dc.DrawRoundedRectangle(new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill },
                        null, bounds, 15, 15);
                }
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
        return textures[index] = new DiffuseMaterial(new DrawingBrush(drawing));
    }

    private int Wrap(int number) => (number % top.Length + top.Length) % top.Length;

    private void DrawRail()
    {
        double w = Viewport.ActualWidth, h = Viewport.ActualHeight;
        if (top.Length == 0 || w < 1 || h < 1) return;
        Viewport.Cursor = dragging ? Cursors.SizeNS : Cursors.Hand;
        int nearest = (int)Math.Round(cursor);
        position = Wrap(nearest);
        double height = Math.Min(h * (.69 + .075 * hover), w * (1.29 + .13 * hover));
        double width = Math.Min(w * .97, height * .77);
        double side = Math.Max(95, height * .44);
        // Project each shared edge onto the curved strip, then leave a gap between cards.
        (double y, double depth) Edge(double offset)
        {
            double outer = Math.Max(0, Math.Abs(offset) - .5);
            double distance = Math.Min(.5, Math.Abs(offset)) * height + outer * side;
            return (Math.Sign(offset) * distance, 1 + outer * (.42 + .33 * hover));
        }

        int radius = top.Length == 1 ? 0 : 1 + (int)Math.Ceiling((h - height) / (2 * side));
        int slot = 0;
        for (int n = nearest - radius; n <= nearest + radius; n++)
        {
            var a = Edge(n - cursor - .5);
            var b = Edge(n - cursor + .5);
            if (a.y > h / 2 || b.y < -h / 2) continue;
            if (slot == scene.Children.Count)
            {
                var plane = new MeshGeometry3D
                {
                    TextureCoordinates = new PointCollection { new(0,0), new(1,0), new(1,1), new(0,1) },
                    TriangleIndices = new Int32Collection { 0,2,1, 0,3,2 }
                };
                scene.Children.Add(new GeometryModel3D { Geometry = plane });
            }
            var model = (GeometryModel3D)scene.Children[slot++];
            model.Material = Texture(Wrap(n));
            double x = width / (2*w);
            double y1 = -(a.y + 5) * a.depth / w, y2 = -(b.y - 5) * b.depth / w;
            ((MeshGeometry3D)model.Geometry).Positions = new Point3DCollection
            {
                new(-x,y1,1-a.depth), new(x,y1,1-a.depth),
                new(x,y2,1-b.depth), new(-x,y2,1-b.depth)
            };
        }
        while (scene.Children.Count > slot) scene.Children.RemoveAt(scene.Children.Count - 1);
        var film = top[position];
        Overlay.Visibility = Visibility.Visible;
        Overlay.DataContext = film;
        Overlay.Width = width;
        Overlay.Height = Math.Max(1, height - 10);
        Overlay.Opacity = dragging ? 0 : Math.Clamp(1 - Math.Abs(target - cursor) * 6, 0, 1);
        Synopsis.MaxHeight = 19 * Math.Clamp((int)((height - 180) / 19), 2, 6);
        Synopsis.Text = string.IsNullOrWhiteSpace(film.Overview) ? "Описание пока недоступно." : film.Overview;
        RankLabel.Text = $"#{position + 1}";
        RankCounter.Text = $"{position + 1:00}  /  {top.Length:00}";
        RankProgress.Maximum = top.Length;
        RankProgress.Value = position + 1;
    }

    private void AnimateRail()
    {
        if (top.Length == 0 || !Viewport.IsVisible) return;
        if (!SystemParameters.ClientAreaAnimation)
        {
            cursor = target;
            DrawRail();
            return;
        }
        if (frameClock.IsRunning) return;
        frameClock.Restart();
        CompositionTarget.Rendering += Frame;
    }

    private void StopFrames()
    {
        CompositionTarget.Rendering -= Frame;
        frameClock.Reset();
        cursor = target;
    }

    private void Frame(object? sender, EventArgs e)
    {
        double dt = frameClock.Elapsed.TotalSeconds;
        frameClock.Restart();
        double focus = Viewport.IsMouseOver ? 1 : 0;
        hover += (focus - hover) * (1 - Math.Exp(-14 * dt));
        cursor += (target - cursor) * (1 - Math.Exp(-24 * dt));
        if (Math.Abs(target - cursor) < .003 && Math.Abs(focus - hover) < .005)
        {
            hover = focus;
            StopFrames();
        }
        DrawRail();
    }

    private void MoveRail(int step)
    {
        if (top.Length < 2 || dragging) return;
        if (rotation.IsEnabled) { rotation.Stop(); rotation.Start(); }
        target = Math.Round(target) + step;
        AnimateRail();
    }

    private void ScrollRail(object sender, MouseWheelEventArgs e)
    {
        if (Category.IsDropDownOpen || top.Length < 2) return;
        wheelRemainder -= e.Delta / 120.0;
        int steps = (int)wheelRemainder;
        wheelRemainder -= steps;
        if (steps != 0) MoveRail(steps * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 3 : 1));
        e.Handled = true;
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        if (top.Length == 0) return;
        Viewport.Focus();
        dragStart = e.GetPosition(Viewport).Y;
        dragOrigin = cursor;
        Viewport.CaptureMouse();
    }

    private void DragPoster(object sender, MouseEventArgs e)
    {
        if (!Viewport.IsMouseCaptured || top.Length < 2) return;
        double delta = dragStart - e.GetPosition(Viewport).Y;
        if (!dragging && Math.Abs(delta) < SystemParameters.MinimumVerticalDragDistance) return;
        dragging = true;
        target = cursor = dragOrigin + delta / Math.Max(90, Overlay.Height * .42);
        DrawRail();
    }

    private void CancelDrag(object sender, MouseEventArgs e)
    {
        if (!dragging) return;
        dragging = false;
        target = Math.Round(cursor);
        AnimateRail();
    }

    private void EndDrag(object sender, MouseButtonEventArgs e)
    {
        if (!Viewport.IsMouseCaptured) return;
        bool click = !dragging;
        Viewport.ReleaseMouseCapture();
        if (!click) return;
        double y = e.GetPosition(Viewport).Y - Viewport.ActualHeight / 2;
        if (Math.Abs(y) > Overlay.Height / 2) MoveRail(Math.Sign(y));
        else OpenPoster();
    }

    private void RailKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up: MoveRail(-1); break;
            case Key.Down: MoveRail(1); break;
            case Key.Enter: OpenPoster(); break;
            default: return;
        }
        e.Handled = true;
    }

    private int speed = 1;

    private void ChangeSpeed(object sender, RoutedEventArgs e)
    {
        speed = speed == 4 ? 1 : speed * 2;
        rotation.Interval = TimeSpan.FromSeconds(5.0 / speed);
        Speed.Content = $"{speed}×";
        Speed.ToolTip = $"Интервал автопрокрутки — {rotation.Interval.TotalSeconds:0.##} с";
    }

    private void PreviousPoster(object sender, RoutedEventArgs e) => MoveRail(-1);
    private void NextPoster(object sender, RoutedEventArgs e) => MoveRail(1);
    private void TogglePlay(object sender, RoutedEventArgs e) { paused = !paused; UpdatePlay(); }
    private void UpdatePlay()
    {
        Pause.Content = paused ? "▶" : "Ⅱ";
        Pause.ToolTip = paused ? "Продолжить" : "Пауза";
    }

    private void OpenPoster()
    {
        if (!Find.IsEnabled || top.Length == 0) return;
        var film = top[position];
        var existing = library.Values.Select(Read).FirstOrDefault(f => f.PoiskId == film.PoiskId);
        if (existing == null && film.LegacyId is > 0 && library.TryGetValue(film.LegacyId.Value, out var old)
            && Read(old).PoiskId == null) existing = Read(old);
        int id = existing?.Id ?? Math.Min(0, library.Keys.DefaultIfEmpty().Min()) - 1;
        results = [film with { Id = id }];
        Query.Text = film.Title;
        message = "Из подборки по рейтингу Кинопоиска";
        Home(this, new RoutedEventArgs());
    }
}
