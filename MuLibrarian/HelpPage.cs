namespace MuLibrarian;

public sealed class HelpPage : ContentPage
{
    public HelpPage(string html)
    {
        Title = "Help";
        var close = new ToolbarItem { Text = "Close" };
        close.Clicked += OnCloseClicked;
        ToolbarItems.Add(close);
        var webView = new WebView { Source = new HtmlWebViewSource { Html = html } };
        webView.Navigated += OnNavigated;
        Content = webView;
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        try
        {
            await Navigation.PopModalAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            await DisplayAlertAsync("Could not close help", ex.Message, "OK");
        }
    }

    private async void OnNavigated(object? sender, WebNavigatedEventArgs e)
    {
        if (e.Result != WebNavigationResult.Success)
            await DisplayAlertAsync("Could not display help", $"The help page could not be loaded ({e.Result}).", "OK");
    }
}
