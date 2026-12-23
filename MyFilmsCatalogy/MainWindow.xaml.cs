using System.Windows;
using System.Net.Http;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace MyFilmsCatalogy;

public partial class MainWindow : Window
{
    private record Card(Film Film, string Status, Visibility CanRemove, Review? Personal = null)
    {
        public Visibility Rated => Personal?.Score == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility HasNotes => string.IsNullOrEmpty(Personal?.Notes) ? Visibility.Collapsed : Visibility.Visible;
        public System.Windows.Media.Brush Badge => ScoreColor(Personal?.Score ?? 0);
    }
    private Dictionary<int, Review> reviews = new();
    private Dictionary<int, Entry> library = new();
    private Film[] results = [];
    private bool? watched;
    private string message = "Введите название фильма. Для поиска нужен ключ ПоискКино. Без него можно добавить фильм вручную.";

    public MainWindow()
    {
        InitializeComponent();
        LoadToken();
        try
        {
            using var db = new Catalog();
            db.Initialize();
            SetupReviews();
            reviews = db.Reviews.AsNoTracking().ToDictionary(r => r.FilmId);
            SetupTheme();
            SetupRail();
            SetupNews();
            library = db.Films.AsNoTracking().ToDictionary(e => e.Id);
            Refresh();
            Query.Focus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Не удалось открыть коллекцию");
            throw;
        }
    }

    private static Film Read(Entry entry) => JsonSerializer.Deserialize<Film>(entry.Data)!;

    private void Refresh()
    {
        Rail.Visibility = newsOpen || ShowRail.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        ShowRail.IsEnabled = !newsOpen;
        News.Visibility = newsOpen ? Visibility.Visible : Visibility.Collapsed;
        Library.Visibility = newsOpen ? Visibility.Collapsed : Visibility.Visible;
        Later.Content = $"Буду смотреть   {library.Values.Count(e => !e.Watched)}";
        Done.Content = $"Просмотрено   {library.Values.Count(e => e.Watched)}";
        SearchBar.Visibility = watched == null ? Visibility.Visible : Visibility.Collapsed;
        Heading.Text = watched switch { null => "Поиск фильмов", true => "Просмотрено", false => "Буду смотреть" };
        var films = watched == null ? results :
            library.Values.Where(e => e.Watched == watched).Select(Read).OrderBy(f => f.Title).ToArray();
        Hint.Text = watched == null ? message : films.Length == 0 ? "Здесь пока пусто. Добавьте фильм через поиск." : $"Фильмов в списке — {films.Length}";
        Cards.ItemsSource = films.Select(f => library.TryGetValue(f.Id, out var item)
            ? new Card(f, item.Watched ? "✓ Просмотрено" : "Буду смотреть", Visibility.Visible, reviews.GetValueOrDefault(f.Id))
            : new Card(f, "", Visibility.Collapsed)).ToArray();
    }

    private void Home(object sender, RoutedEventArgs e) { newsOpen = false; watched = null; Refresh(); Query.Focus(); }
    private void ShowLater(object sender, RoutedEventArgs e) { newsOpen = false; watched = false; Refresh(); }
    private void ShowDone(object sender, RoutedEventArgs e) { newsOpen = false; watched = true; Refresh(); }

    private async void Search(object sender, RoutedEventArgs e)
    {
        var title = Query.Text.Trim();
        var token = Token.Password.Trim();
        if (title == "") { Hint.Text = "Введите название фильма."; return; }
        if (token == "") { Hint.Text = "Введите ключ ПоискКино слева или нажмите «+ Вручную»."; return; }
        Find.IsEnabled = false;
        results = [];
        message = "Ищем фильмы…";
        Refresh();
        try
        {
            results = await PoiskKino.Search(title, token, library.Values.Select(Read).ToArray());
            message = results.Length == 0 ? "Совпадений нет." : $"По запросу «{title}» показано фильмов — {results.Length}";
        }
        catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
        { message = "ПоискКино отклонил ключ. Проверьте ключ и права доступа."; }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
        { message = "Лимит запросов ПоискКино исчерпан. Попробуйте позже."; }
        catch (OperationCanceledException) { message = "ПоискКино не ответил вовремя. Повторите поиск."; }
        catch (FormatException) { message = "Проверьте формат ключа ПоискКино."; }
        catch (Exception ex) { message = "Ошибка поиска. " + ex.Message; }
        finally { Find.IsEnabled = true; Refresh(); }
    }

    private void Manual(object sender, RoutedEventArgs e)
    {
        if (!Find.IsEnabled) return;
        string title = Query.Text.Trim();
        if (title == "") { Hint.Text = "Введите название фильма."; return; }
        var existing = library.Values.FirstOrDefault(x => string.Equals(Read(x).Title, title, StringComparison.OrdinalIgnoreCase));
        if (existing != null) { watched = existing.Watched; Refresh(); return; }
        int id = Math.Min(0, library.Keys.Concat(results.Select(f => f.Id)).DefaultIfEmpty().Min()) - 1;
        if (Save(new Film(id, title), false)) { watched = false; Refresh(); }
    }

    private static Film Selected(object sender) => ((Card)((FrameworkElement)sender).DataContext).Film;
    private void Plan(object sender, RoutedEventArgs e) => Save(Selected(sender), false);
    private void Watch(object sender, RoutedEventArgs e) => Save(Selected(sender), true);
    private void Remove(object sender, RoutedEventArgs e)
    {
        var film = Selected(sender);
        if (MessageBox.Show($"Удалить «{film.Title}» из коллекции вместе с оценкой и заметками?", "MyFilms", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            Save(film, null);
    }

    private bool Save(Film film, bool? status, Review? changes = null)
    {
        try
        {
            using var db = new Catalog();
            var entry = db.Films.Find(film.Id);
            if (status == null)
            {
                if (entry != null) db.Films.Remove(entry);
            }
            else
            {
                entry ??= db.Films.Add(new Entry { Id = film.Id }).Entity;
                entry.Data = JsonSerializer.Serialize(film);
                entry.Watched = status.Value;
            }
            if (changes != null)
            {
                var old = db.Reviews.Find(film.Id);
                if (changes.Score == null && changes.Notes.Length == 0)
                {
                    if (old != null) db.Reviews.Remove(old);
                }
                else
                {
                    old ??= db.Reviews.Add(new Review { FilmId = film.Id }).Entity;
                    old.Score = changes.Score;
                    old.Notes = changes.Notes;
                }
            }
            db.SaveChanges();
            reviews = db.Reviews.AsNoTracking().ToDictionary(r => r.FilmId);
            if (status != null) _ = Posters.Cache(film);
            library = db.Films.AsNoTracking().ToDictionary(x => x.Id);
            Refresh();
            return true;
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Ошибка сохранения"); return false; }
    }
}
