using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace MyFilmsCatalogy;

public partial class MainWindow
{
    private static readonly string TokenFile = Path.Combine(Catalog.Folder, "poiskkino.dpapi");

    private void LoadToken()
    {
        Token.Password = Environment.GetEnvironmentVariable("POISKKINO_TOKEN") ?? "";
        TokenStatus.Text = Token.Password.Length > 0 ? "Из POISKKINO_TOKEN" : "Токен не сохранён";
        try
        {
            if (File.Exists(TokenFile))
            {
                var bytes = ProtectedData.Unprotect(File.ReadAllBytes(TokenFile), null, DataProtectionScope.CurrentUser);
                try { Token.Password = Encoding.UTF8.GetString(bytes); }
                finally { CryptographicOperations.ZeroMemory(bytes); }
                TokenStatus.Text = "Сохранён для вашего профиля Windows";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            TokenStatus.Text = "Не удалось прочитать токен. Сохраните его заново.";
        }
        Token.PasswordChanged += (_, _) => TokenStatus.Text = "Изменения не сохранены";
    }

    private void SaveToken(object sender, RoutedEventArgs e)
    {
        var token = Token.Password.Trim();
        if (token.Length == 0) { TokenStatus.Text = "Введите токен"; return; }
        var bytes = Encoding.UTF8.GetBytes(token);
        try
        {
            Directory.CreateDirectory(Catalog.Folder);
            var encrypted = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(TokenFile + ".tmp", encrypted);
            File.Move(TokenFile + ".tmp", TokenFile, true);
            LoadRail();
            TokenStatus.Text = "Сохранён для вашего профиля Windows";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            TokenStatus.Text = "Не удалось сохранить токен";
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private void ForgetToken(object sender, RoutedEventArgs e)
    {
        try
        {
            File.Delete(TokenFile);
            Token.Clear();
            LoadRail();
            TokenStatus.Text = string.IsNullOrEmpty(Environment.GetEnvironmentVariable("POISKKINO_TOKEN"))
                ? "Токен удалён" : "При запуске загрузится POISKKINO_TOKEN";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TokenStatus.Text = "Не удалось удалить токен";
        }
    }
}
