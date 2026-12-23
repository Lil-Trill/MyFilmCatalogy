using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

namespace MyFilmsCatalogy;

public partial class MainWindow
{
    static readonly string ThemeFile = Path.Combine(Catalog.Folder, "theme.txt");
    static readonly HttpClient Feed = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4000000 };
    bool newsOpen;
    bool loading;
    record Article(string Title, string Summary, string Date, Uri Link);

    void SetupTheme()
    {
        int mode = 0;
        try { if (File.Exists(ThemeFile)) int.TryParse(File.ReadAllText(ThemeFile), out mode); }
        catch (Exception ex) { Debug.WriteLine(ex); }
        Theme.SelectedIndex = Math.Clamp(mode, 0, 2);
        ApplyTheme();
        Theme.SelectionChanged += (_, _) => {
            ApplyTheme();
            try { File.WriteAllText(ThemeFile, Theme.SelectedIndex.ToString()); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Не удалось сохранить тему"); }
        };
        SystemEvents.UserPreferenceChanged += OnPreference;
        Closed += (_, _) => SystemEvents.UserPreferenceChanged -= OnPreference;
    }

    void OnPreference(object sender, UserPreferenceChangedEventArgs e)
        => Dispatcher.InvokeAsync(ApplyTheme);

    void ApplyTheme()
    {
        bool light = Theme.SelectedIndex == 1;
        if (Theme.SelectedIndex == 2)
            light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is not 0;
        foreach (var (key, dark, bright) in new[] {
            ("Base","#101118","#F3F4FA"), ("Panel","#191A25","#E5E7F4"),
            ("Text","#F6F5FF","#171827"), ("Muted","#BBB9D4","#515369"),
            ("Accent","#BBACFF","#5634AD"), ("Card","#1D1F2C","#FFFFFF"),
            ("Field","#232537","#FFFFFF"), ("ButtonFill","#303145","#515575"),
            ("Placeholder","#292B3B","#ECECF6")
        }) Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(light ? bright : dark));
    }

    async void OpenNews(object sender, RoutedEventArgs e)
    {
        newsOpen = true;
        Refresh();
        if (loading || (sender != Reload && Stories.ItemsSource != null)) return;
        loading = true;
        Reload.IsEnabled = false;
        FeedStatus.Text = "Загружаем новости…";
        try
        {
            using var stream = new MemoryStream(await Feed.GetByteArrayAsync("https://www.film.ru/rss.xml"));
            var articles = ParseFeed(stream);
            if (articles.Length == 0) throw new InvalidDataException();
            Stories.ItemsSource = articles;
            FeedStatus.Text = $"Film.ru   •   Обновлено в {DateTime.Now:HH:mm}";
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            FeedStatus.Text = "Не удалось обновить ленту Film.ru. Попробуйте позже.";
        }
        finally { loading = false; Reload.IsEnabled = true; }
    }

    static Article[] ParseFeed(Stream stream)
    {
        var items = new List<Article>();
        foreach (var item in XDocument.Load(stream).Descendants("item"))
        {
            string Field(string name) => item.Element(name)?.Value.Trim() ?? "";
            if (!Uri.TryCreate(Field("link"), UriKind.Absolute, out var link) ||
                link.Scheme is not ("http" or "https") || link.Host is not ("www.film.ru" or "film.ru") ||
                Field("title") == "") continue;
            var summary = WebUtility.HtmlDecode(Regex.Replace(Field("description"), "<[^>]*>", " ", RegexOptions.None, TimeSpan.FromMilliseconds(100)));
            var date = DateTimeOffset.TryParse(Field("pubDate"), out var d) ? d.ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "";
            items.Add(new(WebUtility.HtmlDecode(Field("title")), summary.Trim(), date, link));
            if (items.Count == 40) break;
        }
        return items.ToArray();
    }

    void ReadArticle(object sender, RoutedEventArgs e)
    {
        var article = (Article)((Button)sender).DataContext;
        try { Process.Start(new ProcessStartInfo(article.Link.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Не удалось открыть браузер"); }
    }
}
