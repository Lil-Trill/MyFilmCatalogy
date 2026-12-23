using Microsoft.EntityFrameworkCore;
using System.IO;
using System.Text.Json.Serialization;

namespace MyFilmsCatalogy;

public record Film(
    [property:JsonPropertyName("id")] int Id,
    [property:JsonPropertyName("title")] string Title,
    [property:JsonPropertyName("release_date")] string? Date = null,
    [property:JsonPropertyName("poster_path")] string? Path = null,
    [property:JsonPropertyName("overview")] string? Overview = null,
    int? PoiskId = null, string? Details = null, int? LegacyId = null)
{
    [JsonIgnore]
    public string Year => Date is {Length: >=4} ? Date[..4] : "";
    [JsonIgnore]
    public string? RemotePoster => PoiskId != null ? Path :
        Path == null ? null : "https://image.tmdb.org/t/p/w185" + Path;
    [JsonIgnore]
    public string? Poster => Posters.Local(this) ?? RemotePoster;
}

public class Entry
{
    public int Id { get; set; }
    public string Data { get; set; } = "";
    public bool Watched { get; set; }
}

public class Review
{
    [System.ComponentModel.DataAnnotations.Key]
    [System.ComponentModel.DataAnnotations.Schema.ForeignKey(nameof(Entry))]
    public int FilmId { get; set; }
    public Entry Entry { get; set; } = null!;
    public int? Score { get; set; }
    public string Notes { get; set; } = "";
}

public class Catalog : DbContext
{
    public DbSet<Entry> Films => Set<Entry>();
    public DbSet<Review> Reviews => Set<Review>();

    public void Initialize()
    {
        Database.EnsureCreated();
        // EnsureCreated does not extend an existing catalog.
        Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS Reviews (
                FilmId INTEGER PRIMARY KEY REFERENCES Films(Id) ON DELETE CASCADE,
                Score INTEGER NULL CHECK (Score BETWEEN 1 AND 10),
                Notes TEXT NOT NULL
            )
            """);
    }
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyFilmsCatalogy");
    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        Directory.CreateDirectory(Folder);
        options.UseSqlite(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder {
            DataSource = Path.Combine(Folder, "films.db"), ForeignKeys = true }.ToString());
    }
}
