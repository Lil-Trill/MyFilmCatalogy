using Microsoft.EntityFrameworkCore;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace MyFilmsCatalogy;

public record Film(
    [property:JsonPropertyName("id")] int Id,
    [property:JsonPropertyName("title")] string Title,
    [property:JsonPropertyName("release_date")] string? Date = null,
    [property:JsonPropertyName("poster_path")] string? Path = null,
    [property:JsonPropertyName("overview")] string? Overview = null)
{
    public string Year => Date is {Length: >=4} ? Date[..4] : "";
    public string? Poster => Path == null ? null : "https://image.tmdb.org/t/p/w185" + Path;
}

public class Entry
{
    public int Id { get; set; }
    public string Data { get; set; } = "";
    public bool Watched { get; set; }
}

public class Catalog : DbContext
{
    public DbSet<Entry> Films => Set<Entry>();
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyFilmsCatalogy");
    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        Directory.CreateDirectory(Folder);
        options.UseSqlite(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder {
            DataSource = Path.Combine(Folder, "films.db") }.ToString());
    }
}

public static class Tmdb
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };
    private record Response(Film[] Results);
    public static async Task<Film[]> Search(string query, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            "https://api.themoviedb.org/3/search/movie?language=ru-RU&query=" + Uri.EscapeDataString(query));
        request.Headers.Authorization = new("Bearer", token);
        using var response = await Client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Response>())?.Results ?? [];
    }
}
