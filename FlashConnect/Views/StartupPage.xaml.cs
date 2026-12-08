namespace FlashConnect.Views;

public partial class StartupPage : ContentPage
{
    public StartupPage()
    {
        InitializeComponent();
    }

    public void SetStatus(string message)
    {
        LoadingIndicator.IsRunning = false;
        LoadingIndicator.IsVisible = false;
        StatusLabel.Text = message;
        StatusLabel.TextColor = Color.FromArgb("#E53935");
    }
}
