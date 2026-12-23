using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace MyFilmsCatalogy;

internal record Article(string Source, string Title, string Summary, DateTimeOffset Published, Uri Link, Uri? Photo)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Caption => $"{Source}   •   {Published.ToLocalTime():dd.MM.yyyy HH:mm}";
}

internal static class NewsFeed
{
    internal const string Kino = "Кинопоиск", FilmRu = "Film.ru";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 6000000 };
    private static readonly string Folder = Path.Combine(Catalog.Folder, "news");
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(150);

    static NewsFeed()
    {
        Client.DefaultRequestHeaders.UserAgent.ParseAdd("MyFilmsCatalogy/1.0");
        Client.DefaultRequestHeaders.Accept.ParseAdd("*/*");
    }

    internal static async Task<Article[]> Fetch(string source)
    {
        var url = source == Kino ? "https://www.kinopoisk.ru/news.rss" : "https://www.film.ru/rss.xml";
        using var stream = new MemoryStream(await Client.GetByteArrayAsync(url).ConfigureAwait(false));
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        var result = new List<Article>();
        foreach (var item in XDocument.Load(reader).Descendants("item"))
        {
            string Field(string name) => item.Element(name)?.Value.Trim() ?? "";
            if (!Uri.TryCreate(Field("link"), UriKind.Absolute, out var link) || !Allowed(link, source) ||
                Field("title") == "" || !DateTimeOffset.TryParse(Field("pubDate"), out var date)) continue;
            var html = Field("description");
            var photo = item.Element("enclosure")?.Attribute("url")?.Value ??
                Regex.Match(html, """<img\b[^>]*?\bsrc\s*=\s*["']([^"']+)""", RegexOptions.IgnoreCase, Timeout).Groups[1].Value;
            var summary = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", " ", RegexOptions.None, Timeout));
            summary = Regex.Replace(summary, @"\s+", " ", RegexOptions.None, Timeout).Trim();
            if (summary.EndsWith("Подробнее...")) summary = summary[..^"Подробнее...".Length].TrimEnd();
            var image = Uri.TryCreate(photo, UriKind.Absolute, out var uri) && AllowedImage(uri) ? uri : null;
            if (image?.Host == "avatars.mds.yandex.net" && image.AbsolutePath.EndsWith("/orig"))
                image = new Uri(image, "960x540");
            result.Add(new(source, WebUtility.HtmlDecode(Field("title")), summary, date, link, image));
            if (result.Count == 40) break;
        }
        return result.Count == 0 ? throw new InvalidDataException() : result.ToArray();
    }

    internal static bool Allowed(Uri link, string source) => link.IsAbsoluteUri && link.Scheme == "https" &&
        (source == Kino ? link.Host is "www.kinopoisk.ru" or "kinopoisk.ru" : link.Host is "film.ru" or "www.film.ru");
    private static bool AllowedImage(Uri url) => url.IsAbsoluteUri && url.Scheme == "https" &&
        url.Host is "avatars.mds.yandex.net" or "www.film.ru" or "film.ru";

    internal static T Read<T>(string name, T fallback)
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(Folder,name))) ?? fallback; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return fallback; }
    }

    internal static bool Write<T>(string name, T data)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var file = Path.Combine(Folder,name);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(data));
            File.Move(file + ".tmp", file, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string PathFor(Uri uri) => Path.Combine(Folder,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri))) + ".jpg");

    internal static string? Cached(Article article) =>
        article.Photo is { } uri && AllowedImage(uri) && File.Exists(PathFor(uri)) ? PathFor(uri) : null;

    internal static async Task CachePhotos(Article[] articles)
    {
        var urls = articles.Select(a => a.Photo).OfType<Uri>().Where(AllowedImage).Distinct().ToArray();
        await Parallel.ForEachAsync(urls, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (uri, ct) =>
        {
            var path = PathFor(uri);
            if (File.Exists(path)) return;
            try
            {
                using var response = await Client.GetAsync(uri, ct);
                if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType?.StartsWith("image/") != true) return;
                await File.WriteAllBytesAsync(path + ".tmp", await response.Content.ReadAsByteArrayAsync(ct), ct);
                File.Move(path + ".tmp", path, true);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException) { }
        });
        try
        {
            foreach (var file in Directory.EnumerateFiles(Folder, "*.jpg").Except(urls.Select(PathFor)))
                File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
