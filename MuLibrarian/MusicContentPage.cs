using Microsoft.Maui.Controls.Shapes;

namespace MuLibrarian;

public abstract class MusicContentPage : ContentPage
{
    private bool backNavigationInProgress;
    private bool openingHelp;

    protected MuLibrarianSession Session => MuLibrarianSession.Current;

    private async void OnHelpClicked(object? sender, EventArgs e)
    {
        if (openingHelp) return;
        openingHelp = true;
        try
        {
            using var stream = await FileSystem.OpenAppPackageFileAsync("MuLibrarianHelp.htm");
            using var reader = new StreamReader(stream);
            var html = await reader.ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(html))
                throw new InvalidDataException("The bundled help file is empty.");
            await Navigation.PushModalAsync(new NavigationPage(new HelpPage(html)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            Session.ReportStatus($"Could not open help: {ex.Message}");
            await DisplayAlertAsync("Could not open help", ex.Message, "OK");
        }
        finally
        {
            openingHelp = false;
        }
    }

    protected override bool OnBackButtonPressed()
    {
        if (Navigation.NavigationStack.Count > 1 || Navigation.ModalStack.Count > 0)
            return base.OnBackButtonPressed();

        if (this is MainPage)
        {
            if (!backNavigationInProgress)
                ConfirmExit();
            return true;
        }

        var route = this switch
        {
            AlbumsPage => "up-next",
            UpNextPage or PerformersPage or GenrePlaylistPage or FoldersPage or ScanLogPage => "now-playing",
            _ => null
        };
        if (route is null)
            return base.OnBackButtonPressed();

        if (!backNavigationInProgress)
            NavigateBackToTab(route);
        return true;
    }

    private async void ConfirmExit()
    {
        backNavigationInProgress = true;
        try
        {
            if (await DisplayAlertAsync("Exit application?", "Do you want to exit μ Librarian?", "Exit", "Cancel"))
                (Application.Current ?? throw new InvalidOperationException("The application is unavailable.")).Quit();
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            Session.ReportStatus($"Could not exit the application: {ex.Message}");
        }
        finally
        {
            backNavigationInProgress = false;
        }
    }

    private async void NavigateBackToTab(string route)
    {
        backNavigationInProgress = true;
        try
        {
            await Shell.Current.GoToAsync($"//{route}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            Session.ReportStatus($"Could not navigate back: {ex.Message}");
        }
        finally
        {
            backNavigationInProgress = false;
        }
    }

    protected void InitializeStatusBar()
    {
        Shell.SetNavBarIsVisible(this, false);
        var pageContent = Content ?? throw new InvalidOperationException("Page content must be initialized before adding the status bar.");
        var layout = new Grid { RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) } };
        layout.Add(pageContent);
        Grid.SetRow(pageContent, 0);

        var destinations = new (string PageTitle, string Icon, string Route)[]
        {
            ("Now Playing", "▶", "now-playing"),
            ("Up Next", "☰", "up-next"),
            ("Performers", "👤", "performers"),
            ("Albums", "", "albums"),
            ("Genres", "♫", "genres"),
            ("Folders", "📁", "folders"),
            ("Scan Log", "📜", "scan-log")
        };
        var navigation = new Grid { ColumnSpacing = 3, Padding = 2 };
        foreach (var _ in destinations)
            navigation.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        var navigationButtons = new List<(Button Button, string PageTitle)>();
        foreach (var destination in destinations)
        {
            var button = new Button
            {
                Text = destination.Icon,
                TextColor = Color.FromArgb("#F0F8FF"),
                BackgroundColor = Color.FromArgb("#6495ED"),
                CornerRadius = 10,
                Padding = 0,
                FontSize = 22,
                MinimumWidthRequest = 0,
                MinimumHeightRequest = 48,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill
            };
            if (destination.Route == "albums")
                button.ImageSource = "vinyl_record.png";
            SemanticProperties.SetDescription(button, destination.PageTitle);
            SemanticProperties.SetHint(button, $"Open {destination.PageTitle}");
            button.Clicked += async (_, _) => await Shell.Current.GoToAsync($"//{destination.Route}");
            navigation.Add(button, Array.IndexOf(destinations, destination), 0);
            navigationButtons.Add((button, destination.PageTitle));
        }

        var navigationBorder = new Border
        {
            HeightRequest = 58,
            Margin = new Thickness(6, 2, 6, 6),
            Padding = 2,
            Stroke = Color.FromArgb("#191970"),
            StrokeThickness = 2,
            BackgroundColor = Color.FromArgb("#F0F8FF"),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
            Content = navigation
        };
        layout.Add(navigationBorder);
        Grid.SetRow(navigationBorder, 3);

        void UpdateNavigationSelection()
        {
            foreach (var (button, pageTitle) in navigationButtons)
                button.BackgroundColor = Color.FromArgb(Title == pageTitle ? "#0000FF" : "#6495ED");
        }
        Appearing += (_, _) => UpdateNavigationSelection();

        var progressLayout = new VerticalStackLayout { Spacing = 2, Margin = new Thickness(12, 0, 12, 0), IsVisible = false };
        var scanningProgress = new ProgressBar { Progress = 0, HeightRequest = 6 };
        progressLayout.Children.Add(scanningProgress);
        layout.Add(progressLayout);
        Grid.SetRow(progressLayout, 1);

        var statusLayout = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 10 };
        var statusLabel = new Label { FontSize = 12, TextColor = Color.FromArgb("#191970"), LineBreakMode = LineBreakMode.WordWrap, HorizontalOptions = LayoutOptions.Fill };
        var activity = new ActivityIndicator { Color = Color.FromArgb("#191970"), IsVisible = false, IsRunning = false };
        var help = new Button { Text = "?", FontSize = 20, MinimumWidthRequest = 44, MinimumHeightRequest = 44, Padding = 0, VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetDescription(help, "Open help");
        help.Clicked += OnHelpClicked;
        statusLayout.Add(statusLabel);
        statusLayout.Add(activity);
        Grid.SetColumn(activity, 1);
        statusLayout.Add(help);
        Grid.SetColumn(help, 2);

        var footer = new Border
        {
            Margin = new Thickness(10, 4, 10, 4),
            Padding = new Thickness(12, 8),
            Stroke = Color.FromArgb("#191970"),
            StrokeThickness = 2,
            BackgroundColor = Color.FromArgb("#F0F8FF"),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            Content = statusLayout
        };
        layout.Add(footer);
        Grid.SetRow(footer, 2);
        Content = layout;

        IDispatcherTimer? scanningTimer = null;

        void UpdateProgressBar(ProgressBar bar, double? value, ref IDispatcherTimer? timer)
        {
            if (value is double progressValue)
            {
                timer?.Stop();
                timer = null;
                bar.Progress = progressValue;
                return;
            }

            if (timer is not null)
                return;

            var position = 0d;
            var direction = 1d;
            timer = Dispatcher.CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(50);
            timer.Tick += (_, _) =>
            {
                position += direction * 0.025;
                if (position >= 0.85 || position <= 0.15)
                    direction *= -1;
                bar.Progress = position;
            };
            timer.Start();
        }

        void UpdateStatus()
        {
            statusLabel.Text = Session.Status;
            activity.IsRunning = Session.IsBusy;
            activity.IsVisible = Session.IsBusy;
            progressLayout.IsVisible = Session.IsBusy;
            if (Session.IsBusy)
            {
                UpdateProgressBar(scanningProgress, Session.ScanningProgress, ref scanningTimer);
            }
            else
            {
                scanningTimer?.Stop();
                scanningTimer = null;
                scanningProgress.Progress = 0;
            }
        }

        Session.StatusChanged += (_, _) => MainThread.BeginInvokeOnMainThread(UpdateStatus);
        UpdateStatus();
    }

    protected async Task InitializeSessionAsync()
    {
        try
        {
            await Session.InitializeAsync();
        }
        catch (SQLite.SQLiteException)
        {
        }
    }
}
