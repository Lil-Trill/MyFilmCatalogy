using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace MyFilmsCatalogy;

internal static class PoiskKino
{
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(15) };

    private record Response(Movie[] Docs);
    private record Image(string? Url, string? PreviewUrl);
    private record Ratings(double? Kp, double? Imdb);
    private record Genre(string? Name);
    private record External(int? Tmdb);
    private record Movie(int Id, string? Name, string? AlternativeName, string? EnName,
        int? Year, string? Description, string? ShortDescription, Image? Poster,
        Ratings? Rating, Genre[]? Genres, int? MovieLength, External? ExternalId, bool? IsSeries);

    public static async Task<Film[]> Search(string query, string token, IEnumerable<Film> saved)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://api.poiskkino.dev/v1.5/movie/search?page=1&limit=20&query=" + Uri.EscapeDataString(query));
        request.Headers.Add("X-API-KEY", token);
        using var response = await Client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await Parse(response.Content, saved);
    }

    internal static async Task<Film[]> Parse(HttpContent content, IEnumerable<Film> saved)
    {
        var data = await content.ReadFromJsonAsync<Response>();
        return Map(data ?? throw new JsonException(), saved);
    }

    public static async Task<Film[]> Top(string type, string token)
    {
        var path = Path.Combine(Catalog.Folder, $"top-{type}.json");
        if (File.Exists(path) && File.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddDays(-1))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<Film[]>(await File.ReadAllTextAsync(path));
                if (cached is { Length: > 0 }) return cached;
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        }
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.poiskkino.dev/v1.5/movie?type={type}&limit=20&votes.kp=10000-999999999&sortField=rating.kp&sortType=-1&notNullFields=poster.url" +
            "&selectFields=id&selectFields=name&selectFields=alternativeName&selectFields=year&selectFields=poster&selectFields=rating&selectFields=description&selectFields=genres&selectFields=movieLength&selectFields=externalId&selectFields=isSeries");
        request.Headers.Add("X-API-KEY", token);
        using var response = await Client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<Response>() ?? throw new JsonException();
        var films = Map(data, []).Where(f => f.Path != null).ToArray();
        try { await File.WriteAllTextAsync(path, JsonSerializer.Serialize(films)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return films;
    }

    private static string? First(params string?[] values) =>
        values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

    private static Film[] Map(Response response, IEnumerable<Film> saved)
    {
        var library = saved.ToArray();
        var next = Math.Min(0, library.Select(f => f.Id).DefaultIfEmpty().Min());
        var films = new List<Film>();
        foreach (var m in (response.Docs ?? throw new JsonException()).DistinctBy(m => m.Id))
        {
            var title = First(m.Name, m.AlternativeName, m.EnName);
            if (m.Id <= 0 || title == null) continue;
            var old = library.FirstOrDefault(f => f.PoiskId == m.Id);
            if (old == null && m.IsSeries != true && m.ExternalId?.Tmdb is > 0)
                old = library.FirstOrDefault(f => f.PoiskId == null && f.Id == m.ExternalId.Tmdb
                    && films.All(x => x.Id != f.Id));
            var details = new List<string>();
            if (m.Rating?.Kp > 0) details.Add($"КП {m.Rating.Kp:0.0}");
            if (m.Rating?.Imdb > 0) details.Add($"IMDb {m.Rating.Imdb:0.0}");
            if (m.MovieLength > 0) details.Add($"{m.MovieLength} мин");
            details.AddRange((m.Genres ?? []).Select(g => g.Name).OfType<string>());
            var poster = First(m.Poster?.PreviewUrl, m.Poster?.Url);
            if (!Uri.TryCreate(poster, UriKind.Absolute, out var uri) || uri.Scheme != "https") poster = null;
            films.Add(new Film(old?.Id ?? --next, title, m.Year?.ToString() ?? old?.Date,
                poster ?? old?.RemotePoster, First(m.Description, m.ShortDescription, old?.Overview),
                m.Id, string.Join(" · ", details), m.IsSeries == true ? null : m.ExternalId?.Tmdb));
        }
        return films.ToArray();
    }
}

internal static class Posters
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 8000000 };
    private static string FileName(int id) => Path.Combine(Catalog.Folder, "posters", $"{id}.jpg");
    public static string? Local(Film film) =>
        film.PoiskId is int id && File.Exists(FileName(id)) ? FileName(id) : null;

    public static async Task Cache(Film film)
    {
        if (film.PoiskId is not int id || Local(film) != null || film.RemotePoster == null) return;
        var path = FileName(id);
        try
        {
            using var response = await Client.GetAsync(film.RemotePoster);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType?.StartsWith("image/") != true) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + Guid.NewGuid() + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temp, await response.Content.ReadAsByteArrayAsync());
                File.Move(temp, path, true);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException)
        {
            // The saved URL remains available when the offline copy cannot be written.
        }
    }
}
