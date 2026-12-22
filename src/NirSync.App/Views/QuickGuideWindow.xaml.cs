using System.Windows;

namespace NirSync.App.Views;

public partial class QuickGuideWindow : Window
{
    public QuickGuideWindow()
    {
        InitializeComponent();
        Services.GlassWindow.Attach(this);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
