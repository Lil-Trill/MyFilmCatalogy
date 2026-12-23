using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyFilmsCatalogy;

public partial class MainWindow
{
    private record Story(Article Item, BitmapImage? Picture, bool Unread)
    {
        public Visibility PhotoVisible => Picture == null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility DotVisible => Unread ? Visibility.Visible : Visibility.Collapsed;
    }

    private readonly DispatcherTimer updateNews = new() { Interval = TimeSpan.FromMinutes(30) };
    private readonly DispatcherTimer changeHeadline = new() { Interval = TimeSpan.FromSeconds(8) };
    private Article[] articles = [];
    private Story[] featuredStories = [];
    private readonly Dictionary<Uri, BitmapImage> pictures = new();
    private HashSet<Uri> read = [];
    private int headline;
    private static readonly string[] sources = [NewsFeed.Kino, NewsFeed.FilmRu];

    private void SetupNews()
    {
        articles = NewsFeed.Read<Article[]>("feed.json", [])
            .Where(a => a?.Link != null && sources.Contains(a.Source) && NewsFeed.Allowed(a.Link, a.Source)).ToArray();
        read = NewsFeed.Read<HashSet<Uri>>("read.json", []);
        SourceFilter.SelectionChanged += (_, _) => { NewsScroll.ScrollToTop(); DisplayNews(); };
        updateNews.Tick += async (_, _) => await RefreshNews();
        changeHeadline.Tick += (_, _) =>
        {
            if (newsOpen && IsActive && !Banner.IsMouseOver && !Banner.IsKeyboardFocusWithin &&
                SystemParameters.ClientAreaAnimation && featuredStories.Length > 1) ShowHeadline(headline + 1);
        };
        Loaded += async (_, _) =>
        {
            updateNews.Start();
            changeHeadline.Start();
            DisplayNews();
            foreach (var pair in await Task.Run(() => DecodePhotos(articles))) pictures[pair.Key] = pair.Value;
            DisplayNews();
            await RefreshNews();
        };
        Closed += (_, _) => { updateNews.Stop(); changeHeadline.Stop(); };
    }

    private async void OpenNews(object sender, RoutedEventArgs e)
    {
        newsOpen = true;
        Refresh();
        if (sender == Reload) await RefreshNews();
    }

    private async Task RefreshNews()
    {
        if (loading) return;
        loading = true;
        Reload.IsEnabled = false;
        FeedStatus.Text = articles.Length > 0 ? "Показываем сохранённые статьи. Проверяем обновления…" : "Загружаем новости…";
        try
        {
            var feeds = await Task.WhenAll(sources.Select(async source =>
            {
                try { return (source, items: await NewsFeed.Fetch(source), fresh: true); }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    return (source, items: articles.Where(a => a.Source == source).ToArray(), fresh: false);
                }
            }));
            articles = feeds.SelectMany(x => x.items).DistinctBy(x => x.Link).OrderByDescending(x => x.Published).ToArray();
            var failed = feeds.Where(x => !x.fresh).Select(x => x.source).ToArray();
            var status = failed.Length == 0 ? $"Обновлено в {DateTime.Now:HH:mm}   •   Автообновление каждые 30 минут" :
                "Не удалось обновить: " + string.Join(", ", failed) + (articles.Length > 0 ? ". Доступны сохранённые материалы." : ".");
            if (failed.Length < sources.Length && !NewsFeed.Write("feed.json", articles))
                status += " Не удалось сохранить ленту.";
            DisplayNews();
            FeedStatus.Text = status;
            if (failed.Length != sources.Length) await NewsFeed.CachePhotos(articles);
            var missing = articles.Where(a => a.Photo != null && !pictures.ContainsKey(a.Photo)).ToArray();
            var decoded = await Task.Run(() => DecodePhotos(missing));
            foreach (var pair in decoded) pictures[pair.Key] = pair.Value;
            foreach (var url in pictures.Keys.Where(url => !articles.Any(a => a.Photo == url)).ToArray()) pictures.Remove(url);
            DisplayNews();
        }
        catch (Exception ex) { Debug.WriteLine(ex); FeedStatus.Text = "Не удалось обновить ленту. Попробуйте позже."; }
        finally { loading = false; Reload.IsEnabled = true; }
    }

    private static Dictionary<Uri, BitmapImage> DecodePhotos(Article[] items)
    {
        var images = new Dictionary<Uri, BitmapImage>();
        foreach (var article in items)
        {
            try
            {
                if (NewsFeed.Cached(article) is not string path) continue;
                using var stream = File.OpenRead(path);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.DecodePixelWidth = 920;
                image.EndInit();
                image.Freeze();
                images[article.Photo!] = image;
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
        return images;
    }

    private void DisplayNews()
    {
        var unread = articles.Count(a => !read.Contains(a.Link));
        NewsButton.Content = unread > 0 ? $"Новости   •   {unread}" : "Новости";
        var index = SourceFilter.SelectedIndex;
        var list = articles.Where(a => index <= 0 || a.Source == sources[index - 1])
            .Select(a => new Story(a, a.Photo == null ? null : pictures.GetValueOrDefault(a.Photo), !read.Contains(a.Link))).ToArray();
        Stories.ItemsSource = list;
        NewsEmpty.Visibility = list.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Banner.Visibility = list.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var selected = (Hero.DataContext as Story)?.Item.Link;
        featuredStories = list.Where(s => s.Picture != null).Take(5).ToArray();
        if (featuredStories.Length == 0) featuredStories = list.Take(5).ToArray();
        if (featuredStories.Length > 0) ShowHeadline(Math.Max(0, Array.FindIndex(featuredStories, s => s.Item.Link == selected)));
    }

    private void ShowHeadline(int next)
    {
        int count = featuredStories.Length;
        if (count == 0) return;
        headline = (next + count) % count;
        Hero.DataContext = featuredStories[headline];
        Counter.Text = $"{headline + 1} / {count}";
        if (SystemParameters.ClientAreaAnimation)
            Hero.BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(440)));
    }

    private void BackStory(object sender, RoutedEventArgs e) => ShowHeadline(headline - 1);
    private void ForwardStory(object sender, RoutedEventArgs e) => ShowHeadline(headline + 1);

    private void ReadArticle(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is not Story story) return;
        var item = story.Item;
        if (!NewsFeed.Allowed(item.Link, item.Source)) return;
        try
        {
            Process.Start(new ProcessStartInfo(item.Link.AbsoluteUri) { UseShellExecute = true });
            if (read.Add(item.Link))
            {
                if (!NewsFeed.Write("read.json", read)) FeedStatus.Text = "Не удалось сохранить статус прочтения.";
                DisplayNews();
            }
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Не удалось открыть браузер"); }
    }
}
