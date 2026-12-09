using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TurboCopy.App;

public sealed class GuideWindow : Window
{
    public GuideWindow()
    {
        Title = Strings.GuideTitle;
        Width = 640;
        Height = 560;
        MinWidth = 480;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF6));
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        Content = Build();
    }

    private UIElement Build()
    {
        var root = new DockPanel { Margin = new Thickness(20) };
        var close = new Button
        {
            Content = Strings.Close,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(0, 12, 0, 0)
        };
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Bottom);

        var title = new TextBlock
        {
            Text = Strings.GuideTitle,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 12)
        };
        DockPanel.SetDock(title, Dock.Top);

        var stack = new StackPanel();
        foreach (var section in Strings.GuideSections)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0xE7, 0xE7, 0xED)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            var body = new StackPanel();
            body.Children.Add(new TextBlock
            {
                Text = section.Title,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            });
            foreach (var item in section.Items)
            {
                body.Children.Add(new TextBlock
                {
                    Text = item.Title,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 6, 0, 0)
                });
                body.Children.Add(new TextBlock
                {
                    Text = item.Body,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            card.Child = body;
            stack.Children.Add(card);
        }

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = stack
        };
        root.Children.Add(close);
        root.Children.Add(title);
        root.Children.Add(scroll);
        return root;
    }
}
