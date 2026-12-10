using Microsoft.Maui.Controls.Shapes;

namespace MuLibrarian;

public sealed class DeleteFoldersPage : ContentPage
{
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<bool> Completion => _completion.Task;

    public DeleteFoldersPage(IReadOnlyDictionary<string, IReadOnlyList<string>> folders)
    {
        Title = "Delete folders";
        BackgroundColor = Color.FromArgb("#87CEFA");

        var content = new Grid
        {
            Padding = 16,
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            RowSpacing = 12
        };

        var warning = new Label
        {
            Text = "Deleting a folder permanently removes all files and subfolders inside it, including items not listed below or outside your music library.",
            TextColor = Color.FromArgb("#8B0000"),
            FontAttributes = FontAttributes.Bold,
            LineBreakMode = LineBreakMode.WordWrap
        };
        content.Add(warning);

        var actions = new HorizontalStackLayout { Spacing = 12, HorizontalOptions = LayoutOptions.End };
        var cancelButton = new Button { Text = "Cancel" };
        cancelButton.Clicked += async (_, _) => await CloseAsync(false);
        var okButton = new Button { Text = "Delete permanently" };
        okButton.Clicked += async (_, _) => await CloseAsync(true);
        actions.Children.Add(okButton);
        actions.Children.Add(cancelButton);
        content.Add(actions);
        Grid.SetRow(actions, 1);

        var sections = new VerticalStackLayout { Spacing = 12, Padding = 8 };
        foreach (var (folderPath, fileNames) in folders)
        {
            var section = new VerticalStackLayout { Spacing = 0 };
            section.Children.Add(new Label
            {
                Text = folderPath,
                TextColor = Color.FromArgb("#F0F8FF"),
                BackgroundColor = Color.FromArgb("#6495ED"),
                FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(10, 8),
                LineBreakMode = LineBreakMode.CharacterWrap
            });

            foreach (var fileName in fileNames)
            {
                section.Children.Add(new Label
                {
                    Text = fileName,
                    TextColor = Color.FromArgb("#191970"),
                    BackgroundColor = Color.FromArgb("#F0F8FF"),
                    Padding = new Thickness(18, 6),
                    LineBreakMode = LineBreakMode.CharacterWrap
                });
            }

            sections.Children.Add(new Border
            {
                Padding = 0,
                Stroke = Color.FromArgb("#6495ED"),
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(8) },
                Content = section
            });
        }

        var listBorder = new Border
        {
            Padding = 4,
            Stroke = Color.FromArgb("#191970"),
            StrokeThickness = 2,
            BackgroundColor = Color.FromArgb("#F0F8FF"),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(12) },
            Content = new ScrollView { Content = sections }
        };
        content.Add(listBorder, 0, 2);
        Content = content;
    }

    protected override void OnDisappearing()
    {
        _completion.TrySetResult(false);
        base.OnDisappearing();
    }

    private async Task CloseAsync(bool confirmed)
    {
        if (_completion.TrySetResult(confirmed) && Navigation.ModalStack.Count > 0)
            await Navigation.PopModalAsync();
    }
}
