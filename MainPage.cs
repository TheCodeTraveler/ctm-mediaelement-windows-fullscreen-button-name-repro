using CommunityToolkit.Maui.Views;

namespace FullScreenButtonNameRepro;

public class MainPage : ContentPage
{
	public MainPage()
	{
		BackgroundColor = Colors.White;

		Player = new MediaElement
		{
			ShouldShowPlaybackControls = true,
			HeightRequest = 405,
			HorizontalOptions = LayoutOptions.Fill
		};

		var instructions = new Label
		{
			Text = "Turn on Narrator (Ctrl+Win+Enter), click the player, press Tab to reach the transport buttons and move to the rightmost one (full screen). Narrator says only \"app bar button\".",
			TextColor = Colors.Black
		};

		Content = new VerticalStackLayout { Padding = 30, Spacing = 12, Children = { instructions, Player } };

		Loaded += OnLoaded;
	}

	public MediaElement Player { get; }

	async void OnLoaded(object? sender, EventArgs e)
	{
		Loaded -= OnLoaded;

		if (SelfTest.IsRequested)
		{
			await SelfTest.RunAndExitAsync(this);
		}
	}
}
