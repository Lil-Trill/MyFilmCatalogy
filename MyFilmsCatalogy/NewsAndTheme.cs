using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyFilmsCatalogy;

public partial class MainWindow
{
    static readonly string ThemeFile = Path.Combine(Catalog.Folder, "theme.txt");
    bool newsOpen;
    bool loading;

    void SetupTheme()
    {
        int mode = 0;
        try { if (File.Exists(ThemeFile)) int.TryParse(File.ReadAllText(ThemeFile), out mode); }
        catch (Exception ex) { Debug.WriteLine(ex); }
        SourceInitialized += (_, _) => ApplyTheme();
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

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void TintCaption(bool light)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || SystemParameters.HighContrast) return;
        void Set(int attribute, int value) => DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));
        Set(20, light ? 0 : 1); // DWMWA_USE_IMMERSIVE_DARK_MODE
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        int ColorRef(string key)
        {
            var c = ((SolidColorBrush)Resources[key]).Color;
            return c.R | (c.G << 8) | (c.B << 16);
        }
        Set(35, ColorRef("Base")); // DWMWA_CAPTION_COLOR
        Set(36, ColorRef("Text")); // DWMWA_TEXT_COLOR
    }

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
            ("Placeholder","#292B3B","#ECECF6"), ("Outline","#42445C","#C6C9DE"),
            ("Hover","#343649","#ECEAFC"), ("Choice","#443671","#DDD6FF")
        }) Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(light ? bright : dark));
        TintCaption(light);
    }
}
