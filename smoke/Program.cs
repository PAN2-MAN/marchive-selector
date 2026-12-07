using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<SmokeApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
public class SmokeApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new Window { Title = "マーカイブ選別ツール 起動テスト", Width = 520, Height = 240 };
            var close = new Button { Content = "終了", HorizontalAlignment = HorizontalAlignment.Center };
            close.Click += (_, _) => window.Close();
            window.Content = new StackPanel {
                Margin = new Thickness(24), Spacing = 20,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { new TextBlock { Text = "起動テスト：正常に表示されました", FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center }, close }
            };
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
