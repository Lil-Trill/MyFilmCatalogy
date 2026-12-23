using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MyFilmsCatalogy;

public partial class MainWindow
{
    private Film? editing;
    private int? score;
    private static Brush ScoreColor(int value) => value switch
    {
        >= 1 and <= 3 => Brushes.LightCoral,
        >= 7 and <= 9 => Brushes.MediumSpringGreen,
        10 => Brushes.Gold,
        _ => Brushes.Silver
    };

    private void SetupReviews()
    {
        for (int i = 1; i <= 10; i++)
        {
            var number = i;
            var button = new Button
            {
                Content = i, Margin = new Thickness(4), Padding = new Thickness(0, 12, 0, 12),
                FontWeight = FontWeights.Bold, FontSize = 16,
                RenderTransform = new ScaleTransform(), RenderTransformOrigin = new Point(.5,.5)
            };
            // Keep the score colour when the pointer is over the button.
            button.Style = null;
            button.Template = (ControlTemplate)FindResource("RatingTemplate");
            button.Cursor = Cursors.Hand;
            button.MouseEnter += (_, _) => Zoom(button, 1.1);
            button.MouseLeave += (_, _) => Zoom(button, number == score ? 1.06 : 1);
            button.Click += (_, _) => SetScore(number);
            ScoreButtons.Children.Add(button);
        }
    }

    private static void Zoom(Button button, double scale, bool pulse = false)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var animation = new DoubleAnimation(scale, TimeSpan.FromMilliseconds(pulse ? 320 : 140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        if (pulse) animation.From = 1.24;
        button.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        button.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private void SetScore(int? value)
    {
        score = value;
        foreach (Button button in ScoreButtons.Children)
        {
            int number = (int)button.Content;
            bool selected = score == number;
            button.Background = selected ? ScoreColor(number) : Brushes.Transparent;
            button.Foreground = selected ? Brushes.Black : ScoreColor(number);
            Zoom(button, selected ? 1.06 : 1, selected);
        }
    }

    private void EditReview(object sender, RoutedEventArgs e)
    {
        editing = Selected(sender);
        reviews.TryGetValue(editing.Id, out var saved);
        ReviewTitle.Text = editing.Title;
        ReviewText.Text = saved?.Notes ?? "";
        ReviewWatched.IsChecked = library.TryGetValue(editing.Id, out var entry) ? entry.Watched : true;
        ReviewHint.Text = entry == null
            ? "Фильм добавится в коллекцию. Снимите отметку, чтобы добавить его в «Буду смотреть»."
            : "Запись хранится только на этом компьютере.";
        Workspace.IsEnabled = false;
        Editor.Visibility = Visibility.Visible;
        SetScore(saved?.Score);
        ReviewText.Focus();
    }

    private void ClearScore(object sender, RoutedEventArgs e) => SetScore(null);

    private void SaveReview(object sender, RoutedEventArgs e)
    {
        if (editing == null) return;
        var changes = new Review { FilmId = editing.Id, Score = score, Notes = ReviewText.Text.Trim() };
        if (Save(editing, ReviewWatched.IsChecked == true, changes)) CancelReview(sender, e);
    }

    private void CancelReview(object sender, RoutedEventArgs e)
    {
        editing = null;
        Editor.Visibility = Visibility.Collapsed;
        Workspace.IsEnabled = true;
        ReviewText.Clear();
        if (watched == null) Query.Focus();
    }

    private void EditorKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) CancelReview(sender, e);
        else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) SaveReview(sender, e);
        else return;
        e.Handled = true;
    }
}
